use super::{
    binding, descriptor, pending, storage, Board, Deadline, Endpoint, FINGERPRINT, NAMES, SIZES,
};
use crate::transport::Transport;
use anyhow::{bail, ensure, Context, Result};
use base64::{engine::general_purpose::STANDARD, Engine};
use sha2::{Digest, Sha256};
use std::{fs, path::Path};
use storage::Journal;

mod legacy;

const COMMANDS: [u8; 6] = [5, 3, 3, 6, 10, 4];
const HEADER: &str = "PulseDrive F87 board recovery";

pub fn is_wired(ep: &Endpoint) -> bool {
    (ep.vid, ep.pid, ep.usage_page, ep.usage) == (0x258a, 0x010c, 0xff00, 1)
        && ep.feature_len == 520
        && ep.feature_ids.contains(&6)
        && !ep.path.is_empty()
}

fn report(command: u8, layer: u8, total: usize, page: usize) -> [u8; 520] {
    let mut frame = [0; 520];
    let length = (total - page * 512).min(512) as u16;
    frame[..6].copy_from_slice(&[6, command, layer, 0, total.div_ceil(512) as u8, page as u8]);
    frame[6..8].copy_from_slice(&length.to_le_bytes());
    frame
}

fn output(index: usize, page: usize, bytes: &[u8]) -> [u8; 520] {
    let mut frame = report(COMMANDS[index], u8::from(index == 2), SIZES[index], page);
    frame[8..8 + bytes.len()].copy_from_slice(bytes);
    frame
}

struct Session<'a> {
    io: &'a mut dyn Transport,
    limit: Deadline,
}

impl<'a> Session<'a> {
    fn new(io: &'a mut dyn Transport) -> Result<Self> {
        ensure!(
            is_wired(io.endpoint()),
            "请选择 F87 Pro 有线 Feature 06 接口"
        );
        Ok(Self {
            io,
            limit: Deadline::seconds(60),
        })
    }

    fn query(&mut self, command: u8, layer: u8, size: usize) -> Result<Vec<u8>> {
        let mut block = Vec::with_capacity(size);
        for page in 0..size.div_ceil(512) {
            let request = report(command, layer, size, page);
            self.limit.wait(20)?;
            self.io.set_feature(&request, self.limit.left()?)?;
            self.limit.wait(20)?;
            let reply = self.io.get_feature(6, self.limit.left()?)?;
            let end = 8 + (size - block.len()).min(512);
            ensure!(
                reply.len() == 520
                    && reply[..8] == request[..8]
                    && reply[end..].iter().all(|&v| v == 0),
                "键盘命令 {command:02X} 第 {} 页响应无效",
                page + 1
            );
            block.extend_from_slice(&reply[8..end]);
        }
        self.limit.left()?;
        Ok(block)
    }

    fn identify(&mut self) -> Result<()> {
        ensure!(self.query(0x82, 1, 6)? == FINGERPRINT, "键盘型号不匹配");
        Ok(())
    }

    fn block(&mut self, index: usize) -> Result<Vec<u8>> {
        self.query(COMMANDS[index] | 0x80, u8::from(index == 2), SIZES[index])
    }

    fn snapshot(&mut self) -> Result<Board> {
        self.identify()?;
        let mut data = std::array::from_fn(|_| Vec::new());
        for (index, bytes) in data.iter_mut().enumerate() {
            *bytes = self
                .block(index)
                .with_context(|| format!("无法读取{}", NAMES[index]))?;
        }
        self.identify()?;
        Board::validated(binding(self.io.endpoint()), data)
    }

    fn stable(&mut self) -> Result<Board> {
        let current = self.snapshot()?;
        ensure!(
            current == self.snapshot()?,
            "两次完整读取不一致，请重读键盘"
        );
        Ok(current)
    }

    fn write_block(
        &mut self,
        index: usize,
        before: &[u8],
        after: &[u8],
        journal: &Journal,
        rollback: bool,
    ) -> Result<()> {
        if before == after {
            return Ok(());
        }
        journal.verify()?;
        self.identify()?;
        ensure!(self.block(index)? == before, "{}已被修改", NAMES[index]);
        for (page, bytes) in after.chunks(512).enumerate() {
            let frame = output(index, page, bytes);
            if !rollback {
                journal.mark(&format!(".{index}.{page}"), &Sha256::digest(frame))?;
            }
            self.io.set_feature(&frame, self.limit.left()?)?;
            self.limit.wait(20)?;
        }
        ensure!(
            self.block(index)? == after,
            "{}写入回读不一致",
            NAMES[index]
        );
        Ok(())
    }

    fn rollback(&mut self, base: &Board, target: &Board, journal: &Journal) -> Result<()> {
        self.limit = Deadline::seconds(25);
        journal.verify()?;
        let current = self.snapshot()?;
        // Only pages actually dispatched by this transaction may differ.
        for (index, data) in current.data.iter().enumerate() {
            for (page, bytes) in data.chunks(512).enumerate() {
                let range = page * 512..page * 512 + bytes.len();
                if base.data[index][range.clone()] == *bytes {
                    continue;
                }
                ensure!(
                    target.data[index][range] == *bytes,
                    "检测到事务以外的键盘修改，已保留备份"
                );
                let frame = output(index, page, bytes);
                journal.check_mark(&format!(".{index}.{page}"), &Sha256::digest(frame))?;
            }
        }
        for index in (0..SIZES.len()).rev() {
            self.write_block(
                index,
                &current.data[index],
                &base.data[index],
                journal,
                true,
            )?;
        }
        ensure!(self.snapshot()? == *base, "键盘恢复回读不一致");
        finish(journal)
    }

    fn music(&mut self, bytes: &[u8]) -> Result<()> {
        ensure!((1..=200).contains(&bytes.len()), "音乐帧长度无效");
        let mut frame = report(8, 0, bytes.len(), 0);
        frame[8..8 + bytes.len()].copy_from_slice(bytes);
        self.io.set_feature(&frame, self.limit.left()?)
    }

    fn stop(&mut self, base: &Board, journal: &Journal) -> Result<()> {
        self.limit = Deadline::seconds(30);
        journal.verify()?;
        self.identify()?;
        self.music(&[0; 3])?;
        ensure!(
            self.snapshot()? == *base,
            "音乐停止后配置发生变化，已保留恢复记录"
        );
        journal.finish()
    }
}

fn begin(
    ep: &Endpoint,
    directory: &Path,
    base: &Board,
    target: &Board,
    music: bool,
) -> Result<Journal> {
    let backup = storage::backup_path(directory, "F87", "pdf87raw")?;
    base.save(&backup)?;
    let path = storage::suffix(
        &backup,
        if music {
            ".music.recovery"
        } else {
            ".recovery"
        },
    );
    let contents = format!(
        "{HEADER}\r\n{}\r\n{}\r\n{}",
        descriptor(ep),
        STANDARD.encode(base.encode()),
        STANDARD.encode(target.encode())
    );
    Journal::begin(ep, path, contents)
}

fn finish(journal: &Journal) -> Result<()> {
    journal.finish()?;
    for (index, size) in SIZES.iter().enumerate() {
        for page in 0..size.div_ceil(512) {
            let _ = fs::remove_file(storage::suffix(&journal.path, &format!(".{index}.{page}")));
        }
    }
    Ok(())
}

pub fn read(io: &mut dyn Transport) -> Result<Board> {
    Session::new(io)?.stable()
}

pub fn apply(
    io: &mut dyn Transport,
    directory: &Path,
    base: &Board,
    target: &Board,
) -> Result<Board> {
    let mut session = Session::new(io)?;
    ensure!(
        !pending(session.io.endpoint(), directory),
        "先恢复中断的键盘事务"
    );
    ensure!(
        base.binding == binding(session.io.endpoint()),
        "请使用原键盘和原 USB 接口"
    );
    base.check_changes(target)?;
    ensure!(session.snapshot()? == *base, "键盘配置已变化，请重新读取");
    if base == target {
        return Ok(base.clone());
    }
    let journal = begin(session.io.endpoint(), directory, base, target, false)?;
    let result: Result<Board> = (|| {
        for index in 0..SIZES.len() {
            session.write_block(
                index,
                &base.data[index],
                &target.data[index],
                &journal,
                false,
            )?;
        }
        let verified = session.snapshot()?;
        ensure!(verified == *target, "键盘完整回读与目标不符");
        Ok(verified)
    })();
    match result {
        Ok(verified) => {
            finish(&journal)?;
            Ok(verified)
        }
        Err(error) => {
            session
                .rollback(base, target, &journal)
                .with_context(|| format!("键盘写入失败，需恢复中断事务。{error:#}"))?;
            bail!("键盘写入失败，已恢复并核对原配置。{error:#}")
        }
    }
}

/// Keep the exact record shown for confirmation until the device lock is held.
pub struct WiredRecovery {
    journal: Journal,
    binding: [u8; 32],
    legacy: Option<legacy::Block>,
}

impl WiredRecovery {
    pub fn open(ep: &Endpoint, directory: &Path) -> Result<Self> {
        ensure!(is_wired(ep), "恢复需要 F87 Pro 有线接口");
        let journal = Journal::open(ep, directory)?;
        let fields = journal.fields();
        let legacy = if fields.first() == Some(&HEADER) {
            ensure!(
                fields.len() == 4
                    && fields[1] == descriptor(ep)
                    && journal.path.parent() == Some(std::path::absolute(directory)?.as_path()),
                "板载恢复记录与该接口不匹配"
            );
            None
        } else {
            Some(legacy::Block::load(&journal, ep)?)
        };
        Ok(Self {
            journal,
            binding: binding(ep),
            legacy,
        })
    }

    pub fn description(&self, baseline: Option<&Board>) -> Result<String> {
        if let Some(block) = &self.legacy {
            return block.description(baseline);
        }
        Ok("将按照事务日志恢复原始板载配置并核对六个数据块。".into())
    }

    pub fn run(self, io: &mut dyn Transport, baseline: Option<&Board>) -> Result<Board> {
        let mut session = Session::new(io)?;
        ensure!(
            self.binding == binding(session.io.endpoint()),
            "键盘接口已变化"
        );
        let journal = self.journal;
        journal.verify()?;
        if let Some(block) = self.legacy {
            ensure!(
                block == legacy::Block::load(&journal, session.io.endpoint())?,
                "备份已变化"
            );
            return block.restore(&mut session, &journal, baseline);
        }
        let fields = journal.fields();
        let base = Board::decode(&STANDARD.decode(fields[2])?)?;
        let target = Board::decode(&STANDARD.decode(fields[3])?)?;
        ensure!(base.binding == self.binding, "键盘恢复记录属于其他接口");
        base.check_changes(&target)?;
        if journal.path.to_string_lossy().ends_with(".music.recovery") {
            ensure!(target == base, "音乐恢复记录异常");
            session.stop(&base, &journal)?;
        } else {
            session.rollback(&base, &target, &journal)?;
        }
        Ok(base)
    }
}

pub fn recover(io: &mut dyn Transport, directory: &Path) -> Result<Board> {
    WiredRecovery::open(io.endpoint(), directory)?.run(io, None)
}

pub fn play_music(
    io: &mut dyn Transport,
    directory: &Path,
    mut next: impl FnMut() -> Result<Option<Vec<u8>>>,
) -> Result<()> {
    let mut session = Session::new(io)?;
    ensure!(
        !pending(session.io.endpoint(), directory),
        "请先恢复键盘事务"
    );
    let base = session.stable()?;
    let journal = begin(session.io.endpoint(), directory, &base, &base, true)?;
    let result: Result<()> = (|| {
        for frame in 0u64.. {
            session.limit = Deadline::seconds(3);
            if frame % 20 == 0 {
                journal.verify()?;
                session.identify()?;
                ensure!(session.block(5)? == base.data[5], "键盘灯效已被修改");
            }
            let Some(payload) = next()? else { break };
            session.music(&payload)?;
            session.limit.wait(50)?;
        }
        Ok(())
    })();
    session
        .stop(&base, &journal)
        .context("请恢复中断的音乐事务")?;
    result
}
