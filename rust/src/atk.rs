//! ATK / VXE R1 SE and SE+. Only the complete wired transaction can send writes.
mod backup;
mod profile;
mod transaction;

use crate::transport::{Endpoint, Transport};
use anyhow::{ensure, Context, Result};
use std::path::Path;
use std::time::{Duration, Instant};

pub use backup::Backup;
pub use profile::{dpi_values, key_choices, Profile, Step, BUTTON_ACTIONS};
pub use transaction::{apply, pending, recover, restore, switch_profile};

type Frame = [u8; 17];
const METADATA: [u8; 5] = [0x10, 0x12, 0x0e, 0x17, 0x19];
const PROFILE: i32 = -0x0f;
const DISTANCE: i32 = -0x16;
const TIMEOUT: Duration = Duration::from_secs(120);

#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Info {
    pub cid: u8,
    pub mid: u8,
    pub firmware: String,
    pub profile: u8,
}

impl Info {
    fn from_frames(frames: &[Frame]) -> Self {
        Self {
            cid: frames[0][6],
            mid: frames[0][7],
            firmware: format!("{:x}.{:02x}", frames[1][6], frames[1][7]),
            profile: frames[2][6],
        }
    }
}

pub fn is_candidate(e: &Endpoint) -> bool {
    e.vid == 0x3554
        && matches!(e.pid, 0xf58e | 0xf58f)
        && e.usage_page == 0xff02
        && e.usage == 2
        && e.input_len == 17
        && e.output_len == 17
        && e.feature_len == 0
        && !e.path.is_empty()
}

pub fn can_write(e: &Endpoint) -> bool {
    is_candidate(e) && e.pid == 0xf58f && e.input_ids.contains(&8) && e.output_ids.contains(&8)
}

fn checksum(bytes: &[u8]) -> u8 {
    bytes.iter().copied().fold(0x55u8, u8::wrapping_sub)
}

fn seal(bytes: &mut [u8]) {
    let (last, body) = bytes.split_last_mut().unwrap();
    *last = checksum(body);
}

fn command(code: u8) -> Frame {
    let mut frame = [0; 17];
    frame[0] = 8;
    frame[1] = code;
    seal(&mut frame);
    frame
}

fn eeprom(code: u8, address: usize, length: usize) -> Frame {
    let mut frame = command(code);
    frame[3..5].copy_from_slice(&(address as u16).to_be_bytes());
    frame[5] = length as u8;
    seal(&mut frame);
    frame
}

fn validate_control(reply: &Frame, code: u8) -> Result<()> {
    ensure!(
        reply[0] == 8
            && reply[1] == code
            && (reply[2] == 0 || (code == 0x19 && reply[2] == 1))
            && checksum(reply) == 0,
        "ATK 命令 {code:02X} 回包校验失败，状态 {:02X}",
        reply[2]
    );
    if code == 0x10 {
        ensure!(
            reply[6] == 2 && matches!(reply[7], 0x1d..=0x20),
            "ATK 型号不匹配，CID={:02X} MID={:02X}",
            reply[6],
            reply[7]
        );
    }
    Ok(())
}

fn validate_range(reply: &Frame, request: &Frame) -> Result<()> {
    ensure!(
        reply[..6] == request[..6] && checksum(reply) == 0,
        "ATK 命令 {:02X} 地址 {:02X}{:02X}/{} 回包无效，状态 {:02X}",
        request[1],
        request[3],
        request[4],
        request[5],
        reply[2]
    );
    Ok(())
}

struct Session<'a> {
    io: &'a mut dyn Transport,
    deadline: Instant,
}

impl<'a> Session<'a> {
    fn new(io: &'a mut dyn Transport, timeout: Duration) -> Result<Self> {
        ensure!(is_candidate(io.endpoint()), "请使用 ATK R1 SE 鼠标控制接口");
        Ok(Self {
            io,
            deadline: Instant::now() + timeout,
        })
    }

    fn remaining(&self) -> Result<Duration> {
        self.deadline
            .checked_duration_since(Instant::now())
            .with_context(|| std::io::Error::new(std::io::ErrorKind::TimedOut, "ATK 操作超时"))
    }

    fn pause(&self, delay_ms: u64) -> Result<()> {
        let delay = Duration::from_millis(delay_ms);
        ensure!(
            self.remaining()? > delay,
            std::io::Error::new(std::io::ErrorKind::TimedOut, "ATK 操作超时")
        );
        std::thread::sleep(delay);
        Ok(())
    }

    fn exchange(&mut self, request: &Frame) -> Result<Frame> {
        if self.io.endpoint().pid == 0xf58e {
            self.pause(50)?;
        }
        let timeout = self.remaining()?.min(Duration::from_secs(3));
        // Ignore unrelated valid notifications and late EEPROM replies without
        // retransmitting the request or resetting the timeout.
        let reply = self
            .io
            .exchange(request, timeout, &mut |r| {
                if r.len() != 17 || r[0] != 8 {
                    return true;
                }
                if r[1] != request[1] {
                    return checksum(r) != 0;
                }
                request[1] != 8 || r[3..6] == request[3..6]
            })
            .with_context(|| {
                format!(
                    "ATK 命令 {:02X} 地址 {:02X}{:02X}/{} 通信失败",
                    request[1], request[3], request[4], request[5]
                )
            })?;
        self.remaining()?;
        reply
            .try_into()
            .map_err(|_| anyhow::anyhow!("ATK 回包长度错误"))
    }

    fn control(&mut self, code: u8) -> Result<Frame> {
        let reply = self.exchange(&command(code))?;
        validate_control(&reply, code)?;
        Ok(reply)
    }

    fn metadata<const N: usize>(&mut self) -> Result<[Frame; N]> {
        let mut frames = [[0; 17]; N];
        for (frame, code) in frames.iter_mut().zip(METADATA) {
            *frame = self.control(code)?;
        }
        Ok(frames)
    }

    fn online(&mut self) -> Result<()> {
        if self.io.endpoint().pid == 0xf58e {
            ensure!(self.control(3)?[6] == 1, "ATK 接收器未确认鼠标在线");
        }
        Ok(())
    }

    fn read_frame(&mut self, address: usize, length: usize) -> Result<Frame> {
        let request = eeprom(8, address, length);
        let mut frame = self.exchange(&request)?;
        // A damaged but unambiguously addressed read needs two identical valid
        // replies. ACKs, status errors and ambiguous failures are never retried.
        if frame[..6] == request[..6] && checksum(&frame) != 0 {
            self.pause(25)?;
            let first = self.exchange(&request)?;
            validate_range(&first, &request)?;
            self.pause(25)?;
            frame = self.exchange(&request)?;
            ensure!(
                first == frame,
                "ATK {address:04X}/{length} 两次重读结果不一致"
            );
        }
        validate_range(&frame, &request)?;
        Ok(frame)
    }

    fn snapshot(&mut self) -> Result<Backup> {
        self.online()?;
        let meta = self.metadata::<5>()?;
        let frames = backup::chunks(false)
            .iter()
            .map(|&(address, length)| self.read_frame(address, length))
            .collect::<Result<Vec<_>>>()?;
        let after = self.metadata::<5>()?;
        ensure!(
            Info::from_frames(&meta) == Info::from_frames(&after)
                && (3..=4).all(|i| meta[i][2] == after[i][2] && meta[i][6..16] == after[i][6..16]),
            "ATK 备份过程中设备、固件、档案或辅助设置发生变化"
        );
        Backup::capture(self.io.endpoint(), meta, frames)
    }

    fn read_block(&mut self, address: i32, length: usize) -> Result<Vec<u8>> {
        match address {
            PROFILE => Ok(vec![self.control(0x0e)?[6]]),
            DISTANCE => Ok(vec![self.control(0x17)?[6]]),
            _ => Ok(self.read_frame(address as usize, length)?[6..6 + length].to_vec()),
        }
    }

    fn write_verified(&mut self, address: i32, data: &[u8]) -> Result<()> {
        let mut request = match address {
            PROFILE => command(0x0f),
            DISTANCE => command(0x16),
            _ => eeprom(7, address as usize, data.len()),
        };
        request[5] = if address == DISTANCE {
            10
        } else {
            data.len() as u8
        };
        request[6..6 + data.len()].copy_from_slice(data);
        seal(&mut request);
        let ack = self.exchange(&request)?;
        if address < 0 {
            validate_control(&ack, request[1])?;
            self.pause(if address == PROFILE { 150 } else { 50 })?;
        } else {
            validate_range(&ack, &request)?;
        }
        ensure!(
            self.read_block(address, data.len())? == data,
            "ATK 写入回读不一致"
        );
        Ok(())
    }
}

pub fn battery(io: &mut dyn Transport) -> Result<(u8, bool)> {
    let reply = Session::new(io, Duration::from_secs(2))?.control(4)?;
    ensure!(reply[6] <= 100 && reply[7] <= 1, "ATK 电量数据无效");
    Ok((reply[6], reply[7] == 1))
}

pub fn identity(io: &mut dyn Transport) -> Result<Info> {
    let mut session = Session::new(io, Duration::from_secs(8))?;
    session.online()?;
    Ok(Info::from_frames(&session.metadata::<3>()?))
}

pub fn read(io: &mut dyn Transport, root: &Path) -> Result<Backup> {
    let mut session = Session::new(io, TIMEOUT)?;
    let _lease = transaction::lock(root)?;
    let first = session.snapshot()?;
    let second = session.snapshot()?;
    ensure!(
        first.same_state(&second),
        "两次完整读取不一致，请重新读取鼠标配置"
    );
    Ok(second)
}

#[cfg(test)]
mod tests;
