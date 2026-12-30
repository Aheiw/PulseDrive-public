use super::{keys, storage, Board, SIZES};
use anyhow::{bail, ensure, Context, Result};
use base64::{engine::general_purpose::STANDARD, Engine};
use std::collections::HashSet;
use std::path::Path;

const MOUSE: [(&str, &str); 5] = [
    ("MouseLeft", "鼠标左键"),
    ("MouseRight", "鼠标右键"),
    ("MouseMiddle", "鼠标中键"),
    ("MouseBack", "鼠标侧键 1"),
    ("MouseForward", "鼠标侧键 2"),
];

#[derive(Clone, Debug, Default, PartialEq, Eq)]
pub struct Step {
    pub action: String,
    pub delay: u32,
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Macro {
    pub name: String,
    pub mode: u8,
    pub repeat: u16,
    pub trigger: String,
    pub start: u32,
    pub steps: Vec<Step>,
}

impl Default for Macro {
    fn default() -> Self {
        Self {
            name: "新宏".into(),
            mode: 1,
            repeat: 1,
            trigger: "A".into(),
            start: 0,
            steps: Vec::new(),
        }
    }
}

fn decode_text(field: &str) -> Result<String> {
    Ok(String::from_utf8(STANDARD.decode(field)?)?)
}

fn mouse_index(name: &str) -> Option<usize> {
    MOUSE
        .iter()
        .position(|&(alias, full)| name == alias || name == full)
}

// Local drafts may contain keys absent from the device conversion table.
pub(super) fn host_name(name: &str) -> Result<&str> {
    if let Some(index) = mouse_index(name) {
        return Ok(MOUSE[index].1);
    }
    if matches!(
        name,
        "Ctrl"
            | "Shift"
            | "Alt"
            | "NumEqual"
            | "Execute"
            | "Help"
            | "Menu"
            | "Select"
            | "Stop"
            | "Again"
            | "Undo"
            | "Cut"
            | "Copy"
            | "Paste"
            | "Find"
    ) || matches!(
        name.strip_prefix('F')
            .filter(|n| n.len() == 2)
            .and_then(|n| n.parse::<u8>().ok()),
        Some(14..=24)
    ) {
        return Ok(name);
    }
    keys::key_name(keys::usage(name)?).context("不支持该宏按键")
}

fn parse_step(text: &str) -> Result<(&str, String)> {
    if let Some(key) = text.strip_prefix('+') {
        return Ok(("D", STANDARD.encode(host_name(key)?)));
    }
    if let Some(key) = text.strip_prefix('-') {
        return Ok(("U", STANDARD.encode(host_name(key)?)));
    }
    let (name, number) = text
        .split_once(':')
        .context("示例动作 +A、-A、X:5、Y:-1、Wheel:1")?;
    let value: i32 = number.parse().context("宏动作数值无效")?;
    let action = match name {
        "X" | "Y" => name,
        "Wheel" if value != 0 && (-127..=127).contains(&value) => "R",
        "Wait" if (1..=600000).contains(&value) => "W",
        _ => bail!("无效的宏动作：{text}"),
    };
    Ok((action, value.to_string()))
}

impl Macro {
    pub fn load(path: &Path) -> Result<Self> {
        Ok(Self::load_with_source(path)?.0)
    }

    pub fn load_with_source(path: &Path) -> Result<(Self, Vec<u8>)> {
        let bytes = storage::read_file(path, 65536)?;
        let text = std::str::from_utf8(&bytes)?;
        let mut lines = text.lines().peekable();
        let v1 = match lines.next() {
            Some("PULSEDRIVE-F87-MACRO/1") => true,
            Some("PULSEDRIVE-F87-MACRO/2") => false,
            _ => bail!("宏文件版本无效"),
        };
        let field = |line: Option<&str>, prefix: &str| -> Result<String> {
            Ok(line
                .and_then(|l| l.strip_prefix(prefix))
                .context("宏字段缺失或顺序有误")?
                .into())
        };
        let name = decode_text(&field(lines.next(), "name=")?)?;
        let duration: u32 = field(lines.next(), "duration=")?.parse()?;
        let mode = field(lines.next(), "loop=")?;
        let trigger = if lines
            .peek()
            .is_some_and(|line| line.starts_with("trigger="))
        {
            field(lines.next(), "trigger=")?
        } else {
            "none".into()
        };
        let count: u16 = field(lines.next(), "count=")?.parse()?;
        let events: usize = field(lines.next(), "events=")?.parse()?;
        ensure!(
            (1..=600000).contains(&duration) && events <= 1024,
            "宏时长或事件数超限"
        );
        let mode = match (mode.as_str(), count, trigger.as_str() == "none") {
            ("once", 1, true) | ("count", 1..=999, true) => 1,
            ("release", 0, false) => 2,
            ("any", 0, true) => 4,
            _ => bail!("宏循环参数无效"),
        };
        let trigger = if mode == 2 {
            decode_text(&trigger)?
        } else {
            "A".into()
        };
        let mut steps = Vec::<Step>::new();
        let mut start = duration;
        let mut last = 0;
        for line in lines {
            let mut fields = line.split('|');
            let time: u32 = fields.next().context("缺少事件时间")?.parse()?;
            let kind = fields.next().context("缺少事件类型")?;
            let data = fields.next().context("缺少事件值")?;
            ensure!(
                fields.next().is_none() && time >= last && time <= duration,
                "宏事件时间或格式有误"
            );
            let action = match kind {
                "D" | "U" => {
                    let key = decode_text(data)?;
                    let name = mouse_index(&key).map(|i| MOUSE[i].0).unwrap_or(&key);
                    format!("{}{name}", if kind == "D" { '+' } else { '-' })
                }
                "X" | "Y" if !v1 => format!("{kind}:{data}"),
                "W" if !v1 => format!("Wait:{data}"),
                "R" if !v1 => format!("Wheel:{data}"),
                _ => bail!("宏事件格式错误"),
            };
            if let Some(previous) = steps.last_mut() {
                previous.delay = time - last;
            } else {
                start = time;
            }
            steps.push(Step {
                action,
                delay: duration - time,
            });
            last = time;
        }
        ensure!(events == steps.len(), "宏事件数不匹配");
        let result = Self {
            name,
            mode,
            repeat: count.max(1),
            trigger,
            start,
            steps,
        };
        result.serialize()?;
        Ok((result, bytes))
    }

    pub fn save(&self, path: &Path) -> Result<()> {
        storage::save_draft(path, self.serialize()?.as_bytes())
    }

    fn serialize(&self) -> Result<String> {
        ensure!(
            !self.name.is_empty()
                && self.name.trim() == self.name
                && self.name.encode_utf16().count() <= 64
                && !self.name.chars().any(char::is_control),
            "宏名称应为 1 至 64 个字符"
        );
        ensure!(self.steps.len() <= 1024, "宏最多支持 1024 个事件");
        let (mode, count) = match (self.mode, self.repeat) {
            (1, 1) => ("once", 1),
            (1, 2..=999) => ("count", self.repeat),
            (2, _) => ("release", 0),
            (4, _) => ("any", 0),
            _ => bail!("宏的循环模式或次数无效"),
        };
        let trigger = if self.mode == 2 {
            ensure!(
                mouse_index(&self.trigger).is_none(),
                "释放停止需要键盘触发键"
            );
            STANDARD.encode(host_name(&self.trigger)?)
        } else {
            "none".into()
        };
        let mut duration = self.start;
        let mut events = String::new();
        let mut last_down = None;
        let mut wait_end = 0;
        for step in &self.steps {
            let (kind, data) = parse_step(&step.action)?;
            if kind == "D" {
                ensure!(
                    last_down != Some(duration),
                    "请给按下动作设置不同的开始时间"
                );
                last_down = Some(duration);
            }
            if kind == "W" {
                wait_end = wait_end.max(duration.saturating_add(data.parse()?));
            }
            events.push_str(&format!("{duration}|{kind}|{data}\n"));
            duration = duration.saturating_add(step.delay);
        }
        ensure!(
            (1..=600000).contains(&duration) && wait_end <= duration,
            "宏时长应为 1 至 600000 毫秒且涵盖等待"
        );
        let name = STANDARD.encode(&self.name);
        let len = self.steps.len();
        let text = format!("PULSEDRIVE-F87-MACRO/2\nname={name}\nduration={duration}\nloop={mode}\ntrigger={trigger}\ncount={count}\nevents={len}\n{events}");
        ensure!(text.len() <= 65536, "宏文件超过 64 KiB");
        Ok(text)
    }

    fn device_record(&self) -> Result<Vec<u8>> {
        self.serialize()?;
        ensure!(
            self.name.encode_utf16().count() <= 30 && self.repeat <= 255,
            "板载宏名最长 30 字符，最多循环 255 次"
        );
        let mut record = vec![0];
        for unit in self.name.encode_utf16() {
            record.extend_from_slice(&unit.to_le_bytes());
        }
        record[0] = (record.len() - 1) as u8;
        let mut held = HashSet::new();
        let mut events = Vec::<[u8; 4]>::new();
        for step in &self.steps {
            let action = step.action.as_str();
            if let Some(wait) = action.strip_prefix("Wait:") {
                ensure!(
                    step.delay >= wait.parse::<u32>()?,
                    "宏的等待时间与下一事件冲突"
                );
                let prior = events.last_mut().context("板载等待必须在动作之后")?;
                let delay = u32::from_be_bytes([0, prior[0] & 15, prior[1], prior[2]]) + step.delay;
                *prior = event(prior[0] & 0xf0, prior[3], delay)?;
                continue;
            }
            let (kind, code) = if let Some(key) = action.strip_prefix(['+', '-']) {
                let pressed = action.starts_with('+');
                let (kind, code) = if let Some(button) = mouse_index(key) {
                    (0x20, 1 << button)
                } else {
                    let code = keys::usage(key)?;
                    (if code >= 0xe0 { 0x10 } else { 0 }, code)
                };
                let valid = if pressed {
                    held.insert((kind, code))
                } else {
                    held.remove(&(kind, code))
                };
                ensure!(valid, "宏中存在重复按下或多余释放");
                (kind | if pressed { 0x80 } else { 0 }, code)
            } else {
                let (name, data) = action.split_once(':').context("无效的宏动作")?;
                let value: i8 = data.parse().context("单步位移只支持 -127 到 127")?;
                ensure!(
                    value != 0 && value != i8::MIN,
                    "单步位移应在 -127 到 127 之间且不能为零"
                );
                let kind = match name {
                    "X" => 0x30,
                    "Y" => 0x40,
                    "Wheel" => 0x50,
                    _ => bail!("未知宏动作"),
                };
                (kind, value as u8)
            };
            events.push(event(kind, code, step.delay)?);
        }
        ensure!(
            !events.is_empty() && held.is_empty(),
            "请补齐按下与释放动作"
        );
        for item in events {
            record.extend_from_slice(&item);
        }
        Ok(record)
    }
}

fn event(kind: u8, code: u8, delay: u32) -> Result<[u8; 4]> {
    ensure!(delay <= 0xfffff, "宏延时超出设备范围");
    Ok([
        kind | (delay >> 16) as u8,
        (delay >> 8) as u8,
        delay as u8,
        code,
    ])
}

fn record_name(bytes: &[u8]) -> Result<String> {
    let size = usize::from(*bytes.first().context("空宏记录")?);
    ensure!(
        size <= 60 && size % 2 == 0 && bytes.len() > size && (bytes.len() - 1 - size) % 4 == 0,
        "设备宏长度有误"
    );
    let units: Vec<_> = bytes[1..1 + size]
        .as_chunks::<2>()
        .0
        .iter()
        .map(|pair| u16::from_le_bytes([pair[0], pair[1]]))
        .collect();
    ensure!(!units.contains(&0), "设备宏名称含空字符");
    Ok(String::from_utf16(&units)?)
}

fn records(image: &[u8]) -> Result<Vec<Vec<u8>>> {
    if image.iter().all(|&byte| byte == 0) || image.iter().all(|&byte| byte == 0xff) {
        return Ok(Vec::new());
    }
    let mut end = usize::from(u16::from_le_bytes([image[0], image[1]]));
    ensure!(end != 0 && end <= 400 && end % 4 == 0, "无法识别设备宏目录");
    let mut records = Vec::new();
    for entry in image[..end].as_chunks::<4>().0 {
        let offset = usize::from(u16::from_le_bytes([entry[0], entry[1]]));
        let size = usize::from(u16::from_le_bytes([entry[2], entry[3]]));
        ensure!(
            offset == end && size > 0 && offset + size <= image.len(),
            "设备宏目录越界或顺序错误"
        );
        end += size;
        let record = &image[offset..end];
        record_name(record)?;
        records.push(record.to_vec());
    }
    Ok(records)
}

impl Board {
    pub fn macro_names(&self) -> Result<Vec<String>> {
        records(&self.data[0])?
            .iter()
            .map(|record| record_name(record))
            .collect()
    }

    pub(super) fn check_references(&self, count: usize) -> Result<()> {
        for matrix in &self.data[1..=2] {
            for slot in matrix[..508].as_chunks::<4>().0 {
                ensure!(
                    slot[0] != 3 || usize::from(slot[3]) < count,
                    "键位引用了不存在的设备宏"
                );
            }
        }
        Ok(())
    }

    pub fn bind_macro(&mut self, fn1: bool, key: usize, value: &Macro) -> Result<()> {
        let offset = keys::writable_key(key)?.slot * 4;
        let layer = 1 + usize::from(fn1);
        let mut records = records(&self.data[0])?;
        self.check_references(records.len())?;
        let record = value.device_record()?;
        let previous = &self.data[layer][offset..offset + 4];
        let index = if let Some(found) = records.iter().position(|item| *item == record) {
            found
        } else {
            // Reuse a slot only when no other KEY or FN1 entry depends on it.
            let can_replace = previous[0] == 3
                && (1..=2).all(|matrix| {
                    self.data[matrix][..508]
                        .as_chunks::<4>()
                        .0
                        .iter()
                        .enumerate()
                        .all(|(i, slot)| {
                            (matrix == layer && i * 4 == offset)
                                || slot[0] != 3
                                || slot[3] != previous[3]
                        })
                });
            let index = if can_replace {
                let index = usize::from(previous[3]);
                records[index] = record;
                index
            } else {
                ensure!(records.len() < 100, "设备宏目录已满");
                records.push(record);
                records.len() - 1
            };
            let mut start = records.len() * 4;
            ensure!(
                start + records.iter().map(Vec::len).sum::<usize>() <= SIZES[0],
                "设备宏区容量不足"
            );
            let image = &mut self.data[0];
            for (i, record) in records.iter().enumerate() {
                let header = i * 4;
                image[header..header + 2].copy_from_slice(&(start as u16).to_le_bytes());
                image[header + 2..header + 4].copy_from_slice(&(record.len() as u16).to_le_bytes());
                image[start..start + record.len()].copy_from_slice(record);
                start += record.len();
            }
            index
        };
        let count = if value.mode == 1 {
            value.repeat as u8
        } else {
            1
        };
        self.data[layer][offset..offset + 4].copy_from_slice(&[3, value.mode, count, index as u8]);
        Ok(())
    }
}
