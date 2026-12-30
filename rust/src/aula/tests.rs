use super::*;
use crate::{test_directory, transport::Transport};
use anyhow::bail;

struct Keyboard {
    ep: Endpoint,
    board: Board,
    last: Vec<u8>,
    writes: Vec<u8>,
    disconnect: bool,
    offline: bool,
    wrong_id: bool,
}

impl Keyboard {
    fn new() -> Self {
        let ep = Endpoint {
            path: "keyboard test".into(),
            vid: 0x258a,
            pid: 0x010c,
            usage_page: 0xff00,
            usage: 1,
            feature_len: 520,
            feature_ids: vec![6],
            ..Default::default()
        };
        let mut board = Board::demo();
        board.binding = binding(&ep);
        Self {
            ep,
            board,
            last: vec![],
            writes: vec![],
            disconnect: false,
            offline: false,
            wrong_id: false,
        }
    }
}

impl Transport for Keyboard {
    fn endpoint(&self) -> &Endpoint {
        &self.ep
    }

    fn set_feature(&mut self, frame: &[u8], _: Duration) -> Result<()> {
        ensure!(!self.offline, "设备断开");
        assert_eq!(frame.len(), 520);
        assert_eq!(frame[0], 6);
        let start = usize::from(frame[5]) * 512;
        let len = u16::from_le_bytes([frame[6], frame[7]]) as usize;
        let code = frame[1] & 127;
        if frame[1] & 128 == 0 {
            self.writes.push(code);
        }
        match code {
            2 => {
                assert_eq!(&frame[..8], &[6, 0x82, 1, 0, 1, 0, 6, 0]);
                self.last = frame.to_vec();
                self.last[8..14].copy_from_slice(&FINGERPRINT);
                if self.wrong_id {
                    self.last[8] = 0;
                }
            }
            8 => assert!(len <= 200),
            _ => {
                let index = match code {
                    5 => 0,
                    3 => 1 + frame[2] as usize,
                    6 => 3,
                    10 => 4,
                    4 => 5,
                    _ => panic!("未知键盘命令"),
                };
                let block = &mut self.board.data[index][start..start + len];
                if frame[1] & 128 != 0 {
                    self.last = frame.to_vec();
                    self.last[8..8 + len].copy_from_slice(block);
                } else {
                    block.copy_from_slice(&frame[8..8 + len]);
                    if self.disconnect {
                        self.disconnect = false;
                        self.offline = true;
                        bail!("写入后断线");
                    }
                }
            }
        }
        Ok(())
    }
    fn get_feature(&mut self, id: u8, _: Duration) -> Result<Vec<u8>> {
        assert_eq!(id, 6);
        Ok(std::mem::take(&mut self.last))
    }
}

#[test]
fn wired_edits_and_legacy_file_round_trip() -> Result<()> {
    let dir = test_directory().join("backups");
    let mut io = Keyboard::new();
    let base = read(&mut io)?;
    let mut draft = base.clone();
    draft.assign(false, 47, "LCtrl+A")?;
    assert_eq!(draft.assignment(false, 47), "LCtrl+A");
    assert!(draft.assign(false, 1, "A").is_err());
    assert!(draft.assign(false, 47, "Builtin:ResetKeyboard").is_err());
    draft.set_palette(90, [10, 30, 50])?;
    draft.set_color(23, [240, 120, 30])?;
    draft.save_colors(&dir.join("test.pdrgb"))?;
    let mut palette = base.clone();
    palette.load_colors(&dir.join("test.pdrgb"))?;
    assert_eq!(palette.color(23), [240, 120, 30]);
    let m = Macro {
        steps: vec![
            Step {
                action: "+A".into(),
                delay: 100,
            },
            Step {
                action: "-A".into(),
                delay: 20,
            },
        ],
        ..Default::default()
    };
    m.save(&dir.join("demo.pdm"))?;
    assert_eq!(m, Macro::load(&dir.join("demo.pdm"))?);
    draft.bind_macro(true, 47, &m)?;
    assert_eq!(draft.assignment(true, 47), "宏 #1");
    draft.save(&dir.join("draft.pdf87raw"))?;
    assert_eq!(Board::load(&dir.join("draft.pdf87raw"))?, draft);
    assert_eq!(apply(&mut io, &dir, &base, &draft)?, draft);
    assert_eq!(io.writes, [5, 5, 5, 5, 5, 5, 5, 5, 3, 3, 6, 10, 4]);
    assert!(!pending(&io.ep, &dir));
    assert!(apply(&mut io, &dir, &base, &draft).is_err());
    assert_eq!(apply(&mut io, &dir, &draft, &base)?, base);
    Ok(())
}

#[test]
fn interrupted_pages_cannot_overwrite_unrelated_changes() -> Result<()> {
    let dir = test_directory().join("backups");
    let mut io = Keyboard::new();
    let base = read(&mut io)?;
    let mut draft = base.clone();
    draft.set_debounce(3)?;
    io.wrong_id = true;
    assert!(apply(&mut io, &dir, &base, &draft).is_err());
    io.wrong_id = false;
    let mut unsafe_draft = draft.clone();
    unsafe_draft.data[5][0x16] = 1;
    assert!(apply(&mut io, &dir, &base, &unsafe_draft).is_err());
    assert!(io.writes.is_empty());
    io.disconnect = true;
    assert!(apply(&mut io, &dir, &base, &draft).is_err());
    assert!(pending(&io.ep, &dir));
    io.offline = false;
    io.board.data[3][0] ^= 1;
    assert!(recover(&mut io, &dir).is_err());
    assert_eq!(io.writes, [4]);
    io.board.data[3][0] ^= 1;
    assert_eq!(recover(&mut io, &dir)?, base);
    assert!(!pending(&io.ep, &dir));
    Ok(())
}

#[test]
fn music_stops_and_verifies_even_after_audio_error() -> Result<()> {
    let dir = test_directory().join("backups");
    let mut io = Keyboard::new();
    let mut frames = 0;
    let result = play_music(&mut io, &dir, || {
        frames += 1;
        ensure!(frames <= 21, "模拟音频异常");
        Ok(Some(vec![0; 10]))
    });
    assert!(result.is_err());
    assert_eq!(io.writes, vec![8; 22]);
    assert!(!pending(&io.ep, &dir));
    Ok(())
}

fn digest(data: &[u8]) -> String {
    hex::encode_upper(Sha256::digest(data))
}

fn key_journal(
    io: &Keyboard,
    dir: &Path,
    layer: usize,
    candidate: &Board,
) -> Result<storage::Journal> {
    let name = storage::endpoint_key(&io.ep);
    let record = dir.join(format!("aula-f87pro-{name}.recovery-required.txt"));
    let path = dir.join("candidate.bin");
    let original = path.with_extension("original-matrix.bin");
    let matrix = &io.board.data[layer + 1];
    storage::save_new(&original, matrix)?;
    let mut bytes = vec![];
    if layer == 0 {
        bytes.extend([6, 3, 0, 0, 1, 0, 0, 2]);
    }
    bytes.extend(&candidate.data[layer + 1]);
    storage::save_new(&path, &bytes)?;
    let mut text = format!(
        "PulseDrive F87 recovery required\r\nDescriptor={}\r\nLayer={layer}\r\nOriginalMatrix={}\r\nOriginalSha256={}\r\nCandidate={}\r\n",
        descriptor(&io.ep), original.display(), digest(matrix), path.display()
    );
    if layer == 1 {
        let preserved = path.with_extension("preserved-key.bin");
        storage::save_new(&preserved, &io.board.data[1])?;
        text.push_str(&format!(
            "PreservedMatrix={}\r\nPreservedSha256={}\r\n",
            preserved.display(),
            digest(&io.board.data[1])
        ));
    }
    storage::Journal::begin(&io.ep, record, text)
}

#[test]
fn csharp_matrix_recovery_checks_candidate_preserved_layer_and_readback() -> Result<()> {
    for layer in 0..=1 {
        let root = test_directory();
        let dir = root.join("backups");
        let mut io = Keyboard::new();
        let base = io.board.clone();
        let mut candidate = base.clone();
        candidate.assign(layer == 1, 49, "Ctrl+Z")?;
        let journal = key_journal(&io, &root.join("candidates"), layer, &candidate)?;
        io.board.assign(layer == 1, 49, "B")?;
        assert!(recover(&mut io, &dir).is_err());
        io.board = candidate.clone();
        if layer == 1 {
            io.board.assign(false, 49, "C")?;
            assert!(recover(&mut io, &dir).is_err());
            io.board = candidate.clone();
        }
        io.wrong_id = true;
        assert!(recover(&mut io, &dir).is_err());
        assert!(io.writes.is_empty());
        io.wrong_id = false;
        io.disconnect = true;
        assert!(recover(&mut io, &dir).is_err());
        assert!(pending(&io.ep, &dir));
        io.offline = false;
        assert_eq!(recover(&mut io, &dir)?, base);
        assert_eq!(io.writes, [3]);
        assert!(!journal.path.exists() && !pending(&io.ep, &dir));
    }
    Ok(())
}

#[test]
fn legacy_matrix_rejects_corrupt_files_and_protected_keys() -> Result<()> {
    let root = test_directory();
    let dir = root.join("backups");
    let keys = root.join("candidates");
    let mut io = Keyboard::new();
    let mut candidate = io.board.clone();
    candidate.data[1][KEYS[1].slot * 4 + 3] = 4;
    key_journal(&io, &keys, 0, &candidate)?;
    io.board = candidate;
    assert!(recover(&mut io, &dir).is_err());
    let path = keys.join("candidate.bin");
    let mut data = std::fs::read(&path)?;
    data[1] = 4;
    std::fs::write(&path, data)?;
    assert!(WiredRecovery::open(&io.ep, &dir).is_err());
    assert!(io.writes.is_empty() && pending(&io.ep, &dir));
    Ok(())
}

#[test]
fn csharp_lighting_requires_review_and_restores_only_the_selected_block() -> Result<()> {
    for (index, name, offset, command) in [
        (3, "colors", 9, 6),
        (4, "palette", 21, 10),
        (5, "LED", 3, 4),
    ] {
        let dir = test_directory().join("backups");
        let mut io = Keyboard::new();
        let base = io.board.clone();
        let path = dir.join("backup.bin");
        let bytes = &base.data[index];
        storage::save_new(&path, bytes)?;
        let text = format!(
            "PulseDrive F87 {name} recovery\r\n{}\r\n{}\r\n{}",
            descriptor(&io.ep),
            path.display(),
            digest(bytes)
        );
        let journal = storage::Journal::begin(&io.ep, storage::suffix(&path, ".recovery"), text)?;
        io.board.data[index][offset] ^= 1;
        let live = io.board.clone();
        assert!(recover(&mut io, &dir).is_err());
        let plan = WiredRecovery::open(&io.ep, &dir)?;
        assert!(plan.description(None).is_err());
        assert!(plan.description(Some(&live))?.contains("1 字节"));
        io.board.data[0][0] ^= 1;
        assert!(plan.run(&mut io, Some(&live)).is_err());
        io.board = live.clone();
        let plan = WiredRecovery::open(&io.ep, &dir)?;
        std::fs::write(&path, &live.data[index])?;
        assert!(plan.run(&mut io, Some(&live)).is_err());
        std::fs::write(&path, bytes)?;
        assert!(io.writes.is_empty());
        journal.verify()?;
        let plan = WiredRecovery::open(&io.ep, &dir)?;
        assert_eq!(plan.run(&mut io, Some(&live))?, base);
        assert_eq!(io.writes, [command]);
        assert!(!pending(&io.ep, &dir) && path.exists());
    }
    Ok(())
}

#[test]
fn recovery_rejects_outside_paths_changed_markers_and_reserved_offsets() -> Result<()> {
    let root = test_directory();
    let dir = root.join("backups");
    let mut io = Keyboard::new();
    let bytes = &io.board.data[5];
    let external = root.join("external.bin");
    storage::save_new(&external, bytes)?;
    let path = dir.join("backup.bin");
    storage::save_new(&path, bytes)?;
    let journal = storage::suffix(&path, ".recovery");
    let text = |file: &Path| {
        format!(
            "PulseDrive F87 LED recovery\n{}\n{}\n{}",
            descriptor(&io.ep),
            file.display(),
            digest(bytes)
        )
    };
    let record = storage::Journal::begin(&io.ep, journal.clone(), text(&external))?;
    assert!(WiredRecovery::open(&io.ep, &dir).is_err());
    record.finish()?;
    let content = text(&path);
    storage::Journal::begin(&io.ep, journal.clone(), content.clone())?;
    std::fs::write(&journal, format!("{content}\n"))?;
    assert!(WiredRecovery::open(&io.ep, &dir).is_err());
    std::fs::write(&journal, content)?;
    io.board.data[5][22] = 1;
    let live = io.board.clone();
    assert!(WiredRecovery::open(&io.ep, &dir)?
        .run(&mut io, Some(&live))
        .is_err());
    assert!(io.writes.is_empty() && pending(&io.ep, &dir));
    Ok(())
}

fn receiver_endpoint() -> Endpoint {
    Endpoint {
        path: "receiver".into(),
        vid: 0x3554,
        pid: 0xfa09,
        usage_page: 0xff02,
        usage: 2,
        input_len: 20,
        output_len: 20,
        input_ids: vec![0x13],
        output_ids: vec![0x13],
        ..Default::default()
    }
}

#[test]
fn wireless_battery_filters_notifications_and_validates_replies() {
    struct Probe {
        ep: Endpoint,
        reply: Option<[u8; 20]>,
    }

    impl Transport for Probe {
        fn endpoint(&self) -> &Endpoint {
            &self.ep
        }

        fn exchange(
            &mut self,
            request: &[u8],
            _: Duration,
            accept: &mut dyn FnMut(&[u8]) -> bool,
        ) -> Result<Vec<u8>> {
            let mut query = [0; 20];
            query[..2].copy_from_slice(&[0x13, 0x4a]);
            query[19] = 0x5d;
            assert_eq!(request, query);
            let mut notification = [0; 20];
            notification[..3].copy_from_slice(&[0x13, 0x0a, 1]);
            seal(&mut notification);
            assert!(!accept(&notification));
            let reply = self.reply.take().expect("电量请求重复发送");
            assert!(accept(&reply));
            Ok(reply.to_vec())
        }
    }

    let mut probe = Probe {
        ep: receiver_endpoint(),
        reply: None,
    };
    // Fixed checksums keep the reference frames independent of the Rust codec.
    for (command, percent, status, checksum, expected) in [
        (0x4a, 100, 0x11, 0xd3, Some((100, false))),
        (0xca, 50, 0x10, 0x20, Some((50, true))),
        (0x4a, 101, 0x11, 0xd4, None),
        (0xca, 50, 0x10, 0x21, None),
    ] {
        let mut reply = [0; 20];
        reply[..7].copy_from_slice(&[0x13, command, 1, 0, 0, percent, status]);
        reply[19] = checksum;
        probe.reply = Some(reply);
        assert_eq!(battery(&mut probe).ok(), expected);
        assert!(probe.reply.is_none());
    }
    probe.ep.input_ids.clear();
    assert!(battery(&mut probe).is_err());
}

struct Receiver {
    ep: Endpoint,
    frames: Vec<Vec<u8>>,
    fail_echo: bool,
}

fn seal(data: &mut [u8]) {
    data[19] = data[..19].iter().copied().fold(0, u8::wrapping_add);
}

impl Transport for Receiver {
    fn endpoint(&self) -> &Endpoint {
        &self.ep
    }

    fn exchange(
        &mut self,
        request: &[u8],
        _: Duration,
        accept: &mut dyn FnMut(&[u8]) -> bool,
    ) -> Result<Vec<u8>> {
        let mut data = request.to_vec();
        match request[1] {
            7 => {
                data[4] = 1;
                data[5] = 1;
            }
            5 => {
                data[4] = 6;
                data[5..11].copy_from_slice(&FINGERPRINT);
            }
            4 => {
                let frame = &mut self.frames[data[3] as usize];
                frame.copy_from_slice(request);
                frame[1] = 0x44;
                seal(frame);
                if self.fail_echo {
                    self.fail_echo = false;
                    data[6] ^= 1;
                }
            }
            _ => panic!("无线命令错误"),
        }
        seal(&mut data);
        assert!(accept(&data));
        Ok(data)
    }
    fn exchange_many(&mut self, request: &[u8], count: usize, _: Duration) -> Result<Vec<Vec<u8>>> {
        assert_eq!(&request[..3], &[0x13, 0x44, 1]);
        assert_eq!(count, 10);
        Ok(self.frames.iter().rev().cloned().collect())
    }
    fn send(&mut self, frame: &[u8], _: Duration) -> Result<()> {
        assert_eq!(&frame[..6], &[0x13, 10, 1, 0, 4, 7]);
        Ok(())
    }
}

#[test]
fn wireless_echo_failure_restores_and_color_stays_local() -> Result<()> {
    let dir = test_directory().join("backups");
    let mut io = Receiver {
        ep: receiver_endpoint(),
        frames: (0..10)
            .map(|i| {
                let mut frame = vec![0; 20];
                frame[..4].copy_from_slice(&[19, 0x44, 10, i]);
                seal(&mut frame);
                frame
            })
            .collect(),
        fail_echo: true,
    };
    let original = io.frames.clone();
    let base = read_wireless(&mut io)?;
    let mut edits = WirelessSettings::default();
    edits.save(&dir.join("test.pdprofile"), "预设")?;
    assert_eq!(
        WirelessSettings::load(&dir.join("test.pdprofile"))?.1,
        edits
    );
    assert!(apply_wireless(&mut io, &dir, &base, &edits).is_err());
    assert_eq!(io.frames, original);
    assert!(!pending(&io.ep, &dir));
    let result = apply_wireless(&mut io, &dir, &base, &edits)?;
    assert_eq!(result.settings(), edits);
    edits.color = Some(Rgb { r: 1, g: 2, b: 3 });
    edits.spectrum_mode = false;
    assert!(apply_wireless(&mut io, &dir, &result, &edits).is_err());
    io.frames[0][8] = 250;
    io.frames[1][15] = 5;
    io.frames[4][12] = 0x28;
    for frame in &mut io.frames {
        seal(frame);
    }
    let unknown = read_wireless(&mut io)?;
    assert!(!unknown.known_lighting() && !unknown.known_sleep() && !unknown.known_debounce());
    for field in 0..3 {
        let mut draft = unknown.settings();
        match field {
            0 => draft.brightness = 1,
            1 => draft.sleep_minutes = 1.5,
            _ => draft.debounce_milliseconds = 2,
        }
        assert!(unknown.has_changes(&draft).is_err());
    }
    io.frames[0][8] = 2;
    seal(&mut io.frames[0]);
    let base = read_wireless(&mut io)?;
    let mut draft = base.settings();
    draft.debounce_milliseconds = 1;
    let before = io.frames.clone();
    apply_wireless(&mut io, &dir, &base, &draft)?;
    assert_eq!(io.frames[1..], before[1..]);
    Ok(())
}
