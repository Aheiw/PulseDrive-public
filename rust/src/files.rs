use anyhow::{ensure, Context, Result};
use std::fs::{self, File, OpenOptions};
use std::io::{self, Read, Write};
use std::os::windows::ffi::OsStrExt;
use std::path::{Path, PathBuf};
use std::time::{SystemTime, UNIX_EPOCH};
use windows_sys::Win32::Storage::FileSystem::{MoveFileExW, MOVEFILE_WRITE_THROUGH};

/// Move a file within its directory without replacing a competing writer's file.
pub fn rename_new(source: &Path, destination: &Path) -> io::Result<()> {
    if source.parent() != destination.parent() {
        return Err(io::ErrorKind::InvalidInput.into());
    }
    // Use the existing directory's extended path for both names, even when
    // only one of the two paths would exceed the Win32 path limit.
    let parent = source.parent().ok_or(io::ErrorKind::InvalidInput)?;
    let directory = fs::canonicalize(parent)?;
    let wide = |path: &Path| -> io::Result<Vec<u16>> {
        let name = path.file_name().ok_or(io::ErrorKind::InvalidInput)?;
        if name.encode_wide().any(|unit| unit == 0) {
            return Err(io::ErrorKind::InvalidInput.into());
        }
        let absolute = directory.join(name);
        Ok(absolute.as_os_str().encode_wide().chain([0]).collect())
    };
    let source = wide(source)?;
    let destination = wide(destination)?;
    // SAFETY: Both paths are absolute and NUL-terminated. Omitting
    // MOVEFILE_REPLACE_EXISTING keeps creation exclusive.
    if unsafe {
        MoveFileExW(
            source.as_ptr(),
            destination.as_ptr(),
            MOVEFILE_WRITE_THROUGH,
        )
    } == 0
    {
        return Err(io::Error::last_os_error());
    }
    Ok(())
}

pub(crate) fn read_file(path: &Path, max: usize) -> Result<Vec<u8>> {
    let info =
        fs::symlink_metadata(path).with_context(|| format!("无法读取 {}", path.display()))?;
    ensure!(
        info.is_file() && info.len() <= max as u64,
        "文件类型或长度不正确"
    );
    #[cfg(windows)]
    {
        use std::os::windows::fs::MetadataExt;
        ensure!(info.file_attributes() & 0x400 == 0, "请使用原始文件");
    }
    let mut bytes = Vec::new();
    File::open(path)?
        .take(max as u64 + 1)
        .read_to_end(&mut bytes)?;
    ensure!(bytes.len() <= max, "文件超出大小限制");
    Ok(bytes)
}

pub(crate) fn backup_path(directory: &Path, prefix: &str, extension: &str) -> Result<PathBuf> {
    let directory = std::path::absolute(directory)?;
    let now = SystemTime::now().duration_since(UNIX_EPOCH)?.as_nanos();
    Ok(directory.join(format!("{prefix}-{now}-{}.{extension}", std::process::id())))
}

pub(crate) fn save_new(path: &Path, bytes: &[u8]) -> Result<()> {
    save_verified(path, bytes, rename_new).with_context(|| format!("无法新建 {}", path.display()))
}

pub(crate) fn save_replace(path: &Path, bytes: &[u8]) -> Result<()> {
    save_verified(path, bytes, |tmp, path| fs::rename(tmp, path))
}

/// Verify the staged bytes before publishing a backup or replacing a recovery
/// journal. On failure only the temporary file created by this call is removed.
pub(crate) fn save_verified(
    path: &Path,
    bytes: &[u8],
    publish: impl FnOnce(&Path, &Path) -> io::Result<()>,
) -> Result<()> {
    let path = std::path::absolute(path)?;
    ensure!(
        !path.as_os_str().encode_wide().any(|c| c == 0),
        "文件路径无效"
    );
    let directory = path.parent().context("文件保存路径无效")?;
    fs::create_dir_all(directory)?;
    let tmp = backup_path(directory, ".pulsedrive", "tmp")?;
    let file = OpenOptions::new().write(true).create_new(true).open(&tmp)?;
    let result =
        write_verified(file, &tmp, bytes).and_then(|()| publish(&tmp, &path).map_err(Into::into));
    if result.is_err() {
        let _ = fs::remove_file(tmp);
    }
    result
}

fn write_verified(mut file: File, tmp: &Path, bytes: &[u8]) -> Result<()> {
    file.write_all(bytes)?;
    file.sync_all()?;
    drop(file);
    ensure!(read_file(tmp, bytes.len())? == bytes, "文件落盘校验失败");
    Ok(())
}
