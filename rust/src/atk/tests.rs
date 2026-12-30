use super::*;
use crate::test_directory;
use anyhow::bail;
use std::fs;

struct Mouse {
    ep: Endpoint,
    mem: Vec<u8>,
    profile: u8,
    far: u8,
    writes: usize,
    fail: bool,
    offline: bool,
    corrupt: Option<usize>,
    reads: Vec<usize>,
}

pub(super) fn sample_backup(legacy: bool) -> Result<Backup> {
    let mut mouse = Mouse::new();
    let mut session = Session::new(&mut mouse, TIMEOUT)?;
    let meta = session.metadata::<5>()?;
    let frames = backup::chunks(legacy)
        .iter()
        .map(|&(at, len)| session.read_frame(at, len))
        .collect::<Result<Vec<_>>>()?;
    Backup::new(legacy, 0, [0; 32], meta, frames)
}

impl Mouse {
    fn new() -> Self {
        let mut mem = vec![0; backup::IMAGE_SIZE];
        for (at, value) in [(0, 1), (2, 1), (4, 0), (10, 1), (0xa9, 4)] {
            mem[at] = value;
            seal(&mut mem[at..at + 2]);
        }
        for i in 0..8 {
            let at = 12 + i * 4;
            mem[at..at + 2].copy_from_slice(&[4, 4]);
            seal(&mut mem[at..at + 4]);
            seal(&mut mem[at + 32..at + 36]);
        }
        for i in 0..6 {
            let at = 0x60 + i * 4;
            mem[at..at + 2].copy_from_slice(&[1, 1]);
            seal(&mut mem[at..at + 4]);
            mem[backup::shortcut_address(i) + 1] = 0x55;
        }
        for i in 0..7 {
            mem[backup::macro_address(i) + backup::ACTIONS] = 0x55;
        }
        Self {
            ep: Endpoint {
                path: "ATK test".into(),
                vid: 0x3554,
                pid: 0xf58f,
                usage_page: 0xff02,
                usage: 2,
                input_len: 17,
                output_len: 17,
                input_ids: vec![8],
                output_ids: vec![8],
                ..Default::default()
            },
            mem,
            profile: 0,
            far: 0,
            writes: 0,
            fail: false,
            offline: false,
            corrupt: None,
            reads: Vec::new(),
        }
    }
}

impl Transport for Mouse {
    fn endpoint(&self) -> &Endpoint {
        &self.ep
    }

    fn exchange(
        &mut self,
        request: &[u8],
        _: Duration,
        accept: &mut dyn FnMut(&[u8]) -> bool,
    ) -> Result<Vec<u8>> {
        ensure!(!self.offline, "设备离线");
        assert_eq!(checksum(request), 0);
        let mut reply = request.to_vec();
        let at = u16::from_be_bytes([reply[3], reply[4]]) as usize;
        let end = at + reply[5] as usize;
        match reply[1] {
            0x10 => reply[6..8].copy_from_slice(&[2, 0x1f]),
            0x12 => reply[6..8].copy_from_slice(&[2, 0x11]),
            0x0e => reply[6] = self.profile,
            0x17 => reply[6] = self.far,
            0x19 => reply[2] = 1,
            0x04 => {
                let mut query = [0; 17];
                query[..2].copy_from_slice(&[8, 4]);
                query[16] = 0x49;
                assert_eq!(request, query);
                reply[6..8].copy_from_slice(&[77, 1]);
            }
            0x08 => {
                self.reads.push(at);
                reply[6..6 + end - at].copy_from_slice(&self.mem[at..end]);
            }
            0x07 | 0x0f | 0x16 => {
                self.writes += 1;
                match reply[1] {
                    0x07 => self.mem[at..end].copy_from_slice(&request[6..6 + end - at]),
                    0x0f => self.profile = request[6],
                    _ => self.far = request[6],
                }
                if self.fail {
                    self.fail = false;
                    self.offline = true;
                    bail!("写入后断线");
                }
            }
            _ => panic!("未知鼠标指令"),
        }
        seal(&mut reply);
        if reply[1] == 8 && self.corrupt == Some(at) {
            self.corrupt = None;
            reply[16] ^= 1;
        }
        assert!(accept(&reply));
        Ok(reply)
    }
}

#[test]
fn aligned_backup_and_limited_read_retry() -> Result<()> {
    let root = test_directory();
    let mut mouse = Mouse::new();
    mouse.corrupt = Some(0x474);
    assert_eq!(battery(&mut mouse)?, (77, true));
    let base = read(&mut mouse, &root)?;
    assert_eq!(base.frame_count(), 318);
    assert_eq!(mouse.reads.len(), 638);
    assert!(!mouse.reads.contains(&0x472));
    assert_eq!(mouse.reads.iter().filter(|&&v| v == 0x474).count(), 4);
    let mut bytes = base.encode();
    assert!(base.same_state(&Backup::decode(&bytes)?));
    bytes[60] ^= 1;
    assert!(Backup::decode(&bytes).is_err());
    assert_eq!(mouse.writes, 0);
    Ok(())
}

#[test]
fn all_axes_round_trip_and_bindings_preserve_unknowns() -> Result<()> {
    let mut mouse = Mouse::new();
    let root = test_directory();
    let base = read(&mut mouse, &root)?;
    let mut draft = base.profile()?;
    assert_eq!(dpi_values().len(), 277);
    for x in dpi_values() {
        draft.x[0] = Some(x);
        draft.y[0] = Some(12000);
        let (mem, _) = base.edit(&draft)?;
        mouse.mem = mem;
        let state = Session::new(&mut mouse, TIMEOUT)?.snapshot()?;
        assert_eq!(state.profile()?, draft);
    }
    mouse.mem = base.memory.clone();
    draft.macros[6] = Some(vec![
        Step {
            key: 4,
            down: true,
            delay: 10,
        },
        Step {
            key: 4,
            down: false,
            delay: 20,
        },
    ]);
    draft.buttons[2] = 20;
    draft.repeats[2] = 1;
    draft.buttons[3] = 13;
    draft.shortcuts[3] = Some(vec![0xe0, 6]);
    draft.save(&root.join("draft.pdatk"))?;
    assert_eq!(Profile::load(&root.join("draft.pdatk"))?, draft);
    let written = apply(&mut mouse, &root, &base, &draft)?;
    assert_eq!(written.profile()?, draft);
    assert!(!pending(&root));
    let backup = fs::read_dir(root.join("backups"))?.next().unwrap()?.path();
    assert!(Backup::load(&backup)?.same_state(&base));
    let before = mouse.writes;
    assert!(apply(&mut mouse, &root, &base, &draft).is_err());
    assert_eq!(mouse.writes, before);
    assert!(restore(&mut mouse, &root, &written, &base)?.same_state(&base));
    assert_eq!(
        switch_profile(&mut mouse, &root, &base, 3)?.info().profile,
        3
    );
    Ok(())
}

#[test]
fn competing_raw_backups_publish_one_complete_file() -> Result<()> {
    let dir = test_directory().join("鼠标备份");
    let path = dir.join("配置.pdr1raw");
    let legacy = sample_backup(true)?;
    let current = sample_backup(false)?;
    let start = std::sync::Barrier::new(2);
    let (first, second) = std::thread::scope(|scope| {
        let writer = scope.spawn(|| {
            start.wait();
            legacy.save(&path)
        });
        start.wait();
        let second = current.save(&path);
        (writer.join().unwrap(), second)
    });
    assert_ne!(first.is_ok(), second.is_ok());
    let winner = if first.is_ok() { legacy } else { current };
    assert!(winner.save(&path).is_err());
    assert_eq!(Backup::load(&path)?.encode(), winner.encode());
    assert_eq!(fs::read_dir(dir)?.count(), 1);
    Ok(())
}

#[test]
fn interrupted_mouse_write_is_locked_until_verified_recovery() -> Result<()> {
    let root = test_directory();
    let mut mouse = Mouse::new();
    let base = read(&mut mouse, &root)?;
    let mut draft = base.profile()?;
    draft.rate = Some(500);
    mouse.fail = true;
    assert!(apply(&mut mouse, &root, &base, &draft).is_err());
    assert!(pending(&root));
    mouse.offline = false;
    assert!(apply(&mut mouse, &root, &base, &draft).is_err());
    mouse.mem[0x54] ^= 1;
    assert!(recover(&mut mouse, &root).is_err());
    assert_eq!(mouse.writes, 1);
    mouse.mem[0x54] ^= 1;
    assert!(recover(&mut mouse, &root)?.same_state(&base));
    assert!(!pending(&root));
    mouse.ep.output_ids.clear();
    assert!(apply(&mut mouse, &root, &base, &draft).is_err());
    mouse.ep.output_ids.push(8);
    mouse.ep.pid = 0xf58e;
    assert!(apply(&mut mouse, &root, &base, &draft).is_err());
    assert_eq!(mouse.writes, 2);
    Ok(())
}
