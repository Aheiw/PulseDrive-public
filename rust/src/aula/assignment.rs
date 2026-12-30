use super::{keys, layout::ORIGINAL, macros, storage, Board, Macro, ACTIONS, KEYS};
use anyhow::{bail, ensure, Context, Result};
use serde::{Deserialize, Serialize};
use std::{collections::HashSet, path::Path};

const FORMAT: &str = "pulsedrive-f87pro-assignment-draft";
const DEVICE: &str = "aula-f87pro";
const LIMIT: usize = 32768;

#[derive(Clone, Debug, PartialEq, Eq, Serialize, Deserialize)]
enum Kind {
    Unassigned,
    KeyboardKey,
    MouseButton,
    Media,
    Builtin,
    Chord,
    Macro,
    OfficialRaw,
}

#[derive(Clone, Debug, PartialEq, Eq, Serialize, Deserialize)]
#[serde(deny_unknown_fields)]
struct Record {
    key: usize,
    kind: Kind,
    #[serde(skip_serializing_if = "Option::is_none")]
    value: Option<String>,
}

#[derive(Clone, Debug, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
pub struct Assignments {
    format: String,
    schema_version: u8,
    device: String,
    pub name: String,
    key: Vec<Record>,
    fn1: Vec<Record>,
}

fn valid_text(text: &str, limit: usize) -> bool {
    !text.is_empty()
        && text.trim() == text
        && text.encode_utf16().count() <= limit
        && !text.chars().any(char::is_control)
}

fn supported(name: &str) -> bool {
    macros::host_name(name).is_ok_and(|v| v == name && !v.starts_with("鼠标"))
}

impl Record {
    fn new(index: usize, kind: Kind, value: &str) -> Self {
        Self {
            key: index + 1,
            kind,
            value: (!value.is_empty()).then(|| value.to_owned()),
        }
    }

    fn original(index: usize, fn1: bool) -> Self {
        let (base, function) = ORIGINAL[index];
        match if fn1 { function } else { Some(base) } {
            Some(raw) => Self::new(index, Kind::OfficialRaw, raw),
            None => Self::new(index, Kind::Unassigned, ""),
        }
    }

    fn action(index: usize, text: &str) -> Self {
        let (kind, value) = match text.split_once(':') {
            Some(("Builtin", value)) => (Kind::Builtin, value),
            Some(("Media", value)) => (Kind::Media, value),
            Some(("Mouse", value)) => (Kind::MouseButton, value),
            Some(("Macro", value)) => (Kind::Macro, value),
            _ if text.contains('+') => (Kind::Chord, text),
            _ => (Kind::KeyboardKey, text),
        };
        Self::new(index, kind, value)
    }

    fn validate(&self) -> Result<()> {
        let value = self.value.as_deref().unwrap_or_default();
        if self.kind == Kind::Unassigned {
            ensure!(value.is_empty(), "未指派的键位包含多余数据");
            return Ok(());
        }
        ensure!(valid_text(value, 128), "K{} 的指派值无效", self.key);
        let valid = match self.kind {
            Kind::KeyboardKey => supported(value),
            Kind::Builtin => {
                matches!(value, "ResetKeyboard" | "LockKeyboard")
                    || ACTIONS
                        .iter()
                        .any(|s| s.strip_prefix("Builtin:") == Some(value))
            }
            Kind::Chord => {
                let mut names = HashSet::new();
                value
                    .split('+')
                    .all(|key| supported(key) && names.insert(keys::canonical(key)))
                    && (2..=8).contains(&names.len())
            }
            _ => true,
        };
        ensure!(valid, "K{} 的按键或组合键无效", self.key);
        Ok(())
    }

    fn display(&self) -> String {
        let value = self.value.as_deref().unwrap_or_default();
        match self.kind {
            Kind::Unassigned => "未指派".into(),
            Kind::MouseButton => format!("Mouse:{value}"),
            Kind::Media => format!("Media:{value}"),
            Kind::Builtin => format!("Builtin:{value}"),
            Kind::Macro => format!("Macro:{value}"),
            _ => value.into(),
        }
    }
}

impl Default for Assignments {
    fn default() -> Self {
        let layer = |function| {
            (0..KEYS.len())
                .map(|i| Record::original(i, function))
                .collect()
        };
        Self {
            format: FORMAT.into(),
            schema_version: 1,
            device: DEVICE.into(),
            name: "F87 Pro".into(),
            key: layer(false),
            fn1: layer(true),
        }
    }
}

impl Assignments {
    pub fn from_board(board: &Board) -> Self {
        let mut draft = Self::default();
        let macros = board.macro_names().unwrap_or_default();
        for (function, layer) in [(false, &mut draft.key), (true, &mut draft.fn1)] {
            for (i, record) in layer.iter_mut().enumerate() {
                let key = KEYS[i];
                let offset = key.slot * 4;
                let data = &board.data[1 + usize::from(function)];
                let bytes: [u8; 4] = data[offset..offset + 4].try_into().unwrap();
                if key.factory(function).unwrap_or_default() == bytes {
                    continue;
                }
                *record = match bytes {
                    [3, 1, 1..=255, slot] | [3, 2 | 4, 1, slot]
                        if macros
                            .get(slot as usize)
                            .is_some_and(|s| valid_text(s, 128)) =>
                    {
                        Record::new(i, Kind::Macro, &macros[slot as usize])
                    }
                    _ => match keys::decode(bytes).map(|action| Record::action(i, &action)) {
                        Some(record) if record.validate().is_ok() => record,
                        _ => Record::new(
                            i,
                            Kind::OfficialRaw,
                            &format!("Matrix:{}", hex::encode_upper(bytes)),
                        ),
                    },
                };
            }
        }
        draft
    }

    pub fn load(path: &Path) -> Result<Self> {
        Ok(Self::load_with_source(path)?.0)
    }

    pub fn load_with_source(path: &Path) -> Result<(Self, Vec<u8>)> {
        let bytes = storage::read_file(path, LIMIT)?;
        if path
            .extension()
            .is_some_and(|ext| ext.eq_ignore_ascii_case("dct"))
        {
            return Ok((Self::from_official(&bytes)?, bytes));
        }
        let mut draft: Self =
            serde_json::from_slice(bytes.strip_prefix(b"\xef\xbb\xbf").unwrap_or(&bytes))?;
        for record in draft.key.iter_mut().chain(&mut draft.fn1) {
            if record.kind == Kind::Unassigned && record.value.as_deref() == Some("") {
                record.value = None;
            }
        }
        draft.key.sort_by_key(|v| v.key);
        draft.fn1.sort_by_key(|v| v.key);
        draft.validate()?;
        Ok((draft, bytes))
    }

    fn validate(&self) -> Result<()> {
        ensure!(
            self.format == FORMAT && self.schema_version == 1 && self.device == DEVICE,
            "键位档案版本或设备不匹配"
        );
        ensure!(
            valid_text(&self.name, 64),
            "键位方案名称应为 1 至 64 个字符"
        );
        for layer in [&self.key, &self.fn1] {
            ensure!(layer.len() == KEYS.len(), "每层必须恰好包含 87 个键位");
            for (index, record) in layer.iter().enumerate() {
                ensure!(record.key == index + 1, "键位重复、缺失或越界");
                record.validate()?;
            }
        }
        Ok(())
    }

    pub fn save(&self, path: &Path) -> Result<()> {
        self.validate()?;
        let bytes = serde_json::to_vec(self)?;
        ensure!(bytes.len() <= LIMIT, "键位档案超过 32 KiB");
        storage::save_draft(path, &bytes)
    }

    pub fn references(&self, name: &str) -> bool {
        self.key.iter().chain(&self.fn1).any(|r| {
            r.kind == Kind::Macro
                && r.value
                    .as_ref()
                    .is_some_and(|v| v.to_lowercase() == name.to_lowercase())
        })
    }

    pub fn description(&self, function: bool, index: usize) -> Option<String> {
        let record = if function { &self.fn1 } else { &self.key }.get(index)?;
        Some(if record == &Record::original(index, function) {
            "默认".into()
        } else {
            record.display()
        })
    }

    pub fn set(&mut self, function: bool, index: usize, action: &str) -> Result<()> {
        let layer = if function {
            &mut self.fn1
        } else {
            &mut self.key
        };
        let entry = layer.get_mut(index).context("键位越界")?;
        let record = match action {
            "Default" => Record::original(index, function),
            "Unassigned" => Record::new(index, Kind::Unassigned, ""),
            _ => Record::action(index, action),
        };
        record.validate()?;
        *entry = record;
        Ok(())
    }

    // Work on a clone: a missing macro or unsupported action leaves the editor intact.
    pub fn merge(
        &self,
        board: &Board,
        function: bool,
        selected: Option<usize>,
        library: &[Macro],
    ) -> Result<Board> {
        self.validate()?;
        let layer = if function { &self.fn1 } else { &self.key };
        ensure!(selected.is_none_or(|index| index < layer.len()), "键位越界");
        let mut edited = board.clone();
        for (index, record) in layer.iter().enumerate() {
            if selected.is_some_and(|i| i != index) {
                continue;
            }
            let original = *record == Record::original(index, function);
            if selected.is_none() && original {
                continue;
            }
            let value = record.value.as_deref().unwrap_or_default();
            match record.kind {
                Kind::Macro => {
                    let name = value.to_lowercase();
                    let mut found = library.iter().filter(|m| m.name.to_lowercase() == name);
                    let sequence = found
                        .next()
                        .with_context(|| format!("请先将宏「{value}」保存到宏库"))?;
                    ensure!(found.next().is_none(), "宏库中存在同名宏「{value}」");
                    edited.bind_macro(function, index, sequence)?;
                }
                Kind::OfficialRaw if original => edited.assign(function, index, "Default")?,
                Kind::OfficialRaw | Kind::Unassigned => {
                    bail!("K{} 的原始值或空指派仅可在本地保存", index + 1)
                }
                _ => edited
                    .assign(function, index, &record.display())
                    .with_context(|| format!("无法转换 K{}", index + 1))?,
            }
        }
        board.check_changes(&edited)?;
        Ok(edited)
    }

    fn from_official(data: &[u8]) -> Result<Self> {
        ensure!(data.len() == 0x3400, "仅支持 F87 Pro 单配置 profile.dct");
        let mut draft = Self {
            name: "F87 Pro 官方本机配置".into(),
            ..Self::default()
        };
        for (i, key) in KEYS.iter().enumerate() {
            let start = 0x3c + 16 * i;
            ensure!(
                data[start + 12..start + 14] == [key.slot as u8; 2],
                "官方配置的键位布局不匹配"
            );
            draft.key[i] = official_record(i, false, &data[start..start + 16]);
            draft.fn1[i] = official_record(i, true, &data[start + 0x900..start + 0x910]);
        }
        draft.validate()?;
        Ok(draft)
    }
}

fn factory_value(index: usize) -> u32 {
    match KEYS[index].label {
        "LShift" => 0x10000002,
        "RShift" => 0xa1000020,
        "LCtrl" => 0x11000001,
        "RCtrl" => 0xa3000010,
        "LWin" => 0x5b000008,
        "LAlt" => 0x12000004,
        "RAlt" => 0xa5000040,
        _ => {
            u32::from_str_radix(
                ORIGINAL[index]
                    .0
                    .split(", ")
                    .nth(1)
                    .unwrap()
                    .trim_start_matches("0x"),
                16,
            )
            .unwrap()
                << 8
        }
    }
}

fn official_record(index: usize, function: bool, raw: &[u8]) -> Record {
    let word = |offset| u32::from_le_bytes(raw[offset..offset + 4].try_into().unwrap());
    let (tag, value, action, tail) = (word(0), word(4), word(8), word(12));
    let expected = if function {
        0
    } else {
        KEYS[index].slot as u32 * 257
    };
    if tail == expected {
        if (tag, value, action) == (0x080000a2, 0, 0) {
            return Record::new(index, Kind::Builtin, "Disable");
        }
        if function
            && tag == 0x09000001
            && value == 0
            && KEYS[index].factory(true) == Some(action.to_be_bytes())
        {
            return Record::original(index, true);
        }
        if tag == 0x02000000 && action == 0 {
            if !function && value == factory_value(index) {
                return Record::original(index, false);
            }
            if let Some(name) = official_keyboard(value) {
                return Record::action(index, &name);
            }
        }
        if matches!(tag >> 24, 3 | 4) && value == 0 && action == 0 {
            let media = [
                "Player",
                "PlayPause",
                "Stop",
                "Previous",
                "Next",
                "VolumeUp",
                "VolumeDown",
                "Mute",
                "BrightnessUp",
                "BrightnessDown",
                "",
                "",
                "",
                "",
                "",
                "Mail",
                "Calculator",
                "MyComputer",
                "Search",
                "BrowserHome",
                "BrowserBack",
                "BrowserForward",
                "BrowserStop",
                "BrowserRefresh",
                "Favorites",
            ];
            if let Some(name) = (tag & 0xffffff)
                .checked_sub(0x21)
                .and_then(|id| media.get(id as usize))
                .filter(|s| !s.is_empty())
            {
                return Record::new(index, Kind::Media, name);
            }
        }
    }
    Record::new(
        index,
        Kind::OfficialRaw,
        &format!("DCT:{}", hex::encode_upper(raw)),
    )
}

fn official_keyboard(value: u32) -> Option<String> {
    if let Some(i) = (0..KEYS.len()).find(|&i| factory_value(i) == value) {
        let [_, mask, _, code] = KEYS[i].factory(false)?;
        if mask != 0 {
            return Some(KEYS[i].label.into());
        }
        return keys::key_name(code).map(str::to_owned);
    }
    let [mask, a, b, extra] = value.to_le_bytes();
    if extra != 0 || value == 0 {
        return None;
    }
    let code = |vk: u8| match vk {
        0 => Some(0),
        0x60 => Some(0x62),
        0x61..=0x69 => Some(0x59 + vk - 0x61),
        _ => (0..KEYS.len())
            .find(|&i| factory_value(i) == u32::from(vk) << 8)
            .and_then(|i| KEYS[i].factory(false))
            .map(|data| data[3])
            .filter(|&id| id != 0),
    };
    keys::decode([0, mask, code(b)?, code(a)?])
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::{aula::Step, test_directory};
    use std::fs;

    #[test]
    fn assignment_layers_aliases_macros_and_protected_keys() -> Result<()> {
        let board = Board::demo();
        let mut draft = Assignments::from_board(&board);
        assert_eq!(draft, Assignments::default());
        draft.set(false, 49, "Ctrl+Shift+Alt+S")?;
        draft.set(true, 49, "Macro:Quick")?;
        for bad in ["Ctrl+LCtrl+A", "Shift+LShift", "Alt+LAlt", "A+A", "Ctrl++C"] {
            assert!(draft.set(false, 49, bad).is_err());
        }
        let path = test_directory().join("双层.pdassign");
        draft.save(&path)?;
        let copy = Assignments::load(&path)?;
        assert_eq!(copy, draft);
        assert!(copy.references("QUICK"));
        assert_eq!(
            copy.merge(&board, false, None, &[])?.assignment(false, 49),
            "LCtrl+LShift+LAlt+S"
        );
        assert!(copy.merge(&board, true, None, &[]).is_err());
        let sequence = Macro {
            name: "quick".into(),
            steps: ["+A", "-A"]
                .map(|action| Step {
                    action: action.into(),
                    delay: 50,
                })
                .to_vec(),
            ..Default::default()
        };
        let bound = copy.merge(&board, true, None, std::slice::from_ref(&sequence))?;
        assert_eq!(bound.assignment(true, 49), "宏 #1");
        assert!(copy
            .merge(&board, true, None, &[sequence.clone(), sequence])
            .is_err());
        for (index, _) in KEYS.iter().enumerate().filter(|(_, key)| !key.writable()) {
            draft.set(false, index, "B")?;
            assert!(draft.merge(&board, false, Some(index), &[]).is_err());
        }
        assert_eq!(board, Board::demo());
        Ok(())
    }

    #[test]
    fn malformed_assignment_records_and_unknown_matrix_values() -> Result<()> {
        let mut board = Board::demo();
        let offset = KEYS[49].slot * 4;
        board.data[1][offset..offset + 4].copy_from_slice(&[0xfe, 0x23, 0x45, 0xab]);
        let draft = Assignments::from_board(&board);
        let path = test_directory().join("raw.pdassign");
        draft.save(&path)?;
        let draft = Assignments::load(&path)?;
        assert_eq!(
            draft.description(false, 49).as_deref(),
            Some("Matrix:FE2345AB")
        );
        assert!(draft.merge(&Board::demo(), false, None, &[]).is_err());
        let mut invalid = draft;
        invalid.fn1[0].key = 2;
        fs::write(&path, serde_json::to_vec(&invalid)?)?;
        assert!(Assignments::load(&path).is_err());
        fs::write(&path, vec![b' '; LIMIT + 1])?;
        assert!(Assignments::load(&path).is_err());
        fs::write(&path, b"{\"format\":")?;
        assert!(Assignments::load(&path).is_err());
        Ok(())
    }

    #[test]
    fn dct_checks_layout_and_preserves_unrecognized_records() -> Result<()> {
        let path = test_directory().join("profile.dct");
        let mut data = vec![0; 0x3400];
        for (i, key) in KEYS.iter().enumerate() {
            let start = 0x3c + i * 16;
            data[start + 3] = 2;
            data[start + 4..start + 8].copy_from_slice(&factory_value(i).to_le_bytes());
            data[start + 12..start + 14].fill(key.slot as u8);
        }
        let start = 0x3c + 49 * 16;
        data[start + 4..start + 8].copy_from_slice(&[1, b'C', 0, 0]);
        data[start + 0x900..start + 0x904].copy_from_slice(&[0x22, 0, 0, 3]);
        storage::save_new(&path, &data)?;
        let mut draft = Assignments::load(&path)?;
        assert_eq!(draft.description(false, 49).as_deref(), Some("LCtrl+C"));
        assert_eq!(
            draft.description(true, 49).as_deref(),
            Some("Media:PlayPause")
        );
        assert_eq!(draft.description(false, 50).as_deref(), Some("默认"));
        assert_eq!(
            draft.description(true, 50).as_deref(),
            Some("DCT:00000000000000000000000000000000")
        );
        assert!(draft.merge(&Board::demo(), true, Some(50), &[]).is_err());
        draft.set(false, 49, "Default")?;
        assert_eq!(draft.key, Assignments::default().key);
        data[start + 13] ^= 1;
        fs::write(&path, &data)?;
        assert!(Assignments::load(&path).is_err());
        assert!(Assignments::from_official(&data[..0x3399]).is_err());
        Ok(())
    }
}
