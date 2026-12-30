use super::{eeprom, validate_control, validate_range, Endpoint, Frame, Info, METADATA};
use crate::files;
use anyhow::{ensure, Context, Result};
use sha2::{Digest, Sha256};
use std::fs::File;
use std::io::Read;
use std::path::Path;
use std::sync::LazyLock;
use std::time::{SystemTime, UNIX_EPOCH};

pub(super) const RAW_LIMIT: usize = 16_384;
pub(super) const SLOT_SIZE: usize = 384;
pub(super) const IMAGE_SIZE: usize = 0x300 + 7 * SLOT_SIZE;
pub(super) const COUNT: usize = 31;
pub(super) const ACTIONS: usize = COUNT + 1;

pub(super) fn macro_address(index: usize) -> usize {
    0x300 + index * SLOT_SIZE
}

pub(super) fn shortcut_address(index: usize) -> usize {
    0x100 + index * 0x20
}

// Keep the gaps in the address map out of both reads and writes. These 32
// regions describe the observed configuration, not a whole EEPROM image.
fn regions() -> Vec<(usize, usize)> {
    let mut regions = vec![(0, 6), (0x0a, 2)];
    regions.extend((0x0c..=0x4c).step_by(8).map(|address| (address, 8)));
    regions.extend([
        (0x54, 10),
        (0x5e, 2),
        (0x60, 8),
        (0x68, 8),
        (0x70, 8),
        (0xa9, 10),
        (0xb3, 10),
        (0xbd, 4),
    ]);
    regions.extend((0..6).map(|i| (shortcut_address(i), 20)));
    regions.extend((0..7).map(|i| (macro_address(i), SLOT_SIZE)));
    regions
}

pub(super) fn chunks(legacy: bool) -> &'static [(usize, usize)] {
    static RAW1: LazyLock<Vec<(usize, usize)>> = LazyLock::new(|| build_chunks(true));
    static RAW2: LazyLock<Vec<(usize, usize)>> = LazyLock::new(|| build_chunks(false));
    if legacy {
        &RAW1
    } else {
        &RAW2
    }
}

fn build_chunks(legacy: bool) -> Vec<(usize, usize)> {
    let mut result = Vec::with_capacity(318);
    let mut split = |address, length: usize| {
        for offset in (0..length).step_by(10) {
            result.push((address + offset, (length - offset).min(10)));
        }
    };
    for (address, length) in regions() {
        if address >= 0x300 && !legacy {
            split(address, COUNT);
            split(address + COUNT, 1);
            split(address + ACTIONS, length - ACTIONS);
        } else {
            split(address, length);
        }
    }
    result
}

fn endpoint_hash(e: &Endpoint) -> [u8; 32] {
    let id = format!(
        "{}|{:04X}:{:04X}:{:04X}:{:04X}",
        e.path.to_uppercase(),
        e.vid,
        e.pid,
        e.usage_page,
        e.usage
    );
    Sha256::digest(id.as_bytes()).into()
}

#[derive(Debug, Clone)]
pub struct Backup {
    legacy: bool,
    ticks: i64,
    binding: [u8; 32],
    meta: [Frame; 5],
    frames: Vec<Frame>,
    // A sparse address map makes reads independent of RAW1/RAW2 chunk boundaries.
    // Only frames are serialized, including all original report padding.
    pub(super) memory: Vec<u8>,
}

impl Backup {
    pub(super) fn capture(
        endpoint: &Endpoint,
        meta: [Frame; 5],
        frames: Vec<Frame>,
    ) -> Result<Self> {
        // .NET DateTime ticks count 100 ns intervals since 0001-01-01 UTC.
        let ticks = 621_355_968_000_000_000
            + (SystemTime::now().duration_since(UNIX_EPOCH)?.as_nanos() / 100) as i64;
        Self::new(false, ticks, endpoint_hash(endpoint), meta, frames)
    }

    pub(super) fn new(
        legacy: bool,
        ticks: i64,
        binding: [u8; 32],
        meta: [Frame; 5],
        frames: Vec<Frame>,
    ) -> Result<Self> {
        ensure!(
            (0..=3_155_378_975_999_999_999).contains(&ticks),
            "ATK 备份时间无效"
        );
        for (frame, code) in meta.iter().zip(METADATA) {
            validate_control(frame, code)?;
        }
        let plan = chunks(legacy);
        ensure!(frames.len() == plan.len(), "ATK 备份缺少完整的配置数据");
        let mut memory = vec![0; IMAGE_SIZE];
        for (&(address, size), frame) in plan.iter().zip(&frames) {
            validate_range(frame, &eeprom(8, address, size))?;
            memory[address..address + size].copy_from_slice(&frame[6..6 + size]);
        }
        Ok(Self {
            legacy,
            ticks,
            binding,
            meta,
            frames,
            memory,
        })
    }

    pub fn info(&self) -> Info {
        Info::from_frames(&self.meta)
    }

    pub fn frame_count(&self) -> usize {
        self.frames.len()
    }

    pub(super) fn firmware(&self) -> u16 {
        u16::from_be_bytes([self.meta[1][6], self.meta[1][7]])
    }

    pub(super) fn far(&self) -> u8 {
        self.meta[3][6]
    }

    pub(super) fn far_editable(&self) -> bool {
        self.far() <= 1 && self.meta[3][7..16].iter().all(|&x| x == 0)
    }

    pub(super) fn matches(&self, e: &Endpoint) -> bool {
        self.binding == endpoint_hash(e)
    }

    pub(super) fn same_device(&self, other: &Self) -> bool {
        self.binding == other.binding
            && self.meta[0][6..8] == other.meta[0][6..8]
            && self.firmware() == other.firmware()
    }

    pub(super) fn same_context(&self, other: &Self) -> bool {
        self.same_device(other)
            && self.meta[2][6] == other.meta[2][6]
            && self.meta[3][7..16] == other.meta[3][7..16]
            && self.meta[4][2] == other.meta[4][2]
            && self.meta[4][6..16] == other.meta[4][6..16]
    }

    pub(super) fn same_state(&self, other: &Self) -> bool {
        self.same_context(other) && self.far() == other.far() && self.memory == other.memory
    }

    pub(super) fn encode(&self) -> Vec<u8> {
        let mut bytes = Vec::with_capacity(5600);
        bytes.extend_from_slice(if self.legacy {
            b"PDR1RAW1"
        } else {
            b"PDR1RAW2"
        });
        bytes.extend(self.ticks.to_le_bytes());
        bytes.extend(self.binding);
        for frame in &self.meta {
            bytes.extend(frame);
        }
        bytes.extend((self.frames.len() as i32).to_le_bytes());
        for frame in &self.frames {
            bytes.extend(frame);
        }
        append_digest(bytes)
    }

    pub(super) fn decode(bytes: &[u8]) -> Result<Self> {
        let mut body = checked_body(bytes, RAW_LIMIT)?;
        let legacy = match &take::<8>(&mut body)? {
            b"PDR1RAW1" => true,
            b"PDR1RAW2" => false,
            _ => anyhow::bail!("ATK 原始备份格式不受支持"),
        };
        let ticks = i64::from_le_bytes(take(&mut body)?);
        let binding = take(&mut body)?;
        let mut meta = [[0; 17]; 5];
        for frame in &mut meta {
            *frame = take(&mut body)?;
        }
        let count = u32::from_le_bytes(take(&mut body)?) as usize;
        ensure!(
            count == chunks(legacy).len() && body.len() == count * 17,
            "ATK 备份帧数或文件长度无效"
        );
        let frames = (0..count)
            .map(|_| take(&mut body))
            .collect::<Result<Vec<_>>>()?;
        Self::new(legacy, ticks, binding, meta, frames)
    }

    pub fn load(path: &Path) -> Result<Self> {
        Self::decode(&read_bounded(path, RAW_LIMIT)?)
    }

    pub fn save(&self, path: &Path) -> Result<()> {
        let stored = atomic_write(path, &self.encode(), false)?;
        ensure!(
            self.same_state(&Self::decode(&stored)?),
            "ATK 原始备份写入后校验失败"
        );
        Ok(())
    }
}

pub(super) fn take<const N: usize>(body: &mut &[u8]) -> Result<[u8; N]> {
    let mut bytes = [0; N];
    body.read_exact(&mut bytes).context("ATK 数据被截断")?;
    Ok(bytes)
}

pub(super) fn checked_body(bytes: &[u8], limit: usize) -> Result<&[u8]> {
    ensure!((40..=limit).contains(&bytes.len()), "ATK 文件长度异常");
    let (body, digest) = bytes.split_at(bytes.len() - 32);
    ensure!(
        &Sha256::digest(body)[..] == digest,
        "ATK 文件完整性校验失败"
    );
    Ok(body)
}

pub(super) fn append_digest(mut body: Vec<u8>) -> Vec<u8> {
    let hash = Sha256::digest(&body);
    body.extend(hash);
    body
}

pub(super) fn read_bounded(path: &Path, limit: usize) -> Result<Vec<u8>> {
    let mut bytes = Vec::new();
    File::open(path)?
        .take(limit as u64 + 1)
        .read_to_end(&mut bytes)?;
    ensure!(bytes.len() <= limit, "ATK 文件超过大小限制");
    Ok(bytes)
}

/// Return the verified contents of the published file for format validation.
pub(super) fn atomic_write(path: &Path, bytes: &[u8], replace: bool) -> Result<Vec<u8>> {
    if replace {
        files::save_replace(path, bytes)?;
    } else {
        files::save_new(path, bytes)?;
    }
    let stored = read_bounded(path, bytes.len())?;
    ensure!(stored == bytes, "ATK 文件落盘校验失败");
    Ok(stored)
}
