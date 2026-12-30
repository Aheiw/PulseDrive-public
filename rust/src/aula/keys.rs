use super::{Board, Key, KEYS};
use anyhow::{bail, ensure, Context, Result};

const MODIFIERS: [&str; 8] = [
    "LCtrl", "LShift", "LAlt", "LWin", "RCtrl", "RShift", "RAlt", "RWin",
];

// Contiguous HID keyboard usages 04..65 from the observed VK table.
#[rustfmt::skip]
const ORDINARY: [&str; 98] = [
    "A", "B", "C", "D", "E", "F", "G", "H", "I", "J", "K", "L", "M", "N",
    "O", "P", "Q", "R", "S", "T", "U", "V", "W", "X", "Y", "Z",
    "1", "2", "3", "4", "5", "6", "7", "8", "9", "0",
    "Enter", "Escape", "Backspace", "Tab", "Space", "Minus", "Equal",
    "LeftBracket", "RightBracket", "Backslash", "Hash", "Semicolon", "Quote",
    "Grave", "Comma", "Period", "Slash", "CapsLock",
    "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12",
    "PrintScreen", "ScrollLock", "Pause", "Insert", "Home", "PageUp",
    "Delete", "End", "PageDown", "Right", "Left", "Down", "Up",
    "NumLock", "NumDivide", "NumMultiply", "NumMinus", "NumPlus", "NumEnter",
    "Num1", "Num2", "Num3", "Num4", "Num5", "Num6", "Num7", "Num8", "Num9",
    "Num0", "NumDecimal", "BackslashIso", "Application",
];

const EXTRA: &[(u8, &str)] = &[
    (0x68, "F13"),
    (0x85, "NumComma"),
    (0x87, "Ro"),
    (0x88, "Kana"),
    (0x89, "Yen"),
    (0x8a, "Convert"),
    (0x8b, "NonConvert"),
    (0x90, "Hangul"),
    (0x91, "Hanja"),
];

// Keep the picker and the decoder in sync with the same action records.
macro_rules! actions {
    ($($name:literal => $value:literal),* $(,)?) => {
        pub const ACTIONS: &[&str] = &["Default", $($name),*];
        const SPECIAL: &[(&str, u32)] = &[$(($name, $value)),*];
    };
}

actions! {
    "Builtin:Disable" => 0x00000000,
    "Mouse:Left" => 0x01010100,
    "Mouse:Right" => 0x01020100,
    "Mouse:Middle" => 0x01030100,
    "Mouse:DoubleClick" => 0x01010200,
    "Mouse:Back" => 0x01040100,
    "Mouse:Forward" => 0x01050100,
    "Mouse:WheelUp" => 0x01080000,
    "Mouse:WheelDown" => 0x01090000,
    "Media:PlayPause" => 0x020000cd,
    "Media:Mute" => 0x020000e2,
    "Media:Stop" => 0x020000b7,
    "Media:Previous" => 0x020000b6,
    "Media:Next" => 0x020000b5,
    "Media:VolumeUp" => 0x020000e9,
    "Media:VolumeDown" => 0x020000ea,
    "Media:BrowserHome" => 0x02000223,
    "Media:Calculator" => 0x02000192,
    "Media:Mail" => 0x0200018a,
    "Media:MyComputer" => 0x02000194,
    "Media:Favorites" => 0x0200022a,
    "Media:BrightnessUp" => 0x0200006f,
    "Media:BrightnessDown" => 0x02000070,
    "Media:Player" => 0x02000183,
    "Media:Search" => 0x02000221,
    "Media:BrowserBack" => 0x02000224,
    "Media:BrowserForward" => 0x02000225,
    "Media:BrowserStop" => 0x02000226,
    "Media:BrowserRefresh" => 0x02000227,
    "Builtin:LockWin" => 0x07000001,
    "Builtin:Bluetooth1" => 0x07000005,
    "Builtin:Bluetooth2" => 0x07000006,
    "Builtin:Bluetooth3" => 0x07000007,
    "Builtin:Wireless24G" => 0x07000008,
    "Builtin:BatteryLighting" => 0x0700000c,
    "Builtin:WindowsMode" => 0x07000018,
    "Builtin:AndroidMode" => 0x07000019,
    "Builtin:MacMode" => 0x0700001a,
    "Builtin:IosMode" => 0x0700001b,
}

pub(super) fn key_name(usage: u8) -> Option<&'static str> {
    match usage {
        4..=0x65 => Some(ORDINARY[usize::from(usage - 4)]),
        0xe0..=0xe7 => Some(MODIFIERS[usize::from(usage - 0xe0)]),
        _ => EXTRA
            .iter()
            .find(|(id, _)| *id == usage)
            .map(|&(_, name)| name),
    }
}

pub(super) fn canonical(name: &str) -> &str {
    match name {
        "Ctrl" => "LCtrl",
        "Alt" => "LAlt",
        "Shift" => "LShift",
        other => other,
    }
}

pub fn usage(name: &str) -> Result<u8> {
    let name = canonical(name);
    if let Some(index) = MODIFIERS.iter().position(|s| s.eq_ignore_ascii_case(name)) {
        return Ok(0xe0 + index as u8);
    }
    if let Some(index) = ORDINARY.iter().position(|s| s.eq_ignore_ascii_case(name)) {
        return Ok(4 + index as u8);
    }
    if let Some(&(id, _)) = EXTRA.iter().find(|(_, s)| s.eq_ignore_ascii_case(name)) {
        return Ok(id);
    }
    for key in KEYS {
        if key.label.eq_ignore_ascii_case(name) && key.label != "FN" {
            let [_, _, _, id] = key.factory(false).unwrap();
            return Ok(id);
        }
    }
    bail!("键盘没有已确认的编码：{name}")
}

fn chord(text: &str) -> Result<[u8; 4]> {
    let mut record = [0; 4];
    for name in text.split('+') {
        let id = usage(name.trim())?;
        if id >= 0xe0 {
            let flag = 1 << (id - 0xe0);
            ensure!(record[1] & flag == 0, "组合键包含重复修饰键");
            record[1] |= flag;
        } else if record[3] == 0 {
            record[3] = id;
        } else {
            ensure!(
                record[2] == 0 && record[3] != id,
                "组合键最多包含两个不同的普通键"
            );
            record[2] = id;
        }
    }
    Ok(record)
}

pub(super) fn decode(bytes: [u8; 4]) -> Option<String> {
    if let Some(&(name, _)) = SPECIAL
        .iter()
        .find(|(_, value)| *value == u32::from_be_bytes(bytes))
    {
        return Some(name.into());
    }
    let [kind, mask, second, first] = bytes;
    if kind != 0 || (second != 0 && (first == 0 || second == first)) {
        return None;
    }
    let mut names = Vec::new();
    for (i, &modifier) in MODIFIERS.iter().enumerate() {
        if mask & (1 << i) != 0 {
            names.push(modifier);
        }
    }
    for key in [first, second] {
        if key >= 0xe0 {
            return None;
        }
        if key != 0 {
            names.push(key_name(key)?);
        }
    }
    Some(names.join("+"))
}

fn factory_action(key: &Key, fn1: bool) -> Result<[u8; 4]> {
    let bytes = key.factory(fn1).context("该键位缺少已确认的默认映射")?;
    ensure!(!matches!(bytes, [7, 0, 0, 4 | 10]), "此内置功能禁止指派");
    Ok(bytes)
}

pub(super) fn writable_key(index: usize) -> Result<&'static Key> {
    let key = KEYS.get(index).context("请选择有效键位")?;
    ensure!(key.writable(), "FN 与 F1 至 F12 保留原映射");
    Ok(key)
}

impl Board {
    pub fn assignment(&self, fn1: bool, key: usize) -> String {
        let Some(key) = KEYS.get(key) else {
            return String::new();
        };
        let offset = key.slot * 4;
        let record = &self.data[1 + usize::from(fn1)][offset..offset + 4];
        let bytes: [u8; 4] = record.try_into().unwrap();
        match bytes {
            [3, _, _, index] => format!("宏 #{}", u16::from(index) + 1),
            [13, 0, 0, 0] => "FN".into(),
            [0, 0, 0, 0] if fn1 => "未指派".into(),
            _ => decode(bytes).unwrap_or_else(|| format!("0x{}", hex::encode_upper(record))),
        }
    }

    pub fn assign(&mut self, fn1: bool, key: usize, action: &str) -> Result<()> {
        let key = writable_key(key)?;
        let bytes = if action == "Default" {
            factory_action(key, fn1)?
        } else if let Some(&(_, value)) = SPECIAL.iter().find(|(name, _)| *name == action) {
            value.to_be_bytes()
        } else {
            chord(action)?
        };
        let offset = key.slot * 4;
        self.data[1 + usize::from(fn1)][offset..offset + 4].copy_from_slice(&bytes);
        Ok(())
    }

    pub(super) fn check_keys(&self, desired: &Self) -> Result<()> {
        if self.data[..3] == desired.data[..3] {
            return Ok(());
        }
        let mut uses_macro = self.data[0] != desired.data[0];
        for index in 1..=2 {
            for (slot, record) in desired.data[index][..508]
                .as_chunks::<4>()
                .0
                .iter()
                .enumerate()
            {
                uses_macro |= record[0] == 3;
                if record == &self.data[index][slot * 4..slot * 4 + 4] {
                    continue;
                }
                let key = KEYS
                    .iter()
                    .find(|k| k.slot == slot && k.writable())
                    .context("配置试图修改受保护的键位")?;
                let bytes = *record;
                ensure!(
                    decode(bytes).is_some()
                        || factory_action(key, index == 2).ok() == Some(bytes)
                        || matches!(bytes, [3, 1, 1..=255, _] | [3, 2 | 4, 1, _]),
                    "键位 {} 的新映射未确认",
                    key.label
                );
            }
        }
        if uses_macro {
            desired.check_references(desired.macro_names()?.len())?;
        }
        Ok(())
    }
}
