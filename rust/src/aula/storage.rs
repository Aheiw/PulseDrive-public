pub(super) use crate::files::{backup_path, read_file, save_new, save_replace as save_draft};
use crate::transport::Endpoint;
use anyhow::{ensure, Context, Result};
use base64::{engine::general_purpose::STANDARD, Engine};
use sha2::{Digest, Sha256};
use std::fs;
use std::path::{Path, PathBuf};

const JOURNAL_LIMIT: usize = 65_536;

pub(super) fn endpoint_key(endpoint: &Endpoint) -> String {
    hex::encode_upper(Sha256::digest(endpoint.path.to_uppercase().as_bytes()))
}

fn marker_path(endpoint: &Endpoint, directory: &Path) -> PathBuf {
    let key = endpoint_key(endpoint);
    directory
        .parent()
        .unwrap_or(directory)
        .join("pending-recovery")
        .join(format!("{key}.journal"))
}

pub fn pending(endpoint: &Endpoint, backup_dir: &Path) -> bool {
    marker_path(endpoint, backup_dir)
        .try_exists()
        .unwrap_or(true)
}

pub(super) fn suffix(path: &Path, ending: &str) -> PathBuf {
    let mut text = path.as_os_str().to_os_string();
    text.push(ending);
    PathBuf::from(text)
}

/// Compatible with DeviceWriteRecovery. The endpoint marker is exclusive and
/// pins the journal's digest. Per-page intent is flushed before touching HID.
pub(super) struct Journal {
    marker: PathBuf,
    pub path: PathBuf,
    text: String,
}

impl Journal {
    pub fn begin(endpoint: &Endpoint, path: PathBuf, text: String) -> Result<Self> {
        let directory = path.parent().context("备份目录无效")?;
        ensure!(!pending(endpoint, directory), "键盘已有待恢复的事务");
        ensure!(text.len() <= JOURNAL_LIMIT, "恢复日志超过 64 KiB");
        let marker = marker_path(endpoint, directory);
        let digest = STANDARD.encode(Sha256::digest(text.as_bytes()));
        let record = format!(
            "{}\n{digest}",
            path.to_str().context("恢复路径包含无效字符")?
        );
        ensure!(record.len() <= JOURNAL_LIMIT, "恢复标记超过 64 KiB");
        save_new(&path, text.as_bytes())?;
        save_new(&marker, record.as_bytes())?;
        let journal = Self { marker, path, text };
        journal.verify()?;
        Ok(journal)
    }

    pub fn open(endpoint: &Endpoint, directory: &Path) -> Result<Self> {
        let directory = std::path::absolute(directory)?;
        let marker = marker_path(endpoint, &directory);
        let record = String::from_utf8(read_file(&marker, JOURNAL_LIMIT)?)?;
        let path = PathBuf::from(record.lines().next().context("缺少恢复日志路径")?);
        let candidates = directory
            .parent()
            .context("备份目录无效")?
            .join("candidates");
        let name = path
            .file_name()
            .context("恢复记录路径错误")?
            .to_string_lossy();
        let keys = format!(
            "aula-f87pro-{}.recovery-required.txt",
            endpoint_key(endpoint)
        );
        ensure!(
            path.is_absolute()
                && !name.contains(':')
                && ((path.parent() == Some(&directory) && name.ends_with(".recovery"))
                    || (path.parent() == Some(&candidates) && name == keys)),
            "恢复记录不属于当前配置目录"
        );
        let text = String::from_utf8(read_file(&path, JOURNAL_LIMIT)?)?;
        let journal = Self { marker, path, text };
        journal.verify()?;
        Ok(journal)
    }

    pub fn verify(&self) -> Result<()> {
        let record = String::from_utf8(read_file(&self.marker, JOURNAL_LIMIT)?)?;
        let fields: Vec<_> = record.lines().collect();
        let data = read_file(&self.path, JOURNAL_LIMIT)?;
        ensure!(
            matches!(fields.len(), 1 | 2)
                && Path::new(fields[0]) == self.path
                && data == self.text.as_bytes()
                && (fields.len() == 1 || fields[1] == STANDARD.encode(Sha256::digest(data))),
            "恢复日志归属或校验失败"
        );
        Ok(())
    }

    pub fn fields(&self) -> Vec<&str> {
        self.text.lines().collect()
    }

    pub fn mark(&self, ending: &str, data: &[u8]) -> Result<()> {
        save_new(&suffix(&self.path, ending), data)
    }

    pub fn check_mark(&self, ending: &str, data: &[u8]) -> Result<()> {
        ensure!(
            read_file(&suffix(&self.path, ending), data.len())? == data,
            "写入记录损坏"
        );
        Ok(())
    }

    pub fn finish(&self) -> Result<()> {
        self.verify()?;
        fs::remove_file(&self.marker)?;
        let _ = fs::remove_file(&self.path);
        Ok(())
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::files::save_verified;
    use std::io;

    #[test]
    fn failed_publication_keeps_marker_hidden_and_cleans_up() -> Result<()> {
        let dir = crate::test_directory().join("backups");
        let ep = Endpoint::default();
        let marker = marker_path(&ep, &dir);
        let error = save_verified(&marker, b"record", |tmp, target| {
            assert_eq!(target, marker);
            assert!(!pending(&ep, &dir));
            assert_eq!(fs::read(tmp)?, b"record");
            Err(io::ErrorKind::StorageFull.into())
        })
        .unwrap_err();
        assert_eq!(
            error.downcast_ref::<io::Error>().unwrap().kind(),
            io::ErrorKind::StorageFull
        );
        assert!(!pending(&ep, &dir));
        assert!(fs::read_dir(marker.parent().unwrap())?.next().is_none());
        Ok(())
    }

    #[test]
    fn competing_backups_preserve_the_winner_and_drafts_can_replace() -> Result<()> {
        let dir = crate::test_directory().join("配置");
        let path = dir.join("键盘.pdf87raw");
        let start = std::sync::Barrier::new(2);
        let (first, second) = std::thread::scope(|scope| {
            let writer = scope.spawn(|| {
                start.wait();
                save_new(&path, b"first")
            });
            start.wait();
            let second = save_new(&path, b"second");
            (writer.join().unwrap(), second)
        });
        assert_ne!(first.is_ok(), second.is_ok());
        let winner = if first.is_ok() { "first" } else { "second" };
        assert!(save_new(&path, b"third").is_err());
        assert_eq!(fs::read_to_string(&path)?, winner);
        assert_eq!(fs::read_dir(&dir)?.count(), 1);

        let draft = dir.join("草稿.pdm");
        save_draft(&draft, b"before")?;
        save_draft(&draft, b"after")?;
        assert_eq!(fs::read(&draft)?, b"after");
        assert_eq!(fs::read_dir(&dir)?.count(), 2);
        Ok(())
    }

    #[test]
    fn new_backups_support_long_paths_without_truncating_names() -> Result<()> {
        let dir = crate::test_directory()
            .join("配置".repeat(70))
            .join("备份".repeat(70));
        let path = dir.join("键盘.pdf87raw");
        let invalid = suffix(&path, "\0extra");
        assert!(save_new(&invalid, b"invalid").is_err());
        assert!(!path.try_exists()?);
        save_new(&path, b"complete")?;
        assert_eq!(fs::read(&path)?, b"complete");
        Ok(())
    }

    #[test]
    fn rejected_journal_does_not_block_retry() -> Result<()> {
        let dir = crate::test_directory().join("backups");
        let ep = Endpoint::default();
        let path = dir.join("keyboard.recovery");
        assert!(Journal::begin(&ep, path.clone(), "x".repeat(65537)).is_err());
        assert!(!pending(&ep, &dir), "校验失败后遗留了恢复标记");
        assert!(!path.try_exists()?);

        let text = "x".repeat(65536);
        Journal::begin(&ep, path, text.clone())?;
        let journal = Journal::open(&ep, &dir)?;
        assert_eq!(journal.text, text);
        journal.finish()?;
        assert!(!pending(&ep, &dir));
        Ok(())
    }
}
