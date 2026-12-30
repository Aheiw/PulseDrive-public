use super::backup::{
    atomic_write, macro_address, read_bounded, shortcut_address, ACTIONS, COUNT, SLOT_SIZE,
};
use super::{checksum, seal, Backup};
use anyhow::{ensure, Context, Result};
use serde::{Deserialize, Deserializer, Serialize};
use std::collections::HashSet;
use std::path::Path;

// Indices are stable: they are the identifiers stored by AtkMouseProfile in .pdatk.
pub const BUTTON_ACTIONS: [&str; 29] = [
    "保持原值",
    "左键",
    "右键",
    "中键",
    "侧键 1",
    "侧键 2",
    "DPI 循环",
    "DPI 增加",
    "DPI 减少",
    "向上滚动",
    "向下滚动",
    "回报率循环",
    "禁用",
    "快捷键",
    "宏 1",
    "宏 2",
    "宏 3",
    "宏 4",
    "宏 5",
    "宏 6",
    "宏 7",
    "向左滚动",
    "向右滚动",
    "连发",
    "切至档案 1",
    "切至档案 2",
    "切至档案 3",
    "循环档案",
    "禁用鼠标键",
];

const MEDIA: [(u16, &str); 20] = [
    (0x6f, "亮度提高"),
    (0x70, "亮度降低"),
    (0x183, "媒体播放器"),
    (0xb7, "停止"),
    (0xcd, "播放暂停"),
    (0xb6, "上一首"),
    (0xb5, "下一首"),
    (0xe2, "静音"),
    (0xe9, "音量提高"),
    (0xea, "音量降低"),
    (0x18a, "邮件"),
    (0x223, "主页"),
    (0x221, "搜索"),
    (0x227, "刷新"),
    (0x22a, "收藏"),
    (0x226, "停止加载"),
    (0x225, "网页前进"),
    (0x224, "网页后退"),
    (0x192, "计算器"),
    (0x194, "此电脑"),
];

pub fn key_choices() -> Vec<(u16, String)> {
    let modifiers = [
        "左 Ctrl",
        "左 Shift",
        "左 Alt",
        "左 Win",
        "右 Ctrl",
        "右 Shift",
        "右 Alt",
        "右 Win",
    ];
    let labels = [
        "Enter",
        "Esc",
        "退格",
        "Tab",
        "空格",
        "-",
        "=",
        "[",
        "]",
        "\\",
        "#",
        ";",
        "'",
        "`",
        ",",
        ".",
        "/",
        "大写锁定",
        "F1",
        "F2",
        "F3",
        "F4",
        "F5",
        "F6",
        "F7",
        "F8",
        "F9",
        "F10",
        "F11",
        "F12",
        "屏幕截图",
        "滚动锁定",
        "暂停",
        "Insert",
        "Home",
        "Page Up",
        "Delete",
        "End",
        "Page Down",
        "右",
        "左",
        "下",
        "上",
    ];
    let mouse = [
        "鼠标左键",
        "鼠标右键",
        "鼠标中键",
        "鼠标侧键 1",
        "鼠标侧键 2",
    ];
    let mut keys = Vec::new();
    keys.extend((0xe0..).zip(modifiers.map(String::from)));
    keys.extend(
        (4..).zip(
            "ABCDEFGHIJKLMNOPQRSTUVWXYZ1234567890"
                .chars()
                .map(|c| c.to_string()),
        ),
    );
    keys.extend((40..).zip(labels.map(String::from)));
    keys.extend(MEDIA.map(|(code, label)| (0x1000 + code, label.to_string())));
    keys.extend(
        mouse
            .iter()
            .enumerate()
            .map(|(i, label)| (0x2000 + (1 << i), label.to_string())),
    );
    keys
}

fn valid_key(key: u16) -> bool {
    matches!(key, 4..=0x52 | 0xe0..=0xe7 | 0x2001 | 0x2002 | 0x2004 | 0x2008 | 0x2010)
        || MEDIA.iter().any(|(code, _)| key == code + 0x1000)
}

fn key_record(key: u16, down: bool) -> [u8; 3] {
    let (kind, value) = match key {
        0x2000.. => (4, key - 0x2000),
        0x1000.. => (2, key - 0x1000),
        0xe0..=0xe7 => (0, 1 << (key - 0xe0)),
        _ => (1, key),
    };
    [
        kind | if down { 0x80 } else { 0x40 },
        value as u8,
        (value >> 8) as u8,
    ]
}

fn decode_key(raw: &[u8]) -> Option<u16> {
    let key = match raw[0] & 7 {
        0 if raw[1].is_power_of_two() => 0xe0 + raw[1].trailing_zeros() as u16,
        1 => raw[1] as u16,
        2 => 0x1000u16.checked_add(u16::from_le_bytes([raw[1], raw[2]]))?,
        4 => 0x2000 + raw[1] as u16,
        _ => return None,
    };
    (valid_key(key) && key_record(key, raw[0] & 0x80 != 0) == raw[..3]).then_some(key)
}

// Each axis uses the vendor's 50 DPI table. The second range is encoded
// with the doubled flag and a 100 DPI step, independently for X and Y.
const DPI_CODES: [u8; 200] = {
    let excluded = [
        7, 13, 20, 26, 33, 40, 46, 53, 60, 66, 73, 80, 86, 93, 100, 106, 113, 120, 126, 133, 140,
        146, 153, 160, 166, 173, 180, 186, 193, 200, 206, 213, 220, 226, 233,
    ];
    let mut codes = [0; 200];
    let mut skipped = 0;
    let mut code = 1;
    while code <= 235 {
        if skipped < excluded.len() && excluded[skipped] == code {
            skipped += 1;
        } else {
            codes[code - 1 - skipped] = code as u8;
        }
        code += 1;
    }
    codes
};

pub fn dpi_values() -> Vec<u16> {
    (200..=10_000)
        .step_by(50)
        .chain((10_100..=18_000).step_by(100))
        .collect()
}

fn encode_axes(x: u16, y: u16) -> Option<[u8; 4]> {
    let axis = |dpi: u16| {
        let step = if dpi > 10_000 { 100 } else { 50 };
        if !(200..=18_000).contains(&dpi) || !dpi.is_multiple_of(step) {
            return None;
        }
        Some(DPI_CODES[(dpi / step - 1) as usize])
    };
    let flags = (u8::from(x > 10_000) * 2) | (u8::from(y > 10_000) * 0x20);
    let mut stage = [axis(x)?, axis(y)?, flags, 0];
    seal(&mut stage);
    Some(stage)
}

fn decode_axes(stage: &[u8]) -> Option<(u16, u16)> {
    let axis = |code, flag| {
        let index = DPI_CODES.binary_search(&code).ok()? as u16;
        Some((index + 1) * if stage[2] & flag == 0 { 50 } else { 100 })
    };
    let x = axis(stage[0], 2)?;
    let y = axis(stage[1], 0x20)?;
    (encode_axes(x, y)? == stage).then_some((x, y))
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct Step {
    pub key: u16,
    pub down: bool,
    pub delay: u16,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct Profile {
    pub version: u8,
    pub rate: Option<u16>,
    pub count: Option<u16>,
    pub current: Option<u16>,
    pub debounce: Option<u16>,
    pub sleep: Option<u16>,
    pub motion_sync: Option<bool>,
    pub linear: Option<bool>,
    pub ripple: Option<bool>,
    pub lift_off: Option<u16>,
    pub indicator_effect: Option<u16>,
    pub brightness: Option<u16>,
    pub speed: Option<u16>,
    pub indicator: Option<bool>,
    pub far_distance: Option<bool>,
    #[serde(default, deserialize_with = "default_if_null")]
    pub colors: [Option<u32>; 8],
    pub x: [Option<u16>; 8],
    pub y: [Option<u16>; 8],
    pub buttons: [u8; 6],
    pub repeats: [u8; 6],
    #[serde(default, deserialize_with = "default_if_null")]
    pub fire_interval: [u8; 6],
    #[serde(default, deserialize_with = "default_if_null")]
    pub fire_times: [u8; 6],
    pub shortcuts: [Option<Vec<u16>>; 6],
    pub macros: [Option<Vec<Step>>; 7],
}

fn default_if_null<'de, T: Deserialize<'de> + Default, D: Deserializer<'de>>(
    d: D,
) -> Result<T, D::Error> {
    Ok(Option::<T>::deserialize(d)?.unwrap_or_default())
}

impl Default for Profile {
    fn default() -> Self {
        Self {
            version: 1,
            rate: None,
            count: None,
            current: None,
            debounce: None,
            sleep: None,
            motion_sync: None,
            linear: None,
            ripple: None,
            lift_off: None,
            indicator_effect: None,
            brightness: None,
            speed: None,
            indicator: None,
            far_distance: None,
            colors: [None; 8],
            x: [None; 8],
            y: [None; 8],
            buttons: [0; 6],
            repeats: [0; 6],
            fire_interval: [0; 6],
            fire_times: [0; 6],
            shortcuts: Default::default(),
            macros: Default::default(),
        }
    }
}

fn validate_steps(steps: &[Step]) -> Result<()> {
    ensure!(steps.len() <= 69, "单槽宏最多可编辑 69 个事件");
    let mut held = HashSet::new();
    for (i, step) in steps.iter().enumerate() {
        ensure!(
            valid_key(step.key) && step.delay > 0,
            "第 {} 个事件的按键或延迟无效",
            i + 1
        );
        let valid = if step.down {
            held.insert(step.key)
        } else {
            held.remove(&step.key)
        };
        ensure!(valid, "第 {} 个事件的按下和释放顺序错误", i + 1);
    }
    ensure!(held.is_empty(), "宏中仍有按键未释放");
    Ok(())
}

fn valid_shortcut(keys: &[u16]) -> bool {
    (1..=3).contains(&keys.len())
        && keys
            .iter()
            .enumerate()
            .all(|(i, &k)| valid_key(k) && !keys[..i].contains(&k))
}

impl Profile {
    pub fn demo() -> Self {
        let dpi = [400, 800, 1600, 3200, 6400, 8000, 12000, 18000].map(Some);
        Self {
            rate: Some(1000),
            count: Some(4),
            current: Some(2),
            debounce: Some(4),
            sleep: Some(60),
            motion_sync: Some(true),
            linear: Some(false),
            ripple: Some(false),
            lift_off: Some(1),
            indicator_effect: Some(1),
            brightness: Some(128),
            speed: Some(3),
            indicator: Some(true),
            far_distance: Some(false),
            x: dpi,
            y: dpi,
            buttons: [1, 2, 3, 4, 5, 6],
            colors: [
                0xff394f, 0x35aaff, 0x16cf8f, 0xffb43b, 0x9758ff, 0x36e0ec, 0xfb63ad, 0xffffff,
            ]
            .map(Some),
            ..Self::default()
        }
    }

    pub fn load(path: &Path) -> Result<Self> {
        Ok(Self::load_with_source(path)?.0)
    }

    pub fn load_with_source(path: &Path) -> Result<(Self, Vec<u8>)> {
        let bytes = read_bounded(path, 131_072)?;
        let draft: Self =
            serde_json::from_slice(bytes.strip_prefix(b"\xef\xbb\xbf").unwrap_or(&bytes))
                .context("ATK 档案无法解析")?;
        draft.validate()?;
        Ok((draft, bytes))
    }

    pub fn save(&self, path: &Path) -> Result<()> {
        self.validate()?;
        let bytes = serde_json::to_vec(self)?;
        ensure!(bytes.len() <= 131_072, "ATK 档案超过 128 KiB");
        atomic_write(path, &bytes, true)?;
        Ok(())
    }

    pub fn validate(&self) -> Result<()> {
        ensure!(self.version == 1, "ATK 档案版本不受支持");
        ensure!(
            matches!(self.rate, None | Some(125 | 250 | 500 | 1000))
                && matches!(self.debounce, None | Some(0 | 1 | 2 | 4 | 8 | 15 | 20))
                && matches!(
                    self.sleep,
                    None | Some(10 | 30 | 50 | 60 | 120 | 900 | 1800)
                )
                && matches!(self.lift_off, None | Some(1 | 2)),
            "请检查鼠标性能参数"
        );
        ensure!(
            matches!(self.indicator_effect, None | Some(1 | 2))
                && matches!(self.brightness, None | Some(16 | 128 | 255))
                && matches!(self.speed, None | Some(1 | 3 | 5))
                && self.colors.iter().flatten().all(|&c| c <= 0xff_ffff),
            "DPI 指示灯参数无效"
        );
        ensure!(
            matches!(self.count, None | Some(1..=8))
                && (1..=self.count.unwrap_or(8)).contains(&self.current.unwrap_or(1)),
            "启用档数或当前 DPI 档位无效"
        );
        for i in 0..8 {
            match (self.x[i], self.y[i]) {
                (None, None) => {}
                (Some(x), Some(y)) if encode_axes(x, y).is_some() => {}
                _ => anyhow::bail!("第 {} 档需要有效的 X 和 Y DPI", i + 1),
            }
        }
        for (i, &action) in self.buttons.iter().enumerate() {
            ensure!((action as usize) < BUTTON_ACTIONS.len(), "未知鼠标按键动作");
            match action {
                13 => ensure!(
                    self.shortcuts[i].as_deref().is_some_and(valid_shortcut),
                    "第 {} 键的快捷键需包含 1 至 3 个不同的有效按键",
                    i + 1
                ),
                14..=20 => ensure!(self.repeats[i] > 0, "宏重复码需在 1 至 255 之间"),
                23 => ensure!(
                    self.fire_interval[i] >= 3 && self.fire_times[i] <= 3,
                    "连发间隔或次数无效"
                ),
                _ => {}
            }
        }
        for (i, steps) in self.macros.iter().enumerate() {
            if let Some(steps) = steps {
                validate_steps(steps).with_context(|| format!("第 {} 个宏槽无效", i + 1))?;
            }
        }
        Ok(())
    }

    fn button_record(&self, i: usize) -> [u8; 4] {
        let action = self.buttons[i];
        let mut raw = match action {
            1..=5 => [1, 1 << (action - 1), 0, 0],
            6..=8 => [2, action - 5, 0, 0],
            9..=10 => [11, action - 8, 0, 0],
            11 => [7, 0, 0, 0],
            12 => [0, 0, 0, 0],
            13 => [5, 0, 0, 0],
            14..=20 => [6, action - 14, self.repeats[i], 0],
            21..=22 => [3, action - 20, 0, 0],
            23 => [4, self.fire_interval[i], self.fire_times[i], 0],
            24..=26 => [9, 161 + (action - 24), 0, 0],
            27 => [9, 255, 0, 0],
            28 => [1, 0, 0, 0],
            _ => unreachable!("validated nonzero action"),
        };
        seal(&mut raw);
        raw
    }

    fn import_button(&mut self, i: usize, raw: &[u8], backup: &Backup) {
        let Some(action) = button_action(raw, backup.firmware()) else {
            return;
        };
        match action {
            13 => {
                let at = shortcut_address(i);
                self.shortcuts[i] = decode_shortcut(&backup.memory[at..at + 20]);
                if self.shortcuts[i].is_none() {
                    return;
                }
            }
            14..=20 => {
                if self.macros[raw[1] as usize].is_none() {
                    return;
                }
                self.repeats[i] = raw[2];
            }
            23 => {
                self.fire_interval[i] = raw[1];
                self.fire_times[i] = raw[2];
            }
            _ => {}
        }
        self.buttons[i] = action;
    }
}

fn button_action(raw: &[u8], firmware: u16) -> Option<u8> {
    if checksum(raw) != 0 {
        return None;
    }
    match (raw[0], raw[1], raw[2]) {
        (1, 0, 0) => Some(28),
        (1, v @ (1 | 2 | 4 | 8 | 16), 0) => Some(1 + v.trailing_zeros() as u8),
        (2, v @ 1..=3, 0) => Some(5 + v),
        (11, v @ 1..=2, 0) => Some(8 + v),
        (7, 0, 0) => Some(11),
        (0, 0, 0) => Some(12),
        (5, 0, 0) => Some(13),
        (6, slot @ 0..=6, 1..) => Some(14 + slot),
        (3, v @ 1..=2, 0) => Some(20 + v),
        (4, 3.., 0..=3) => Some(23),
        (9, v @ 161..=163, 0) if firmware >= 0x0211 => Some(24 + (v - 161)),
        (9, 255, 0) if firmware >= 0x0211 => Some(27),
        _ => None,
    }
}

fn action_end(slot: &[u8], macro_slot: bool) -> Option<usize> {
    let (offset, stride, max) = if macro_slot {
        (COUNT, 5, 70)
    } else {
        (0, 3, 6)
    };
    let count = slot[offset] as usize;
    if count > max {
        return None;
    }
    let end = offset + 2 + count * stride;
    (checksum(&slot[offset..end]) == 0).then_some(end)
}

fn decode_macro(slot: &[u8]) -> Option<Vec<Step>> {
    let end = action_end(slot, true)?;
    if slot[COUNT] == 0 || slot[COUNT] > 69 {
        return None;
    }
    let mut steps = Vec::new();
    for raw in slot[ACTIONS..end - 1].as_chunks::<5>().0 {
        steps.push(Step {
            key: decode_key(raw)?,
            down: raw[0] & 0x80 != 0,
            delay: u16::from_be_bytes([raw[3], raw[4]]),
        });
    }
    validate_steps(&steps).ok()?;
    Some(steps)
}

fn decode_shortcut(slot: &[u8]) -> Option<Vec<u16>> {
    let end = action_end(slot, false)?;
    let mut keys = Vec::new();
    for raw in slot[1..end - 1]
        .as_chunks::<3>()
        .0
        .iter()
        .take(slot[0] as usize / 2)
    {
        keys.push(decode_key(raw)?);
    }
    if !valid_shortcut(&keys) {
        return None;
    }
    let mut encoded = slot.to_vec();
    encode_shortcut(&mut encoded, &keys);
    (encoded == slot).then_some(keys)
}

fn encode_shortcut(slot: &mut [u8], keys: &[u16]) {
    slot[0] = (2 * keys.len()) as u8;
    let mut pos = 1;
    for down in [true, false] {
        for &key in keys {
            slot[pos..pos + 3].copy_from_slice(&key_record(key, down));
            pos += 3;
        }
    }
    seal(&mut slot[..=pos]);
}

fn encode_macro(slot: &mut [u8], steps: &[Step]) {
    slot[COUNT] = steps.len() as u8;
    let mut pos = ACTIONS;
    for step in steps {
        slot[pos..pos + 3].copy_from_slice(&key_record(step.key, step.down));
        slot[pos + 3..pos + 5].copy_from_slice(&step.delay.to_be_bytes());
        pos += 5;
    }
    seal(&mut slot[COUNT..=pos]);
}

impl Backup {
    pub fn profile(&self) -> Result<Profile> {
        let mem = &self.memory;
        let pair = |at: usize, choices: &[u8]| {
            (checksum(&mem[at..at + 2]) == 0 && choices.contains(&mem[at]))
                .then_some(mem[at] as u16)
        };
        let flag = |at| pair(at, &[0, 1]).map(|x| x == 1);
        let mut p = Profile {
            rate: pair(0, &[1, 2, 4, 8]).map(|x| 1000 / x),
            count: pair(2, &[1, 2, 3, 4, 5, 6, 7, 8]),
            current: pair(4, &[0, 1, 2, 3, 4, 5, 6, 7]).map(|x| x + 1),
            lift_off: pair(10, &[1, 2]),
            far_distance: (self.far() < 2).then_some(self.far() == 1),
            debounce: pair(0xa9, &[0, 1, 2, 4, 8, 15, 20]),
            motion_sync: flag(0xab),
            sleep: pair(0xad, &[1, 3, 5, 6, 12, 90, 180]).map(|x| x * 10),
            linear: flag(0xaf),
            ripple: flag(0xb1),
            indicator_effect: pair(0x4c, &[1, 2]),
            brightness: pair(0x4e, &[16, 128, 255]),
            speed: pair(0x50, &[1, 3, 5]),
            indicator: flag(0x52),
            ..Profile::default()
        };
        for i in 0..8 {
            let at = 12 + i * 4;
            if let Some((x, y)) = decode_axes(&mem[at..at + 4]) {
                p.x[i] = Some(x);
                p.y[i] = Some(y);
            }
            let rgb = &mem[at + 32..at + 36];
            if checksum(rgb) == 0 {
                p.colors[i] = Some(u32::from_be_bytes([0, rgb[0], rgb[1], rgb[2]]));
            }
        }
        for (i, slot) in p.macros.iter_mut().enumerate() {
            let at = macro_address(i);
            *slot = decode_macro(&mem[at..at + SLOT_SIZE]);
        }
        for i in 0..6 {
            let block = 0x60 + (i / 2) * 8;
            if mem[block..block + 8]
                .as_chunks::<4>()
                .0
                .iter()
                .all(|r| checksum(r) == 0)
            {
                let at = 0x60 + i * 4;
                p.import_button(i, &mem[at..at + 4], self);
            }
        }
        ensure!(
            self.changed_blocks(&p)? == 0,
            "此鼠标配置无法无损导入，原始备份仍可使用"
        );
        Ok(p)
    }

    pub(super) fn edit(&self, p: &Profile) -> Result<(Vec<u8>, u8)> {
        p.validate()?;
        let mut mem = self.memory.clone();
        let current = p
            .current
            .map(|i| i - 1)
            .or_else(|| p.count.filter(|&n| mem[4] as u16 >= n).map(|n| n - 1));
        let pairs = [
            (0, p.rate.map(|rate| 1000 / rate)),
            (2, p.count),
            (4, current),
            (10, p.lift_off),
            (0x4c, p.indicator_effect),
            (0x4e, p.brightness),
            (0x50, p.speed),
            (0x52, p.indicator.map(u16::from)),
            (0xa9, p.debounce),
            (0xab, p.motion_sync.map(u16::from)),
            (0xad, p.sleep.map(|x| x / 10)),
            (0xaf, p.linear.map(u16::from)),
            (0xb1, p.ripple.map(u16::from)),
        ];
        for (at, value) in pairs {
            if let Some(value) = value {
                ensure!(
                    checksum(&mem[at..at + 2]) == 0,
                    "鼠标参数 {at:04X} 原始校验失败"
                );
                mem[at] = value as u8;
                seal(&mut mem[at..at + 2]);
            }
        }
        for i in 0..8 {
            let at = 12 + i * 4;
            if let (Some(x), Some(y)) = (p.x[i], p.y[i]) {
                mem[at..at + 4].copy_from_slice(&encode_axes(x, y).context("无效 DPI 数值")?);
            }
            if let Some(rgb) = p.colors[i] {
                mem[at + 32..at + 35].copy_from_slice(&rgb.to_be_bytes()[1..]);
                seal(&mut mem[at + 32..at + 36]);
            }
        }
        for (i, slot) in p.macros.iter().enumerate() {
            if let Some(steps) = slot {
                let at = macro_address(i);
                let data = &mut mem[at..at + SLOT_SIZE];
                ensure!(
                    action_end(data, true).is_some(),
                    "第 {} 个宏槽尚未初始化或校验失败",
                    i + 1
                );
                encode_macro(data, steps);
            }
        }
        for (i, &action) in p.buttons.iter().enumerate() {
            if action == 0 {
                continue;
            }
            if action == 13 {
                let at = shortcut_address(i);
                let data = &mut mem[at..at + 20];
                ensure!(
                    action_end(data, false).is_some(),
                    "第 {} 个快捷键原始校验失败",
                    i + 1
                );
                encode_shortcut(data, p.shortcuts[i].as_deref().context("快捷键为空")?);
            }
            let at = 0x60 + 4 * i;
            mem[at..at + 4].copy_from_slice(&p.button_record(i));
        }
        let far = p.far_distance.map(u8::from).unwrap_or(self.far());
        Ok((mem, far))
    }

    // A raw restore has to respect the same editable ranges as a normal edit,
    // even for a file with a valid digest and valid individual response frames.
    pub(super) fn validate_target(&self, mem: &[u8], far: u8) -> Result<()> {
        ensure!(
            far == self.far() || (self.far_editable() && far <= 1),
            "超远距离模式含未知参数"
        );
        ensure!(
            (1..=8).contains(&mem[2]) && mem[4] < mem[2],
            "启用的 DPI 档位范围无效"
        );
        for stage in mem[12..12 + 4 * mem[2] as usize].as_chunks::<4>().0 {
            ensure!(checksum(stage) == 0, "启用的 DPI 档位校验失败");
        }
        for (start, end, stride) in [
            (0, 6, 2),
            (10, 12, 2),
            (12, 0x4c, 4),
            (0x4c, 0x54, 2),
            (0x60, 0x78, 4),
            (0xa9, 0xb3, 2),
        ] {
            for at in (start..end).step_by(stride) {
                let old = &self.memory[at..at + stride];
                let new = &mem[at..at + stride];
                ensure!(
                    old == new || (checksum(old) == 0 && checksum(new) == 0),
                    "鼠标配置字段 {at:04X} 校验失败"
                );
            }
        }
        for i in 0..7 {
            let at = macro_address(i);
            validate_slot(
                &self.memory[at..at + SLOT_SIZE],
                &mem[at..at + SLOT_SIZE],
                true,
            )?;
        }
        let mut primary = false;
        for i in 0..6 {
            let at = shortcut_address(i);
            let shortcut = &mem[at..at + 20];
            validate_slot(&self.memory[at..at + 20], shortcut, false)?;
            let at = 0x60 + 4 * i;
            let raw = &mem[at..at + 4];
            primary |= raw == [1, 1, 0, 0x53];
            let changed = raw != &self.memory[at..at + 4];
            if changed {
                let block = 0x60 + (i / 2) * 8;
                ensure!(
                    self.memory[block..block + 8]
                        .as_chunks::<4>()
                        .0
                        .iter()
                        .all(|r| checksum(r) == 0),
                    "原始按键块校验失败"
                );
                ensure!(
                    button_action(raw, self.firmware()).is_some(),
                    "第 {} 键动作或参数无效，按键切档需要固件 2.11 及以上",
                    i + 1
                );
                if raw[0] == 5 {
                    ensure!(action_end(shortcut, false).is_some(), "快捷键槽校验失败");
                }
            }
            if raw[0] == 6 && raw[1] < 7 {
                let start = macro_address(raw[1] as usize);
                let slot = &mem[start..start + SLOT_SIZE];
                if changed || slot != &self.memory[start..start + SLOT_SIZE] {
                    ensure!(
                        slot[COUNT] > 0 && action_end(slot, true).is_some(),
                        "宏绑定需要校验通过且包含事件的宏槽"
                    );
                }
            }
        }
        ensure!(primary, "请至少保留一个鼠标左键");
        Ok(())
    }
}

fn validate_slot(old: &[u8], new: &[u8], is_macro: bool) -> Result<()> {
    if old == new {
        return Ok(());
    }
    let before = action_end(old, is_macro).context("原始快捷键或宏槽校验失败")?;
    let after = action_end(new, is_macro).context("目标快捷键或宏槽校验失败")?;
    let end = before.max(after);
    ensure!(
        (!is_macro || old[..COUNT] == new[..COUNT]) && old[end..] == new[end..],
        "快捷键或宏槽的保留区不同"
    );
    Ok(())
}
