use super::{binding, descriptor, pending, storage, Deadline, Endpoint, FINGERPRINT};
use crate::transport::Transport;
use anyhow::{bail, ensure, Context, Result};
use base64::{engine::general_purpose::STANDARD, Engine};
use serde::{Deserialize, Serialize};
use sha2::{Digest, Sha256};
use std::{fs, path::Path};
use storage::Journal;

type Frame = [u8; 20];
type Frames = [Frame; 10];
const BACKUP: &str = "PulseDrive AULA F87 Pro wireless backup v1";
const HEADER: &str = "PulseDrive F87 wireless recovery v2";
pub const WIRELESS_EFFECTS: [u8; 15] = [0, 1, 2, 3, 4, 5, 7, 8, 10, 11, 12, 13, 15, 16, 17];

pub fn is_wireless(ep: &Endpoint) -> bool {
    (ep.vid, ep.pid, ep.usage_page, ep.usage) == (0x3554, 0xfa09, 0xff02, 2)
        && ep.input_len == 20
        && ep.output_len == 20
        && ep.input_ids.contains(&0x13)
        && ep.output_ids.contains(&0x13)
        && !ep.path.is_empty()
}

fn checksum(data: &[u8]) -> u8 {
    data[..19].iter().copied().fold(0, u8::wrapping_add)
}

fn valid(data: &[u8]) -> bool {
    data.len() == 20 && data[0] == 0x13 && data[19] == checksum(data)
}

fn request(command: u8) -> Frame {
    let mut frame = [0; 20];
    frame[0] = 0x13;
    frame[1] = command;
    frame[2] = u8::from(command != 0x4a);
    if command == 0x0a {
        frame[4..6].copy_from_slice(&[4, 7]);
    }
    frame[19] = checksum(&frame);
    frame
}

pub fn battery(io: &mut dyn Transport) -> Result<(u8, bool)> {
    ensure!(is_wireless(io.endpoint()), "请连接 F87 Pro 接收器");
    let reply = io.exchange(
        &request(0x4a),
        std::time::Duration::from_secs(2),
        &mut |r| r.get(1).is_some_and(|v| v & 0x7f == 0x4a),
    )?;
    ensure!(
        valid(&reply) && reply[2] == 1 && reply[5] <= 100,
        "键盘电量无效"
    );
    Ok((reply[5], reply[6] == 0x10))
}

fn response(data: &[u8], code: u8, len: u8) -> bool {
    valid(data)
        && data[1] == code
        && data[2] & 127 == 1
        && data[3] == 0
        && (len..=14).contains(&(data[4] & 15))
}

fn connect(io: &mut dyn Transport, deadline: Deadline) -> Result<()> {
    ensure!(is_wireless(io.endpoint()), "无线键盘需要双向 Report 13");
    let mut waiting = false;
    let reply = io.exchange(&request(7), deadline.left()?, &mut |r| {
        if waiting {
            return valid(r) && r[1] == 10 && r[6] == 1;
        }
        if r.get(1).is_none_or(|c| c & 127 != 7) {
            return false;
        }
        waiting = response(r, 7, 1) && r[5] == 0;
        !waiting
    })?;
    ensure!(
        waiting || (response(&reply, 7, 1) && reply[5] != 0),
        "接收器未就绪"
    );
    deadline.wait(if waiting { 220 } else { 20 })?;
    let reply = io.exchange(&request(5), deadline.left()?, &mut |r| {
        r.get(1).is_some_and(|c| c & 127 == 5)
    })?;
    ensure!(
        response(&reply, 5, 6) && reply[5..11] == FINGERPRINT,
        "无线键盘型号不匹配"
    );
    Ok(())
}

fn snapshot(io: &mut dyn Transport, deadline: Deadline) -> Result<Frames> {
    let raw = io.exchange_many(&request(0x44), 10, deadline.left()?)?;
    ensure!(raw.len() == 10, "无线配置缺帧");
    let mut frames = [[0; 20]; 10];
    for data in raw {
        ensure!(
            valid(&data) && data[1..3] == [0x44, 10] && data[3] < 10,
            "无线配置校验失败"
        );
        let index = data[3] as usize;
        ensure!(frames[index][0] == 0, "无线配置帧重复");
        frames[index].copy_from_slice(&data);
    }
    Ok(frames)
}

fn as_write(mut frame: Frame) -> Frame {
    frame[1] = 4;
    frame[19] = checksum(&frame);
    frame
}

fn location(effect: u8) -> Option<(usize, usize)> {
    match usize::from(effect) {
        id @ 1..=6 => Some((4, 7 + 2 * (id - 1))),
        id @ 7..=13 => Some((5, 5 + 2 * (id - 7))),
        id @ 14..=18 => Some((6, 5 + 2 * (id - 14))),
        _ => None,
    }
}

fn supported_sleep(minutes: f64) -> bool {
    minutes == 1.5 || ((0.0..=60.0).contains(&minutes) && minutes.fract() == 0.0)
}

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
#[serde(deny_unknown_fields)]
pub struct Rgb {
    pub r: u8,
    pub g: u8,
    pub b: u8,
}

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
pub struct Settings {
    pub effect_id: u8,
    pub brightness: u8,
    pub speed: u8,
    pub spectrum_mode: bool,
    pub sleep_minutes: f64,
    pub debounce_milliseconds: u8,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub color: Option<Rgb>,
}

impl Default for Settings {
    fn default() -> Self {
        Self {
            effect_id: 3,
            brightness: 4,
            speed: 2,
            spectrum_mode: true,
            sleep_minutes: 5.0,
            debounce_milliseconds: 1,
            color: None,
        }
    }
}

#[derive(Serialize, Deserialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
struct Document {
    format: String,
    schema_version: u8,
    device: String,
    name: String,
    settings: Settings,
}

impl Settings {
    fn validate(&self, name: &str) -> Result<()> {
        ensure!(
            !name.is_empty()
                && name.trim() == name
                && name.encode_utf16().count() <= 64
                && !name.chars().any(char::is_control),
            "无线档案名称无效"
        );
        ensure!(
            WIRELESS_EFFECTS.contains(&self.effect_id)
                && self.brightness <= 4
                && self.speed <= 4
                && (1..=5).contains(&self.debounce_milliseconds)
                && supported_sleep(self.sleep_minutes),
            "无线档案参数超出范围"
        );
        ensure!(
            self.color.is_some() == (self.effect_id != 0 && !self.spectrum_mode),
            "无线单色档案需要明确颜色"
        );
        Ok(())
    }

    pub fn load(path: &Path) -> Result<(String, Self)> {
        let (name, settings, _) = Self::load_with_source(path)?;
        Ok((name, settings))
    }

    pub fn load_with_source(path: &Path) -> Result<(String, Self, Vec<u8>)> {
        let data = storage::read_file(path, 16384)?;
        let doc: Document =
            serde_json::from_slice(data.strip_prefix(b"\xef\xbb\xbf").unwrap_or(&data))?;
        ensure!(
            doc.format == "pulsedrive-f87pro-profile"
                && doc.device == "aula-f87pro-24g"
                && doc.schema_version == 1,
            "无线档案格式不兼容"
        );
        doc.settings.validate(&doc.name)?;
        Ok((doc.name, doc.settings, data))
    }

    pub fn save(&self, path: &Path, name: &str) -> Result<()> {
        self.validate(name)?;
        let doc = Document {
            format: "pulsedrive-f87pro-profile".into(),
            schema_version: 1,
            device: "aula-f87pro-24g".into(),
            name: name.into(),
            settings: self.clone(),
        };
        // The original reader requires integer JSON syntax except for 1.5.
        let mut value = serde_json::to_value(doc)?;
        if self.sleep_minutes != 1.5 {
            value["settings"]["sleepMinutes"] = (self.sleep_minutes as u8).into();
        }
        storage::save_draft(path, &serde_json::to_vec(&value)?)
    }
}

#[derive(Clone, Debug)]
pub struct Wireless {
    binding: [u8; 32],
    frames: Frames,
}

impl Wireless {
    fn known_slot(&self, effect: u8) -> bool {
        if effect == 0 {
            return true;
        }
        location(effect).is_some_and(|(frame, pos)| {
            let data = &self.frames[frame];
            data[pos] <= 4 && data[pos + 1] >> 4 <= 4 && matches!(data[pos + 1] & 15, 0 | 7)
        })
    }

    pub fn known_lighting(&self) -> bool {
        let effect = self.frames[0][15];
        self.frames[0][14] == 0 && WIRELESS_EFFECTS.contains(&effect) && self.known_slot(effect)
    }

    pub fn known_sleep(&self) -> bool {
        supported_sleep(f64::from(self.frames[1][15]) / 2.)
    }

    pub fn known_debounce(&self) -> bool {
        self.frames[0][8] <= 4
    }

    pub fn settings(&self) -> Settings {
        let mut s = Settings {
            effect_id: self.frames[0][15],
            debounce_milliseconds: self.frames[0][8].saturating_add(1),
            sleep_minutes: f64::from(self.frames[1][15]) / 2.0,
            ..Settings::default()
        };
        if let Some((i, pos)) = location(s.effect_id) {
            s.brightness = self.frames[i][pos];
            s.speed = self.frames[i][pos + 1] >> 4;
            s.spectrum_mode = self.frames[i][pos + 1] & 15 == 7;
        }
        s
    }

    fn target(&self, edits: &Settings) -> Result<Frames> {
        let old = self.settings();
        let mut frames = self.frames;
        if edits.debounce_milliseconds != old.debounce_milliseconds {
            ensure!(
                self.known_debounce() && (1..=5).contains(&edits.debounce_milliseconds),
                "无线防抖原值或目标值超出已确认范围"
            );
            frames[0][8] = edits.debounce_milliseconds - 1;
        }
        if edits.sleep_minutes != old.sleep_minutes {
            let minutes = edits.sleep_minutes;
            ensure!(
                self.known_sleep() && supported_sleep(minutes),
                "无线休眠原值或目标值超出已确认范围"
            );
            frames[1][15] = (minutes * 2.0) as u8;
        }
        if (
            edits.effect_id,
            edits.brightness,
            edits.speed,
            edits.spectrum_mode,
        ) != (old.effect_id, old.brightness, old.speed, old.spectrum_mode)
        {
            ensure!(
                self.known_lighting()
                    && WIRELESS_EFFECTS.contains(&edits.effect_id)
                    && self.known_slot(edits.effect_id),
                "无线灯效或参数含未知值，请保留原始设置"
            );
            frames[0][14] = 0;
            frames[0][15] = edits.effect_id;
            if let Some((i, pos)) = location(edits.effect_id) {
                ensure!(edits.brightness <= 4 && edits.speed <= 4, "亮度或速度无效");
                frames[0][17] = if edits.spectrum_mode { 1 } else { 3 };
                frames[i][pos] = edits.brightness;
                frames[i][pos + 1] = edits.speed << 4 | if edits.spectrum_mode { 7 } else { 0 };
            }
        }
        ensure!(
            edits.color.is_none(),
            "无线颜色无法回读，单色档案仅支持本地保存"
        );
        Ok(frames.map(as_write))
    }

    pub fn has_changes(&self, edits: &Settings) -> Result<bool> {
        Ok(self.target(edits)? != self.frames.map(as_write))
    }
}

pub fn read_wireless(io: &mut dyn Transport) -> Result<Wireless> {
    let deadline = Deadline::seconds(12);
    connect(io, deadline)?;
    Ok(Wireless {
        binding: binding(io.endpoint()),
        frames: snapshot(io, deadline)?,
    })
}

fn begin(ep: &Endpoint, directory: &Path, base: &Frames, target: &Frames) -> Result<Journal> {
    let path = storage::backup_path(directory, "aula-f87pro-24g", "pdbak")?;
    let id = descriptor(ep);
    let mut backup = format!("{BACKUP}\r\ndevice={id}\r\n");
    for (i, frame) in base.iter().enumerate() {
        backup.push_str(&format!("{i}:{}\r\n", hex::encode_upper(frame)));
    }
    storage::save_new(&path, backup.as_bytes())?;
    let digest = STANDARD.encode(Sha256::digest(backup.as_bytes()));
    let mut text = format!("{HEADER}\r\n{id}\r\n{}\r\n{digest}", path.display());
    for frame in target {
        text.push_str(&format!("\r\n{}", STANDARD.encode(frame)));
    }
    Journal::begin(ep, storage::suffix(&path, ".recovery"), text)
}

fn write(
    io: &mut dyn Transport,
    frames: &Frames,
    journal: &Journal,
    forward: bool,
    deadline: Deadline,
) -> Result<Frames> {
    journal.verify()?;
    for (index, frame) in frames.iter().enumerate() {
        if forward {
            journal.mark(&format!(".sent-{index}"), frame)?;
        }
        let reply = io.exchange(frame, deadline.left()?, &mut |_| true)?;
        ensure!(reply == *frame, "无线键盘第 {} 帧未确认", index + 1);
    }
    io.send(&request(10), deadline.left()?)?;
    deadline.wait(300)?;
    let result = snapshot(io, deadline)?;
    // Frame 9 contains a firmware-generated trailer.
    ensure!(
        result.map(as_write)[..9] == frames[..9],
        "无线配置回读不一致"
    );
    Ok(result)
}

fn finish(journal: &Journal) -> Result<()> {
    journal.finish()?;
    for i in 0..10 {
        let _ = fs::remove_file(storage::suffix(&journal.path, &format!(".sent-{i}")));
    }
    Ok(())
}

pub fn apply_wireless(
    io: &mut dyn Transport,
    directory: &Path,
    base: &Wireless,
    edits: &Settings,
) -> Result<Wireless> {
    ensure!(base.binding == binding(io.endpoint()), "接收器已变化");
    ensure!(!pending(io.endpoint(), directory), "无线键盘有待恢复事务");
    let target = base.target(edits)?;
    let live = read_wireless(io)?;
    ensure!(live.frames == base.frames, "无线设置已有变化，请重新读取");
    if target == live.frames.map(as_write) {
        return Ok(live);
    }
    let journal = begin(io.endpoint(), directory, &base.frames, &target)?;
    match write(io, &target, &journal, true, Deadline::seconds(15)) {
        Ok(frames) => {
            finish(&journal)?;
            Ok(Wireless {
                binding: base.binding,
                frames,
            })
        }
        Err(error) => {
            recover_wireless(io, directory)
                .with_context(|| format!("无线写入失败，请恢复中断事务。{error:#}"))?;
            bail!("无线写入失败，已恢复并核对原配置。{error:#}")
        }
    }
}

pub fn recover_wireless(io: &mut dyn Transport, directory: &Path) -> Result<Wireless> {
    let journal = Journal::open(io.endpoint(), directory)?;
    let fields = journal.fields();
    let id = descriptor(io.endpoint());
    ensure!(
        fields.len() == 14
            && matches!(fields[0], HEADER | "PulseDrive F87 wireless recovery")
            && fields[1] == id
            && journal.path.to_string_lossy().ends_with(".pdbak.recovery")
            && storage::suffix(Path::new(fields[2]), ".recovery") == journal.path,
        "无线恢复记录不匹配"
    );
    let bytes = storage::read_file(Path::new(fields[2]), 4096)?;
    ensure!(
        STANDARD.encode(Sha256::digest(&bytes)) == fields[3],
        "无线备份校验失败"
    );
    let lines: Vec<_> = std::str::from_utf8(&bytes)?.lines().collect();
    ensure!(
        lines.len() == 12 && lines[0] == BACKUP && lines[1] == format!("device={id}"),
        "无线备份头错误"
    );
    let mut original = [[0; 20]; 10];
    let mut target = [[0; 20]; 10];
    for i in 0..10 {
        let hex = lines[i + 2]
            .strip_prefix(&format!("{i}:"))
            .context("无线备份序号错误")?;
        hex::decode_to_slice(hex, &mut original[i])?;
        target[i] = STANDARD
            .decode(fields[i + 4])?
            .try_into()
            .map_err(|_| anyhow::anyhow!("无线恢复帧长度错误"))?;
        ensure!(
            valid(&original[i])
                && original[i][1..4] == [0x44, 10, i as u8]
                && valid(&target[i])
                && target[i][1..4] == [4, 10, i as u8],
            "无线恢复帧无效"
        );
    }
    let live = read_wireless(io)?;
    for (i, frame) in live.frames.map(as_write)[..9].iter().enumerate() {
        if *frame == as_write(original[i]) {
            continue;
        }
        ensure!(*frame == target[i], "无线配置存在事务以外的更改");
        if fields[0] == HEADER {
            journal.check_mark(&format!(".sent-{i}"), frame)?;
        }
    }
    let restored = write(
        io,
        &original.map(as_write),
        &journal,
        false,
        Deadline::seconds(10),
    )?;
    finish(&journal)?;
    Ok(Wireless {
        binding: live.binding,
        frames: restored,
    })
}
