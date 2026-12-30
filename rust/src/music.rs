//! F87 music lighting. The keyboard service owns the write gate, backup,
//! periodic identity check and stop/verify sequence, including error exits.
mod effects;
mod spectrum;
#[cfg(windows)]
mod wasapi;

use anyhow::{ensure, Result};
use std::path::Path;
use std::sync::atomic::{AtomicBool, Ordering};

use crate::{aula, transport::Transport};

pub const MODES: [&str; 11] = [
    "音频轻舞 - 轻柔",
    "光彩夺目 - 摇滚",
    "云起雪飞 - 常规",
    "光场变化 - 人声",
    "溪水潺潺 - 常规",
    "百花争艳 - 激情",
    "珠落玉盘 - 摇滚",
    "彩云逐月 - 激情",
    "高山流水 - 激情",
    "飘雨如丝 - 常规",
    "跑马测试",
];

pub const COLORS: [&str; 9] = ["混色", "红", "橙", "黄", "绿", "青", "蓝", "紫", "白"];
const FIXED_RGB: [u32; 8] = [
    0xFF1818, 0xFF6600, 0xFFDD00, 0x00FF44, 0x11CCFF, 0x2255FF, 0xAA22FF, 0xFFFFFF,
];

pub const BANDS_HZ: [u32; 23] = [
    30, 60, 100, 160, 240, 300, 350, 400, 440, 500, 600, 800, 1000, 1500, 2000, 2600, 3000, 4000,
    6000, 8000, 10000, 14000, 16000,
];
type Bands = [u8; BANDS_HZ.len()];

#[derive(Debug, Clone, Copy)]
pub struct Settings {
    /// Zero-based indices into MODES and COLORS.
    pub mode: usize,
    pub color: usize,
    pub gain: f32,
    pub smooth: f32,
}

impl Default for Settings {
    fn default() -> Self {
        Self {
            mode: 0,
            color: 0,
            gain: 2.0,
            smooth: 0.45,
        }
    }
}

impl Settings {
    fn validate(self) -> Result<()> {
        ensure!(
            self.mode < MODES.len()
                && self.color < COLORS.len()
                && (0.0..=8.0).contains(&self.gain)
                && (0.0..=0.98).contains(&self.smooth),
            "音乐律动参数超出范围"
        );
        Ok(())
    }
}

#[derive(Debug, Default, Clone, Copy)]
pub struct Monitor {
    /// Peak in 0..=1. Each band is in 0..=100. None signals peak-only mode.
    pub peak: f32,
    pub bands: Option<Bands>,
}

/// Run on a worker thread. Keep the transport exclusively until this returns,
/// including the stop verification that follows a cancellation request.
#[cfg(windows)]
pub fn play(
    transport: &mut dyn Transport,
    directory: &Path,
    settings: Settings,
    stop: &AtomicBool,
    mut update: impl FnMut(Monitor),
) -> Result<()> {
    settings.validate()?;
    if stop.load(Ordering::Acquire) {
        return Ok(());
    }
    let mut animation = effects::Animation::new(settings);
    let mut output = wasapi::Output::open(settings)?;
    aula::play_music(transport, directory, || {
        if stop.load(Ordering::Acquire) {
            return Ok(None);
        }
        let monitor = output.read()?;
        update(monitor);
        if stop.load(Ordering::Acquire) {
            return Ok(None);
        }
        Ok(Some(animation.frame(monitor)))
    })
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn rejects_invalid_settings_before_opening_audio_or_hid() {
        let base = Settings::default();
        assert!(base.validate().is_ok());
        for settings in [
            Settings {
                mode: MODES.len(),
                ..base
            },
            Settings {
                color: COLORS.len(),
                ..base
            },
            Settings {
                gain: f32::NAN,
                ..base
            },
            Settings { gain: 8.1, ..base },
            Settings {
                smooth: 0.99,
                ..base
            },
        ] {
            assert!(settings.validate().is_err());
        }
    }
}
