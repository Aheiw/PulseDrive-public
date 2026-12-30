//! AULA F87 Pro. The Windows transport owns the interface lock for the entire
//! call, including verification and any rollback.
mod assignment;
mod keys;
mod layout;
mod lighting;
mod macros;
mod storage;
#[cfg(test)]
mod tests;
mod wired;
mod wireless;

use crate::transport::Endpoint;
use anyhow::{ensure, Result};
use sha2::{Digest, Sha256};
use std::path::Path;
use std::time::{Duration, Instant};

pub use assignment::Assignments;
pub use keys::{usage, ACTIONS};
pub use layout::{Key, KEYS};
pub use lighting::{Effect, EFFECTS, SLEEP};
pub use macros::{Macro, Step};
pub use storage::pending;
pub use wired::{apply, is_wired, play_music, read, recover, WiredRecovery};
pub use wireless::{
    apply_wireless, battery, is_wireless, read_wireless, recover_wireless, Rgb,
    Settings as WirelessSettings, Wireless, WIRELESS_EFFECTS,
};

const SIZES: [usize; 6] = [4096, 512, 512, 384, 512, 128];
const NAMES: [&str; 6] = ["设备宏", "KEY", "FN1", "逐键颜色", "调色板", "灯效与设置"];
const MAGIC: &[u8] = b"PDF87B01";
const FINGERPRINT: [u8; 6] = [3, 0, 0, 0, 1, 11];
const SIGNATURE: [u8; 2] = [0x5a, 0xa5];

fn descriptor(endpoint: &Endpoint) -> String {
    format!(
        "{:04X}:{:04X}:{:04X}:{:04X}",
        endpoint.vid, endpoint.pid, endpoint.usage_page, endpoint.usage
    )
}

fn binding(endpoint: &Endpoint) -> [u8; 32] {
    let text = format!("{}|{}", endpoint.path.to_uppercase(), descriptor(endpoint));
    Sha256::digest(text.as_bytes()).into()
}

#[derive(Clone, Copy)]
struct Deadline(Instant);

impl Deadline {
    fn seconds(seconds: u64) -> Self {
        Self(Instant::now() + Duration::from_secs(seconds))
    }

    fn left(self) -> Result<Duration> {
        let left = self.0.saturating_duration_since(Instant::now());
        ensure!(!left.is_zero(), "键盘操作超时");
        Ok(left)
    }

    fn wait(self, millis: u64) -> Result<()> {
        let duration = Duration::from_millis(millis);
        ensure!(self.left()? > duration, "键盘操作超时");
        #[cfg(not(test))]
        std::thread::sleep(duration);
        Ok(())
    }
}

/// Exact six-block device state. Opaque bytes are retained in every draft.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Board {
    binding: [u8; 32],
    data: [Vec<u8>; 6],
}

impl Board {
    pub fn is_bound(&self) -> bool {
        self.binding != [0; 32]
    }

    /// The zero binding cannot match a real HID interface.
    pub fn demo() -> Self {
        let mut data = SIZES.map(|n| vec![0; n]);
        for (layer, matrix) in data[1..=2].iter_mut().enumerate() {
            for key in &KEYS {
                if let Some(record) = key.factory(layer == 1) {
                    let offset = key.slot * 4;
                    matrix[offset..offset + 4].copy_from_slice(&record);
                }
            }
            matrix[510..].copy_from_slice(&SIGNATURE);
        }
        data[4][506..508].copy_from_slice(&SIGNATURE);
        data[5][126..].copy_from_slice(&SIGNATURE);
        data[5][10] = 3;
        data[5][0x18] = 10;
        for row in data[5][0x3a..0x5e].as_chunks_mut::<2>().0 {
            row.copy_from_slice(&[2, 0x47]);
        }
        Self {
            binding: [0; 32],
            data,
        }
    }

    fn validated(binding: [u8; 32], data: [Vec<u8>; 6]) -> Result<Self> {
        ensure!(
            data.iter()
                .zip(SIZES)
                .all(|(block, size)| block.len() == size)
                && data[1][508..] == [0, 0, 0x5a, 0xa5]
                && data[2][508..] == [0, 0, 0x5a, 0xa5]
                && data[4][506..508] == SIGNATURE
                && data[5][126..] == SIGNATURE,
            "键盘板载配置不完整或签名错误"
        );
        Ok(Self { binding, data })
    }

    pub fn changes(&self, other: &Self) -> Result<Vec<&'static str>> {
        ensure!(self.binding == other.binding, "配置与键盘接口不匹配");
        Ok(NAMES
            .iter()
            .enumerate()
            .filter_map(|(i, &name)| (self.data[i] != other.data[i]).then_some(name))
            .collect())
    }

    fn check_changes(&self, desired: &Self) -> Result<()> {
        self.changes(desired)?;
        self.check_keys(desired)?;
        self.check_lighting(desired)
    }

    fn encode(&self) -> Vec<u8> {
        let mut bytes = MAGIC.to_vec();
        bytes.extend_from_slice(&self.binding);
        for block in &self.data {
            bytes.extend_from_slice(block);
        }
        bytes.extend_from_slice(&Sha256::digest(&bytes));
        bytes
    }

    fn decode(bytes: &[u8]) -> Result<Self> {
        let body = 40 + SIZES.iter().sum::<usize>();
        ensure!(
            bytes.len() == body + 32
                && bytes.starts_with(MAGIC)
                && Sha256::digest(&bytes[..body])[..] == bytes[body..],
            "键盘备份损坏或版本不兼容"
        );
        let mut start = 40;
        let data = SIZES.map(|len| {
            let block = bytes[start..start + len].to_vec();
            start += len;
            block
        });
        Self::validated(bytes[8..40].try_into()?, data)
    }

    pub fn load(path: &Path) -> Result<Self> {
        Ok(Self::load_with_source(path)?.0)
    }

    pub fn load_with_source(path: &Path) -> Result<(Self, Vec<u8>)> {
        let bytes = storage::read_file(path, 72 + SIZES.iter().sum::<usize>())?;
        Ok((Self::decode(&bytes)?, bytes))
    }

    pub fn save(&self, path: &Path) -> Result<()> {
        storage::save_new(path, &self.encode())
    }
}
