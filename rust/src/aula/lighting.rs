use super::{storage, Board, KEYS};
use anyhow::{ensure, Context, Result};
use std::path::Path;

const CHANNEL: usize = 126;
const COLOR_HEADER: &str = "PULSEDRIVE-F87-PER-KEY-RGB-DRAFT-V1";
pub const SLEEP: [u8; 10] = [0, 2, 3, 4, 6, 8, 10, 20, 30, 40];

#[derive(Debug, Clone, Copy)]
pub struct Effect {
    pub name: &'static str,
    pub speed: bool,
    pub brightness: bool,
    pub color: bool,
    code: u8,
}

const fn effect(name: &'static str, code: u8) -> Effect {
    Effect {
        name,
        code,
        speed: matches!(code, 2..=18),
        brightness: matches!(code, 1..=18),
        color: matches!(code, 1 | 2 | 4..=14 | 18),
    }
}

pub const EFFECTS: [Effect; 20] = [
    effect("常亮模式", 1),
    effect("呼吸模式", 2),
    effect("梦幻彩虹", 3),
    effect("一触即发", 4),
    effect("雨中漫步", 5),
    effect("彩虹轮盘", 6),
    effect("涟漪扩散", 7),
    effect("繁星点点", 8),
    effect("踏雪无痕", 9),
    effect("川流不息", 10),
    effect("随波逐流", 11),
    effect("如影随形", 12),
    effect("正弦光波", 13),
    effect("左右扫描", 14),
    effect("旋转风车", 15),
    effect("七彩瀑布", 16),
    effect("花开富贵", 17),
    effect("旋转风暴", 18),
    effect("自定义模式", 21),
    effect("关闭", 0),
];

impl Board {
    pub fn effect(&self) -> Option<usize> {
        let led = &self.data[5];
        EFFECTS
            .iter()
            .position(|e| e.code == led[10] && led[9] == u8::from(e.code == 21))
    }

    pub fn effect_params(&self, index: usize) -> (u8, u8, u8) {
        if index >= 18 {
            return (0, 0, 0);
        }
        let row = &self.data[5][0x3a + 2 * index..];
        (row[0], row[1] >> 4, row[1] & 15)
    }

    pub fn set_effect(
        &mut self,
        index: usize,
        speed: Option<u8>,
        brightness: Option<u8>,
        color: Option<u8>,
    ) -> Result<()> {
        let mode = EFFECTS.get(index).context("请选择有效灯效")?;
        ensure!(
            speed.is_none_or(|v| mode.speed && v <= 4),
            "此灯效不支持该速度"
        );
        ensure!(
            brightness.is_none_or(|v| mode.brightness && v <= 4),
            "此灯效不支持该亮度"
        );
        ensure!(
            color.is_none_or(|v| mode.color && v <= 7),
            "此灯效不支持该颜色"
        );
        let led = &mut self.data[5];
        led[9] = u8::from(mode.code == 21);
        led[10] = mode.code;
        // LedOpt row order, independent of the protocol's hardware effect ID.
        let row = &mut led[0x3a + 2 * index..];
        if let Some(value) = speed {
            row[0] = value;
        }
        if let Some(value) = brightness {
            row[1] = value << 4 | row[1] & 15;
        }
        if let Some(value) = color {
            row[1] = row[1] & 0xf0 | value;
        }
        Ok(())
    }

    pub fn debounce(&self) -> u8 {
        self.data[5][3]
    }

    pub fn set_debounce(&mut self, raw: u8) -> Result<()> {
        ensure!(raw <= 4, "防抖值超出支持范围");
        self.data[5][3] = raw;
        Ok(())
    }

    pub fn sleep(&self) -> u8 {
        self.data[5][0x18]
    }

    pub fn set_sleep(&mut self, half_minutes: u8) -> Result<()> {
        ensure!(SLEEP.contains(&half_minutes), "请选择有效休眠时间");
        self.data[5][0x18] = half_minutes;
        Ok(())
    }

    pub fn palette(&self, index: usize) -> [u8; 3] {
        if index >= 91 {
            return [0; 3];
        }
        let rgb = &self.data[4][0x15 + index * 3..];
        [rgb[0], rgb[1], rgb[2]]
    }

    pub fn set_palette(&mut self, index: usize, rgb: [u8; 3]) -> Result<()> {
        ensure!(index < 91, "调色板仅支持 91 个颜色槽");
        let offset = 0x15 + index * 3;
        self.data[4][offset..offset + 3].copy_from_slice(&rgb);
        Ok(())
    }

    fn led_color(&self, slot: usize) -> [u8; 3] {
        let data = &self.data[3];
        [data[slot], data[slot + CHANNEL], data[slot + CHANNEL * 2]]
    }

    pub fn color(&self, key: usize) -> [u8; 3] {
        KEYS.get(key)
            .map(|key| self.led_color(key.slot))
            .unwrap_or_default()
    }

    pub fn set_color(&mut self, key: usize, rgb: [u8; 3]) -> Result<()> {
        let slot = KEYS.get(key).context("请选择有效键位")?.slot;
        for (plane, value) in rgb.into_iter().enumerate() {
            self.data[3][slot + plane * CHANNEL] = value;
        }
        self.set_effect(18, None, None, None)
    }

    pub fn save_colors(&self, path: &Path) -> Result<()> {
        let mut text = format!("{COLOR_HEADER}\n");
        for index in 0..CHANNEL {
            let rgb = hex::encode_upper(self.led_color(index));
            text.push_str(&format!("{index:03}=#{rgb}\n"));
        }
        storage::save_draft(path, text.as_bytes())
    }

    pub fn load_colors(&mut self, path: &Path) -> Result<()> {
        let text = String::from_utf8(storage::read_file(path, 4096)?)?;
        let mut lines = text.lines();
        ensure!(
            lines.next() == Some(COLOR_HEADER) && text.ends_with('\n'),
            "色稿格式错误"
        );
        let mut colors = [0; 3 * CHANNEL];
        for index in 0..CHANNEL {
            let code = lines
                .next()
                .and_then(|line| line.strip_prefix(&format!("{index:03}=#")))
                .context("请按顺序列出全部 126 个颜色槽")?;
            let mut rgb = [0; 3];
            hex::decode_to_slice(code, &mut rgb).context("色稿的 RGB 值无效")?;
            for (plane, value) in rgb.into_iter().enumerate() {
                colors[index + plane * CHANNEL] = value;
            }
        }
        ensure!(lines.next().is_none(), "色稿包含多余数据");
        self.data[3][..colors.len()].copy_from_slice(&colors);
        self.set_effect(18, None, None, None)
    }

    pub(super) fn check_lighting(&self, desired: &Self) -> Result<()> {
        ensure!(
            self.data[3][378..] == desired.data[3][378..],
            "逐键颜色尾部被修改"
        );
        ensure!(
            self.data[4][..0x15] == desired.data[4][..0x15]
                && self.data[4][294..] == desired.data[4][294..],
            "修改超出调色板范围"
        );
        let led = &self.data[5];
        let target = &desired.data[5];
        for (offset, (&old, &new)) in led.iter().zip(target).enumerate() {
            if old == new {
                continue;
            }
            let valid = match offset {
                3 => new <= 4,
                9 | 10 => desired.effect().is_some(),
                0x18 => SLEEP.contains(&new),
                0x3a..=0x5d if offset % 2 == 0 => new <= 4,
                0x3a..=0x5d => {
                    (old >> 4 == new >> 4 || new >> 4 <= 4)
                        && (old & 15 == new & 15 || new & 15 <= 7)
                }
                _ => false,
            };
            ensure!(valid, "非法的灯效或设置修改，位置 {offset:#04X}");
        }
        Ok(())
    }
}
