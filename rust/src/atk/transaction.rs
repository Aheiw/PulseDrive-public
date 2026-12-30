use super::backup::{
    append_digest, atomic_write, checked_body, chunks, read_bounded, take, IMAGE_SIZE, RAW_LIMIT,
};
use super::{can_write, Backup, Info, Profile, Session, Transport, DISTANCE, PROFILE, TIMEOUT};
use anyhow::{bail, ensure, Context, Result};
use std::collections::HashSet;
use std::fs::{self, File, OpenOptions};
use std::io::Read;
use std::path::{Path, PathBuf};
use std::sync::LazyLock;
use std::time::{Duration, Instant, SystemTime, UNIX_EPOCH};

const JOURNAL_LIMIT: usize = 65_536;

fn journal_path(root: &Path) -> PathBuf {
    root.join("atk-recovery").join("r1se.pending")
}

pub fn pending(root: &Path) -> bool {
    journal_path(root).try_exists().unwrap_or(true)
}

pub(super) fn lock(root: &Path) -> Result<File> {
    let directory = root.join("atk-recovery");
    fs::create_dir_all(&directory)?;
    let mut options = OpenOptions::new();
    options.read(true).write(true).create(true).truncate(false);
    #[cfg(windows)]
    {
        use std::os::windows::fs::OpenOptionsExt;
        // Also excludes the C# recovery store, which uses FileShare.None.
        options.share_mode(0);
    }
    let lease = options
        .open(directory.join("r1se.lock"))
        .context("ATK 恢复目录正被使用")?;
    #[cfg(not(windows))]
    lease.try_lock().context("ATK 恢复目录正被使用")?;
    Ok(lease)
}

#[derive(Debug, Clone)]
struct Change {
    // Negative values encode dedicated commands, never EEPROM addresses.
    address: i32,
    before: Vec<u8>,
    after: Vec<u8>,
}

impl Change {
    fn control(address: i32, before: u8, after: u8) -> Self {
        Self {
            address,
            before: vec![before],
            after: vec![after],
        }
    }
}

// Order matters: upload the macro and shortcut data before binding buttons,
// and finish the DPI stages before selecting any newly enabled stage.
fn writable_ranges(legacy: bool) -> Vec<(usize, usize)> {
    let mut ranges = vec![(10, 2)];
    ranges.extend((12..0x4c).step_by(4).map(|a| (a, 4)));
    ranges.extend((0x4c..0x54).step_by(2).map(|a| (a, 2)));
    ranges.extend((0xa9..0xb3).step_by(2).map(|a| (a, 2)));
    ranges.extend(chunks(legacy).iter().copied().filter(|&(a, _)| a >= 0x100));
    ranges.extend([(0, 2), (2, 2), (4, 2)]);
    ranges.extend((0x60..0x78).step_by(4).map(|a| (a, 4)));
    ranges
}

// New writes follow RAW2 order. Recovery also accepts blocks from RAW1 journals.
static WRITE_PLAN: LazyLock<Vec<(usize, usize)>> = LazyLock::new(|| writable_ranges(false));
static JOURNAL_RANGES: LazyLock<HashSet<(usize, usize)>> = LazyLock::new(|| {
    WRITE_PLAN
        .iter()
        .copied()
        .chain(writable_ranges(true))
        .collect()
});

impl Backup {
    fn plan(&self, target: &[u8], far: u8) -> Result<Vec<Change>> {
        self.validate_target(target, far)?;
        let mut changes = Vec::new();
        let mut covered = self.memory.clone();
        for &(at, len) in WRITE_PLAN.iter() {
            let before = &self.memory[at..at + len];
            let after = &target[at..at + len];
            if before != after {
                changes.push(Change {
                    address: at as i32,
                    before: before.to_vec(),
                    after: after.to_vec(),
                });
                covered[at..at + len].copy_from_slice(after);
            }
        }
        ensure!(covered == target, "ATK 备份修改了只读保留区");
        if far != self.far() {
            changes.push(Change::control(DISTANCE, self.far(), far));
        }
        Ok(changes)
    }

    fn profile_plan(&self, draft: &Profile) -> Result<Vec<Change>> {
        let (memory, far) = self.edit(draft)?;
        self.plan(&memory, far)
    }

    pub fn changed_blocks(&self, draft: &Profile) -> Result<usize> {
        Ok(self.profile_plan(draft)?.len())
    }
}

#[derive(Debug)]
struct Journal {
    baseline: Backup,
    changes: Vec<Change>,
    attempted: usize,
}

impl Journal {
    fn validate(&self) -> Result<()> {
        ensure!(
            (1..=384).contains(&self.changes.len()) && self.attempted <= self.changes.len(),
            "ATK 事务记录数量无效"
        );
        let allowed = &*JOURNAL_RANGES;
        let mut occupied = [false; IMAGE_SIZE];
        let mut distance_seen = false;
        for change in &self.changes {
            let n = change.before.len();
            ensure!(
                (1..=10).contains(&n) && change.after.len() == n && change.before != change.after,
                "ATK 事务块无效"
            );
            match change.address {
                PROFILE => ensure!(
                    self.changes.len() == 1
                        && n == 1
                        && change.before[0] <= 3
                        && change.before[0] == self.baseline.info().profile
                        && change.after[0] <= 3,
                    "ATK 切档记录无效"
                ),
                DISTANCE => {
                    ensure!(
                        n == 1
                            && self.baseline.far_editable()
                            && change.before[0] == self.baseline.far()
                            && change.after[0] <= 1,
                        "ATK 超远距离模式记录无效"
                    );
                    ensure!(!distance_seen, "ATK 事务块重叠");
                    distance_seen = true;
                }
                address => {
                    let at = address as usize;
                    ensure!(
                        allowed.contains(&(at, n))
                            && self.baseline.memory[at..at + n] == change.before,
                        "ATK 事务块超出可编辑范围或与基线不符"
                    );
                    // RAW1 and RAW2 blocks can overlap even when their starts differ.
                    let bytes = &mut occupied[at..at + n];
                    ensure!(!bytes.contains(&true), "ATK 事务块重叠");
                    bytes.fill(true);
                }
            }
        }
        Ok(())
    }

    fn save(&self, root: &Path, replace: bool) -> Result<()> {
        self.validate()?;
        let raw = self.baseline.encode();
        let mut bytes = b"PDR1TXN1".to_vec();
        bytes.extend((raw.len() as u32).to_le_bytes());
        bytes.extend(raw);
        bytes.extend((self.changes.len() as u32).to_le_bytes());
        bytes.extend((self.attempted as u32).to_le_bytes());
        for change in &self.changes {
            bytes.extend(change.address.to_le_bytes());
            bytes.extend((change.before.len() as u32).to_le_bytes());
            bytes.extend(&change.before);
            bytes.extend(&change.after);
        }
        let stored = atomic_write(&journal_path(root), &append_digest(bytes), replace)?;
        Self::decode(&stored)?;
        Ok(())
    }

    fn load(root: &Path) -> Result<Self> {
        Self::decode(&read_bounded(&journal_path(root), JOURNAL_LIMIT)?)
    }

    fn decode(bytes: &[u8]) -> Result<Self> {
        let mut body = checked_body(bytes, JOURNAL_LIMIT)?;
        ensure!(
            &take::<8>(&mut body)? == b"PDR1TXN1",
            "ATK 事务日志格式不受支持"
        );
        let len = u32::from_le_bytes(take(&mut body)?) as usize;
        ensure!(
            (40..=RAW_LIMIT).contains(&len) && len <= body.len(),
            "ATK 事务备份长度错误"
        );
        let baseline = Backup::decode(&body[..len])?;
        body = &body[len..];
        let count = u32::from_le_bytes(take(&mut body)?) as usize;
        let attempted = u32::from_le_bytes(take(&mut body)?) as usize;
        ensure!((1..=384).contains(&count), "ATK 事务块数无效");
        let mut changes = Vec::with_capacity(count);
        for _ in 0..count {
            let address = i32::from_le_bytes(take(&mut body)?);
            let n = u32::from_le_bytes(take(&mut body)?) as usize;
            ensure!((1..=10).contains(&n), "ATK 事务块长度无效");
            let mut before = vec![0; n];
            let mut after = vec![0; n];
            body.read_exact(&mut before)?;
            body.read_exact(&mut after)?;
            changes.push(Change {
                address,
                before,
                after,
            });
        }
        ensure!(body.is_empty(), "ATK 事务日志包含额外数据");
        let journal = Self {
            baseline,
            changes,
            attempted,
        };
        journal.validate()?;
        Ok(journal)
    }

    fn verify_state(&self, actual: &Backup, recovering: bool) -> Result<()> {
        let base = &self.baseline;
        ensure!(base.same_device(actual), "ATK 接口、型号或固件发生变化");
        if self.changes[0].address == PROFILE {
            // A switch can legitimately replace the entire active configuration.
            if self.attempted == 1 && actual.info().profile == self.changes[0].after[0] {
                return Ok(());
            }
            ensure!(
                recovering && base.same_state(actual),
                "ATK 切档结果与事务不一致"
            );
            return Ok(());
        }
        ensure!(base.same_context(actual), "ATK 档案或辅助配置发生变化");
        let mut memory = actual.memory.clone();
        let mut far = [actual.far()];
        for (i, change) in self.changes.iter().enumerate() {
            let observed: &mut [u8] = if change.address == DISTANCE {
                &mut far
            } else {
                let at = change.address as usize;
                &mut memory[at..at + change.before.len()]
            };
            ensure!(
                (recovering && observed == change.before.as_slice())
                    || (i < self.attempted && observed == change.after.as_slice()),
                "ATK 事务块不匹配，检测到部分写入或外部修改"
            );
            observed.copy_from_slice(&change.before);
        }
        ensure!(
            memory == base.memory && far[0] == base.far(),
            "未编辑的 ATK 配置发生变化"
        );
        Ok(())
    }

    fn align_legacy(&mut self, actual: &Backup, root: &Path) -> Result<()> {
        let aligned = chunks(false);
        if self
            .changes
            .iter()
            .all(|c| c.address < 0x300 || aligned.contains(&(c.address as usize, c.before.len())))
        {
            return Ok(());
        }
        // A legacy write can straddle two RAW2 blocks. Migrate only the actual
        // attempted prefix after verifying all unrelated bytes are untouched.
        let mut migrated = Vec::new();
        let mut seen = HashSet::new();
        for change in &self.changes[..self.attempted] {
            if change.address < 0x300 {
                migrated.push(change.clone());
                continue;
            }
            let start = change.address as usize;
            for &(at, size) in aligned {
                if at >= start + change.before.len() || at + size <= start || !seen.insert(at) {
                    continue;
                }
                let before = &self.baseline.memory[at..at + size];
                let after = &actual.memory[at..at + size];
                if before != after {
                    migrated.push(Change {
                        address: at as i32,
                        before: before.to_vec(),
                        after: after.to_vec(),
                    });
                }
            }
        }
        self.attempted = migrated.len();
        self.changes = migrated;
        if self.attempted > 0 {
            self.save(root, true)?;
        }
        Ok(())
    }

    fn commit(&mut self, s: &mut Session<'_>, root: &Path) -> Result<Backup> {
        for (i, change) in self.changes.iter().enumerate() {
            ensure!(
                Info::from_frames(&s.metadata::<3>()?) == self.baseline.info(),
                "ATK 设备身份发生变化"
            );
            ensure!(
                s.read_block(change.address, change.before.len())? == change.before,
                "即将写入的 ATK 配置已被修改"
            );
            self.attempted = i + 1;
            self.save(root, true)?;
            s.write_verified(change.address, &change.after)?;
        }
        let actual = s.snapshot()?;
        self.verify_state(&actual, false)?;
        if self.changes[0].address == PROFILE {
            ensure!(
                actual.same_state(&s.snapshot()?),
                "ATK 切档后两次完整读取不一致"
            );
        }
        s.remaining()?;
        fs::remove_file(journal_path(root))?;
        Ok(actual)
    }

    fn rollback(&mut self, s: &mut Session<'_>, root: &Path) -> Result<Backup> {
        let current = s.snapshot()?;
        self.verify_state(&current, true)?;
        self.align_legacy(&current, root)?;
        for change in self.changes[..self.attempted].iter().rev() {
            ensure!(
                Info::from_frames(&s.metadata::<3>()?) == current.info(),
                "ATK 恢复中设备身份发生变化"
            );
            let data = s.read_block(change.address, change.before.len())?;
            if data == change.before {
                continue;
            }
            ensure!(data == change.after, "ATK 恢复时检测到部分写入或外部修改");
            s.write_verified(change.address, &change.before)?;
        }
        let restored = s.snapshot()?;
        ensure!(
            self.baseline.same_state(&restored),
            "鼠标恢复后完整配置与备份不一致"
        );
        s.remaining()?;
        fs::remove_file(journal_path(root))?;
        Ok(restored)
    }
}

fn check_binding(io: &dyn Transport, baseline: &Backup) -> Result<()> {
    ensure!(
        can_write(io.endpoint()),
        "ATK 写入需要 F58F 有线控制接口及双向 Report 08"
    );
    ensure!(baseline.matches(io.endpoint()), "ATK 备份属于另一接口");
    Ok(())
}

fn execute(
    io: &mut dyn Transport,
    root: &Path,
    base: &Backup,
    changes: Vec<Change>,
) -> Result<Backup> {
    check_binding(io, base)?;
    let _lease = lock(root)?;
    ensure!(!pending(root), "鼠标存在未完成的事务，请先恢复");
    let mut session = Session::new(io, TIMEOUT)?;
    if !changes.first().is_some_and(|c| c.address == PROFILE) {
        for _ in 0..2 {
            ensure!(
                base.same_state(&session.snapshot()?),
                "鼠标配置已变化，请重新读取后编辑"
            );
        }
    }
    let current = session.snapshot()?;
    ensure!(
        base.same_state(&current),
        "ATK 设备身份、固件、档案或完整配置已变化"
    );
    if changes.is_empty() {
        return Ok(current);
    }
    let mut journal = Journal {
        baseline: current,
        changes,
        attempted: 0,
    };
    journal.validate()?;
    let nonce = SystemTime::now().duration_since(UNIX_EPOCH)?.as_nanos();
    let path = root
        .join("backups")
        .join(format!("atk-r1se-{nonce}.pdr1raw"));
    journal.baseline.save(&path)?;
    session.remaining()?;
    journal.save(root, false)?;
    match journal.commit(&mut session, root) {
        Ok(verified) => Ok(verified),
        Err(error) => {
            session.deadline = Instant::now() + Duration::from_secs(30);
            match journal.rollback(&mut session, root) {
                Ok(_) => bail!("鼠标写入失败，已完整恢复原配置。{error:#}"),
                Err(rollback) => bail!(
                    "鼠标事务中断，写入已锁定。备份 {}。{error:#}。回滚失败。{rollback:#}",
                    path.display()
                ),
            }
        }
    }
}

pub fn apply(
    io: &mut dyn Transport,
    root: &Path,
    base: &Backup,
    draft: &Profile,
) -> Result<Backup> {
    execute(io, root, base, base.profile_plan(draft)?)
}

pub fn restore(
    io: &mut dyn Transport,
    root: &Path,
    base: &Backup,
    saved: &Backup,
) -> Result<Backup> {
    ensure!(
        base.same_context(saved),
        "备份的设备、接口、固件、档案或辅助设置不一致"
    );
    execute(io, root, base, base.plan(&saved.memory, saved.far())?)
}

pub fn switch_profile(
    io: &mut dyn Transport,
    root: &Path,
    base: &Backup,
    target: u8,
) -> Result<Backup> {
    let current = base.info().profile;
    ensure!(current <= 3 && target <= 3, "ATK 板载档案索引必须为 0 至 3");
    let mut changes = Vec::new();
    if target != current {
        changes.push(Change::control(PROFILE, current, target));
    }
    execute(io, root, base, changes)
}

pub fn recover(io: &mut dyn Transport, root: &Path) -> Result<Backup> {
    let _lease = lock(root)?;
    let mut journal = Journal::load(root).context("ATK 恢复日志不存在或内容损坏")?;
    check_binding(io, &journal.baseline)?;
    journal.rollback(&mut Session::new(io, TIMEOUT)?, root)
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::atk::tests::sample_backup;

    fn block(base: &Backup, at: usize, len: usize) -> Change {
        let before = base.memory[at..at + len].to_vec();
        let mut after = before.clone();
        after[0] ^= 1;
        Change {
            address: at as i32,
            before,
            after,
        }
    }

    #[test]
    fn both_journal_layouts_round_trip_all_writable_blocks() -> Result<()> {
        for (legacy, frames, blocks) in [(true, 304, 320), (false, 318, 334)] {
            let base = sample_backup(legacy)?;
            let mut changes: Vec<_> = writable_ranges(legacy)
                .into_iter()
                .map(|(at, len)| block(&base, at, len))
                .collect();
            assert_eq!(changes.len(), blocks);
            changes.push(Change::control(DISTANCE, 0, 1));
            let root = crate::test_directory();
            let journal = Journal {
                baseline: base.clone(),
                attempted: changes.len(),
                changes,
            };
            journal.save(&root, false)?;
            let loaded = Journal::load(&root)?;
            assert_eq!(loaded.attempted, blocks + 1);
            assert_eq!(loaded.changes.len(), blocks + 1);
            assert_eq!(loaded.baseline.frame_count(), frames);
            assert!(loaded.baseline.same_state(&base));
        }
        Ok(())
    }

    #[test]
    fn failed_journal_update_preserves_previous_progress_and_can_retry() -> Result<()> {
        use std::os::windows::fs::OpenOptionsExt;

        let root = crate::test_directory();
        let path = journal_path(&root);
        let mut journal = Journal {
            baseline: sample_backup(false)?,
            changes: vec![Change::control(DISTANCE, 0, 1)],
            attempted: 0,
        };
        journal.save(&root, false)?;
        let previous = fs::read(&path)?;
        journal.attempted = 1;
        assert!(journal.save(&root, false).is_err());
        let lock = OpenOptions::new().read(true).share_mode(0).open(&path)?;
        assert!(journal.save(&root, true).is_err());
        drop(lock);
        assert_eq!(fs::read(&path)?, previous);
        assert_eq!(Journal::load(&root)?.attempted, 0);
        assert_eq!(fs::read_dir(path.parent().unwrap())?.count(), 1);
        journal.save(&root, true)?;
        assert_eq!(Journal::load(&root)?.attempted, 1);
        Ok(())
    }

    #[test]
    fn journal_rejects_overlaps_reserved_addresses_and_invalid_controls() -> Result<()> {
        let base = sample_backup(false)?;
        let mut journal = Journal {
            baseline: base.clone(),
            changes: vec![block(&base, 0x31e, 10), block(&base, 0x320, 10)],
            attempted: 1,
        };
        assert_eq!(
            journal.validate().unwrap_err().to_string(),
            "ATK 事务块重叠"
        );
        journal.changes.reverse();
        assert!(journal.validate().is_err());
        journal.changes = vec![Change::control(DISTANCE, 0, 1); 2];
        assert!(journal.validate().is_err());
        journal.changes[0] = Change::control(PROFILE, 0, 1);
        assert!(journal.validate().is_err());
        journal.changes.truncate(1);
        journal.validate()?;

        journal.changes[0] = block(&base, 0, 2);
        for address in [i32::MIN, -1, 6, 0x54, IMAGE_SIZE as i32, i32::MAX] {
            journal.changes[0].address = address;
            assert!(journal.validate().is_err());
        }
        journal.changes[0].address = 0;
        journal.validate()?;
        journal.changes[0].before[1] ^= 1;
        assert!(journal.validate().is_err());
        Ok(())
    }
}
