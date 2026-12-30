//! C# single-block transactions that predate the six-block board journal.
use super::{descriptor, report, storage, Board, Endpoint, Journal, Session, NAMES, SIZES};
use anyhow::{bail, ensure, Context, Result};
use sha2::{Digest, Sha256};
use std::path::Path;

#[derive(PartialEq, Eq)]
pub(super) struct Block {
    index: usize,
    original: Vec<u8>,
    candidate: Option<Vec<u8>>,
    preserved: Option<Vec<u8>>,
}

fn checked(path: &Path, index: usize, digest: &str) -> Result<Vec<u8>> {
    let bytes = storage::read_file(path, SIZES[index])?;
    ensure!(
        bytes.len() == SIZES[index] && hex::encode_upper(Sha256::digest(&bytes)) == digest,
        "{}备份长度或 SHA256 不匹配",
        NAMES[index]
    );
    let valid = match index {
        1 | 2 => bytes[508..] == [0, 0, 0x5a, 0xa5],
        3 => true,
        4 => bytes[506..508] == [0x5a, 0xa5],
        5 => bytes[126..] == [0x5a, 0xa5],
        _ => false,
    };
    ensure!(valid, "{}备份签名错误", NAMES[index]);
    Ok(bytes)
}

impl Block {
    pub(super) fn load(journal: &Journal, ep: &Endpoint) -> Result<Self> {
        let fields = journal.fields();
        if fields.first() == Some(&"PulseDrive F87 recovery required") {
            return Self::matrix(journal, ep, &fields);
        }
        let [header, id, path, digest] = fields.as_slice() else {
            bail!("键盘恢复记录字段不完整")
        };
        let index = match *header {
            "PulseDrive F87 colors recovery" => 3,
            "PulseDrive F87 palette recovery" => 4,
            "PulseDrive F87 LED recovery" => 5,
            _ => bail!("未知的键盘恢复记录"),
        };
        let path = Path::new(path);
        ensure!(
            *id == descriptor(ep) && storage::suffix(path, ".recovery") == journal.path,
            "键盘恢复记录的设备或备份路径不匹配"
        );
        Ok(Self {
            index,
            original: checked(path, index, digest)?,
            candidate: None,
            preserved: None,
        })
    }

    fn matrix(journal: &Journal, ep: &Endpoint, fields: &[&str]) -> Result<Self> {
        let field = |i: usize, prefix: &str| {
            fields
                .get(i)
                .and_then(|s| s.strip_prefix(prefix))
                .with_context(|| format!("键位恢复记录缺少 {prefix}"))
        };
        let index = match field(2, "Layer=")? {
            "0" if fields.len() == 6 => 1,
            "1" if fields.len() == 8 => 2,
            _ => bail!("键位层或恢复记录长度错误"),
        };
        let candidate = Path::new(field(5, "Candidate=")?);
        let original = Path::new(field(3, "OriginalMatrix=")?);
        ensure!(
            journal.path.ends_with(format!(
                "aula-f87pro-{}.recovery-required.txt",
                storage::endpoint_key(ep)
            )) && field(1, "Descriptor=")? == descriptor(ep)
                && candidate.parent() == journal.path.parent()
                && candidate
                    .file_name()
                    .is_some_and(|n| !n.to_string_lossy().contains(':'))
                && candidate.extension().is_some_and(|ext| ext == "bin")
                && original == candidate.with_extension("original-matrix.bin"),
            "键位恢复记录的设备或矩阵路径错误"
        );
        let original = checked(original, index, field(4, "OriginalSha256=")?)?;
        let preserved = if index == 2 {
            let path = Path::new(field(6, "PreservedMatrix=")?);
            ensure!(
                path == candidate.with_extension("preserved-key.bin"),
                "KEY 保留矩阵路径错误"
            );
            Some(checked(path, 1, field(7, "PreservedSha256=")?)?)
        } else {
            None
        };
        let mut bytes = storage::read_file(candidate, 520)?;
        if index == 1 {
            ensure!(
                bytes.len() == 520 && bytes[..8] == report(3, 0, 512, 0)[..8],
                "KEY 候选报告错误"
            );
            bytes.drain(..8);
        }
        ensure!(
            bytes.len() == 512 && bytes[508..] == [0, 0, 0x5a, 0xa5],
            "候选矩阵签名错误"
        );
        Ok(Self {
            index,
            original,
            candidate: Some(bytes),
            preserved,
        })
    }

    pub(super) fn description(&self, baseline: Option<&Board>) -> Result<String> {
        let name = NAMES[self.index];
        if self.candidate.is_some() {
            return Ok(format!(
                "核对候选矩阵后恢复 {name} 层，随后回读全部板载数据。"
            ));
        }
        let board = baseline.context("旧版灯光日志缺少写入目标，请先读取配置，再确认恢复")?;
        let changes = self
            .original
            .iter()
            .zip(&board.data[self.index])
            .filter(|(a, b)| a != b)
            .count();
        Ok(format!("旧版日志仅记录了{name}的原值。当前有 {changes} 字节不同，可能包含后续编辑。将先备份当前板载配置，再恢复该数据块并完整回读。"))
    }

    pub(super) fn restore(
        self,
        session: &mut Session<'_>,
        journal: &Journal,
        baseline: Option<&Board>,
    ) -> Result<Board> {
        let live = session.stable()?;
        let index = self.index;
        if let Some(preserved) = &self.preserved {
            ensure!(
                *preserved == live.data[1],
                "保留的 KEY 层已发生变化，无法自动恢复 FN1"
            );
        }
        if self.original != live.data[index] {
            if let Some(candidate) = &self.candidate {
                ensure!(live.data[index] == *candidate, "键位存在事务以外的修改");
            } else {
                ensure!(
                    baseline == Some(&live),
                    "请重新读取当前配置并核对旧版灯光恢复范围"
                );
            }
        }
        let mut restored = live.clone();
        restored.data[index] = self.original;
        // Only differences possible in the interrupted forward operation are admissible.
        restored.check_changes(&live)?;
        if restored != live {
            let directory = journal.path.parent().context("备份目录错误")?;
            let backups = directory.parent().context("配置目录错误")?.join("backups");
            live.save(&storage::backup_path(
                &backups,
                "F87-before-recovery",
                "pdf87raw",
            )?)?;
            session.write_block(
                index,
                &live.data[index],
                &restored.data[index],
                journal,
                true,
            )?;
        }
        ensure!(
            session.snapshot()? == restored,
            "恢复后板载配置回读不符，请保留恢复日志"
        );
        journal.finish()?;
        Ok(restored)
    }
}
