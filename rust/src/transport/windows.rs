use super::{Endpoint, Transport};
use anyhow::{ensure, Context, Result};
use sha2::{Digest, Sha256};
use std::{
    fs::{self, File, OpenOptions},
    io,
    mem::{size_of, zeroed},
    os::windows::{fs::OpenOptionsExt, io::AsRawHandle},
    path::Path,
    ptr::{null, null_mut},
    sync::mpsc,
    thread,
    time::{Duration, Instant},
};
use windows_sys::{
    core::GUID,
    Win32::{
        Devices::{DeviceAndDriverInstallation::*, HumanInterfaceDevice::*},
        Foundation::{
            ERROR_IO_PENDING, ERROR_NO_MORE_ITEMS, ERROR_SEM_TIMEOUT, ERROR_TIMEOUT,
            INVALID_HANDLE_VALUE, WAIT_TIMEOUT,
        },
        Storage::FileSystem::{
            ReadFile, WriteFile, FILE_FLAG_OVERLAPPED, FILE_SHARE_READ, FILE_SHARE_WRITE,
        },
        System::IO::{CancelIoEx, GetOverlappedResult, GetOverlappedResultEx, OVERLAPPED},
    },
};

struct DeviceSet(HDEVINFO);
impl Drop for DeviceSet {
    fn drop(&mut self) {
        unsafe { SetupDiDestroyDeviceInfoList(self.0) };
    }
}

struct Preparsed(PHIDP_PREPARSED_DATA);
impl Drop for Preparsed {
    fn drop(&mut self) {
        unsafe { HidD_FreePreparsedData(self.0) };
    }
}

pub fn enumerate() -> Result<Vec<Endpoint>> {
    let mut endpoints = Vec::new();
    // SetupAPI writes a variable-length path immediately after cbSize.
    unsafe {
        let mut guid: GUID = zeroed();
        HidD_GetHidGuid(&mut guid);
        let raw = SetupDiGetClassDevsW(
            &guid,
            null(),
            null_mut(),
            DIGCF_PRESENT | DIGCF_DEVICEINTERFACE,
        );
        if raw == INVALID_HANDLE_VALUE as HDEVINFO {
            return Err(io::Error::last_os_error().into());
        }
        let set = DeviceSet(raw);
        for index in 0.. {
            let mut interface: SP_DEVICE_INTERFACE_DATA = zeroed();
            interface.cbSize = size_of::<SP_DEVICE_INTERFACE_DATA>() as u32;
            if SetupDiEnumDeviceInterfaces(set.0, null(), &guid, index, &mut interface) == 0 {
                let err = io::Error::last_os_error();
                if err.raw_os_error() == Some(ERROR_NO_MORE_ITEMS as i32) {
                    break;
                }
                return Err(err.into());
            }
            let mut len = 0;
            SetupDiGetDeviceInterfaceDetailW(
                set.0,
                &interface,
                null_mut(),
                0,
                &mut len,
                null_mut(),
            );
            if !(8..=131072).contains(&len) {
                continue;
            }
            let mut buffer = vec![0u32; (len as usize).div_ceil(4)];
            let detail = buffer
                .as_mut_ptr()
                .cast::<SP_DEVICE_INTERFACE_DETAIL_DATA_W>();
            (*detail).cbSize = size_of::<SP_DEVICE_INTERFACE_DETAIL_DATA_W>() as u32;
            if SetupDiGetDeviceInterfaceDetailW(
                set.0,
                &interface,
                detail,
                len,
                null_mut(),
                null_mut(),
            ) == 0
            {
                continue;
            }
            let path = std::slice::from_raw_parts(
                buffer.as_ptr().add(1).cast::<u16>(),
                (len as usize - 4) / 2,
            );
            let Some(end) = path.iter().position(|&word| word == 0) else {
                continue;
            };
            let Ok(path) = String::from_utf16(&path[..end]) else {
                continue;
            };
            let lower = path.to_ascii_lowercase();
            if ![
                "vid_3554&pid_f58f",
                "vid_3554&pid_f58e",
                "vid_3554&pid_fa09",
                "vid_258a&pid_010c",
            ]
            .iter()
            .any(|id| lower.contains(id))
            {
                continue;
            }
            if let Ok(file) = OpenOptions::new()
                .read(true)
                .share_mode(FILE_SHARE_READ | FILE_SHARE_WRITE)
                .open(&path)
            {
                if let Ok(ep) = describe(&file, path) {
                    endpoints.push(ep);
                }
            }
        }
    }
    Ok(endpoints)
}

fn describe(file: &File, path: String) -> Result<Endpoint> {
    let handle = file.as_raw_handle();
    unsafe {
        let mut attrs: HIDD_ATTRIBUTES = zeroed();
        attrs.Size = size_of::<HIDD_ATTRIBUTES>() as u32;
        let mut raw = 0;
        if HidD_GetAttributes(handle, &mut attrs) == 0
            || HidD_GetPreparsedData(handle, &mut raw) == 0
        {
            return Err(io::Error::last_os_error().into());
        }
        let data = Preparsed(raw);
        let mut caps: HIDP_CAPS = zeroed();
        ensure!(
            HidP_GetCaps(data.0, &mut caps) == HIDP_STATUS_SUCCESS,
            "无法读取 HID 描述符"
        );
        Ok(Endpoint {
            path,
            vid: attrs.VendorID,
            pid: attrs.ProductID,
            usage_page: caps.UsagePage,
            usage: caps.Usage,
            input_len: caps.InputReportByteLength,
            output_len: caps.OutputReportByteLength,
            feature_len: caps.FeatureReportByteLength,
            input_ids: data.ids(
                HidP_Input,
                caps.NumberInputButtonCaps,
                caps.NumberInputValueCaps,
            )?,
            output_ids: data.ids(
                HidP_Output,
                caps.NumberOutputButtonCaps,
                caps.NumberOutputValueCaps,
            )?,
            feature_ids: data.ids(
                HidP_Feature,
                caps.NumberFeatureButtonCaps,
                caps.NumberFeatureValueCaps,
            )?,
        })
    }
}

impl Preparsed {
    fn ids(&self, kind: HIDP_REPORT_TYPE, mut buttons: u16, mut values: u16) -> Result<Vec<u8>> {
        ensure!(buttons <= 4096 && values <= 4096, "HID 描述符异常");
        let mut ids = Vec::new();
        unsafe {
            if buttons > 0 {
                let mut caps: Vec<HIDP_BUTTON_CAPS> = vec![zeroed(); buttons.into()];
                ensure!(
                    HidP_GetButtonCaps(kind, caps.as_mut_ptr(), &mut buttons, self.0)
                        == HIDP_STATUS_SUCCESS,
                    "HID 按键报告无效"
                );
                ids.extend(caps.iter().take(buttons.into()).map(|entry| entry.ReportID));
            }
            if values > 0 {
                let mut caps: Vec<HIDP_VALUE_CAPS> = vec![zeroed(); values.into()];
                ensure!(
                    HidP_GetValueCaps(kind, caps.as_mut_ptr(), &mut values, self.0)
                        == HIDP_STATUS_SUCCESS,
                    "HID 数值报告无效"
                );
                ids.extend(caps.iter().take(values.into()).map(|entry| entry.ReportID));
            }
        }
        ids.sort_unstable();
        ids.dedup();
        Ok(ids)
    }
}

enum Operation {
    Write(Vec<u8>),
    Read,
    Get(u8),
    Set(Vec<u8>),
}

#[derive(Debug, Clone, Copy)]
pub enum ExchangeStage {
    Send,
    Receive,
}

impl std::fmt::Display for ExchangeStage {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        f.write_str(match self {
            Self::Send => "发送 HID 请求失败",
            Self::Receive => "接收 HID 回包失败",
        })
    }
}

fn timeout() -> io::Error {
    io::Error::new(io::ErrorKind::TimedOut, "HID 操作超时")
}

fn is_timeout(error: &anyhow::Error) -> bool {
    error.downcast_ref::<io::Error>().is_some_and(|err| {
        err.kind() == io::ErrorKind::TimedOut
            || matches!(
                err.raw_os_error().map(|code| code as u32),
                Some(WAIT_TIMEOUT | ERROR_TIMEOUT | ERROR_SEM_TIMEOUT)
            )
    })
}

struct Request {
    operation: Operation,
    deadline: Instant,
    reply: mpsc::Sender<Result<Vec<u8>>>,
}

pub struct Device {
    endpoint: Endpoint,
    channel: Option<mpsc::Sender<Request>>,
    worker: Option<thread::JoinHandle<()>>,
}

impl Drop for Device {
    fn drop(&mut self) {
        // After timeout the detached worker retains the lock until the OS call finishes.
        if self.channel.take().is_some() {
            if let Some(worker) = self.worker.take() {
                let _ = worker.join();
            }
        }
    }
}

impl Device {
    pub fn open(ep: &Endpoint, root: &Path) -> Result<Self> {
        ensure!(
            ep.path.starts_with(r"\\?\") && ep.path.to_ascii_lowercase().contains("hid#"),
            "接口路径无效"
        );
        let lock_dir = root.join("transaction-locks");
        fs::create_dir_all(&lock_dir)?;
        let hash = hex::encode_upper(Sha256::digest(ep.path.to_uppercase().as_bytes()));
        let lock = OpenOptions::new()
            .read(true)
            .write(true)
            .create(true)
            .truncate(false)
            .share_mode(0)
            .open(lock_dir.join(format!("{hash}.lock")))
            .context("设备被占用")?;
        let mut options = OpenOptions::new();
        options
            .read(true)
            .write(true)
            .share_mode(FILE_SHARE_READ | FILE_SHARE_WRITE);
        if ep.feature_len == 0 || ep.output_len != 0 {
            options.custom_flags(FILE_FLAG_OVERLAPPED);
        }
        let file = options.open(&ep.path).context("无法打开设备，请重新扫描")?;
        ensure!(
            describe(&file, ep.path.clone())? == *ep,
            "接口已变化，请重新扫描"
        );
        let (tx, rx) = mpsc::channel::<Request>();
        let descriptor = ep.clone();
        let worker = thread::Builder::new().name("hid".into()).spawn(move || {
            let _lease = lock;
            for req in rx {
                let result = execute(&file, &descriptor, req.operation, req.deadline);
                if req.reply.send(result).is_err() {
                    break;
                }
            }
        })?;
        Ok(Self {
            endpoint: ep.clone(),
            channel: Some(tx),
            worker: Some(worker),
        })
    }

    fn call(&mut self, operation: Operation, deadline: Instant) -> Result<Vec<u8>> {
        // A late report could be mistaken for the next request's reply. Return
        // the sender only after a completed, non-timeout exchange with the worker.
        let channel = self.channel.take().context("HID 会话已结束")?;
        ensure!(deadline > Instant::now(), timeout());
        let (reply, result) = mpsc::channel();
        channel
            .send(Request {
                operation,
                deadline,
                reply,
            })
            .map_err(|_| anyhow::anyhow!("设备已断开"))?;
        match result.recv_timeout(deadline.saturating_duration_since(Instant::now())) {
            Ok(Err(error)) if is_timeout(&error) => Err(timeout().into()),
            Ok(value) => {
                self.channel = Some(channel);
                value
            }
            Err(mpsc::RecvTimeoutError::Timeout) => Err(timeout().into()),
            Err(mpsc::RecvTimeoutError::Disconnected) => {
                Err(anyhow::anyhow!("HID 会话意外结束，请重新读取"))
            }
        }
    }
}

fn execute(file: &File, ep: &Endpoint, op: Operation, deadline: Instant) -> Result<Vec<u8>> {
    ensure!(Instant::now() < deadline, timeout());
    let handle = file.as_raw_handle();
    match op {
        Operation::Get(id) => {
            ensure!(
                ep.feature_len > 0 && ep.feature_ids.contains(&id),
                "未知 Feature ID"
            );
            let mut report = vec![0u8; ep.feature_len.into()];
            report[0] = id;
            if unsafe { HidD_GetFeature(handle, report.as_mut_ptr().cast(), ep.feature_len.into()) }
                == 0
            {
                return Err(io::Error::last_os_error().into());
            }
            ensure!(report[0] == id, "Feature ID 不匹配");
            Ok(report)
        }
        Operation::Set(report) => {
            check_report(&report, ep.feature_len, &ep.feature_ids)?;
            if unsafe { HidD_SetFeature(handle, report.as_ptr().cast(), ep.feature_len.into()) }
                == 0
            {
                return Err(io::Error::last_os_error().into());
            }
            Ok(Vec::new())
        }
        Operation::Write(mut report) => {
            check_report(&report, ep.output_len, &ep.output_ids)?;
            transfer(file, &mut report, true, deadline)?;
            Ok(Vec::new())
        }
        Operation::Read => {
            ensure!(ep.input_len > 0, "缺少输入报告");
            let mut report = vec![0; ep.input_len.into()];
            transfer(file, &mut report, false, deadline)?;
            Ok(report)
        }
    }
}

fn check_report(data: &[u8], len: u16, ids: &[u8]) -> Result<()> {
    ensure!(len > 0 && data.len() == len as usize, "HID 报告长度不匹配");
    ensure!(ids.contains(&data[0]), "HID 报告 ID 不匹配");
    Ok(())
}

fn transfer(file: &File, bytes: &mut [u8], write: bool, deadline: Instant) -> Result<()> {
    // There is only one outstanding I/O per handle. On timeout, keep the stack
    // buffer, OVERLAPPED and file alive until cancellation has been drained.
    let handle = file.as_raw_handle();
    let len = bytes.len() as u32;
    unsafe {
        let mut overlapped: OVERLAPPED = zeroed();
        let mut done = 0;
        let started = if write {
            WriteFile(handle, bytes.as_ptr(), len, &mut done, &mut overlapped)
        } else {
            ReadFile(handle, bytes.as_mut_ptr(), len, &mut done, &mut overlapped)
        };
        if started == 0 {
            let err = io::Error::last_os_error();
            if err.raw_os_error() != Some(ERROR_IO_PENDING as i32) {
                return Err(err.into());
            }
            let millis = deadline
                .saturating_duration_since(Instant::now())
                .as_millis()
                .clamp(1, u32::MAX as u128 - 1);
            if GetOverlappedResultEx(handle, &overlapped, &mut done, millis as u32, 0) == 0 {
                let err = io::Error::last_os_error();
                CancelIoEx(handle, &overlapped);
                GetOverlappedResult(handle, &overlapped, &mut done, 1);
                return Err(err.into());
            }
        }
        ensure!(done == len, "HID 报告被截断");
        Ok(())
    }
}

impl Transport for Device {
    fn endpoint(&self) -> &Endpoint {
        &self.endpoint
    }

    fn exchange(
        &mut self,
        request: &[u8],
        timeout: Duration,
        accept: &mut dyn FnMut(&[u8]) -> bool,
    ) -> Result<Vec<u8>> {
        let deadline = Instant::now() + timeout;
        self.call(Operation::Write(request.to_vec()), deadline)
            .context(ExchangeStage::Send)?;
        loop {
            let report = self
                .call(Operation::Read, deadline)
                .context(ExchangeStage::Receive)?;
            if accept(&report) {
                return Ok(report);
            }
        }
    }

    fn send(&mut self, request: &[u8], timeout: Duration) -> Result<()> {
        self.call(Operation::Write(request.to_vec()), Instant::now() + timeout)?;
        Ok(())
    }

    fn exchange_many(
        &mut self,
        request: &[u8],
        count: usize,
        timeout: Duration,
    ) -> Result<Vec<Vec<u8>>> {
        ensure!((1..=1024).contains(&count), "分帧数无效");
        let deadline = Instant::now() + timeout;
        self.call(Operation::Write(request.to_vec()), deadline)?;
        (0..count)
            .map(|_| self.call(Operation::Read, deadline))
            .collect()
    }

    fn get_feature(&mut self, report_id: u8, timeout: Duration) -> Result<Vec<u8>> {
        self.call(Operation::Get(report_id), Instant::now() + timeout)
    }

    fn set_feature(&mut self, report: &[u8], timeout: Duration) -> Result<()> {
        self.call(Operation::Set(report.to_vec()), Instant::now() + timeout)?;
        Ok(())
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn test_device() -> (Device, mpsc::Receiver<Request>) {
        let (tx, rx) = mpsc::channel();
        let device = Device {
            endpoint: Endpoint::default(),
            channel: Some(tx),
            worker: None,
        };
        (device, rx)
    }

    #[test]
    fn exchange_preserves_timeout_stage_and_ends_the_session() {
        let (mut device, rx) = test_device();
        let worker = thread::spawn(move || {
            let write = rx.recv().unwrap();
            assert!(matches!(write.operation, Operation::Write(_)));
            write.reply.send(Ok(vec![])).unwrap();
            let read = rx.recv().unwrap();
            assert!(matches!(read.operation, Operation::Read));
            // Keep the reply channel open until the client deadline expires.
            assert!(rx.recv().is_err());
        });
        let err = device
            .exchange(&[8; 17], Duration::from_millis(250), &mut |_| true)
            .unwrap_err();
        assert!(matches!(
            err.downcast_ref::<ExchangeStage>(),
            Some(ExchangeStage::Receive)
        ));
        assert_eq!(
            err.downcast_ref::<io::Error>().unwrap().kind(),
            io::ErrorKind::TimedOut
        );
        assert!(device.channel.is_none());
        worker.join().unwrap();
    }

    #[test]
    fn worker_timeout_blocks_followup_writes() {
        for error in [
            timeout(),
            io::Error::from_raw_os_error(WAIT_TIMEOUT as i32),
            io::Error::from_raw_os_error(ERROR_TIMEOUT as i32),
            io::Error::from_raw_os_error(ERROR_SEM_TIMEOUT as i32),
        ] {
            let (mut device, rx) = test_device();
            let worker = thread::spawn(move || {
                let write = rx.recv().unwrap();
                assert!(matches!(write.operation, Operation::Write(_)));
                write.reply.send(Err(error.into())).unwrap();
                rx.recv().is_ok()
            });
            let err = device
                .exchange(&[8; 17], Duration::from_secs(1), &mut |_| true)
                .unwrap_err();
            let followup = device.send(&[8; 17], Duration::from_secs(1));
            drop(device);
            assert!(!worker.join().unwrap(), "超时后仍向旧会话发送了请求");
            assert!(followup.is_err());
            assert!(matches!(
                err.downcast_ref::<ExchangeStage>(),
                Some(ExchangeStage::Send)
            ));
            assert_eq!(
                err.downcast_ref::<io::Error>().unwrap().kind(),
                io::ErrorKind::TimedOut
            );
        }
    }

    #[test]
    fn expired_read_deadline_closes_the_queue_without_dispatch() {
        let (mut device, rx) = test_device();
        let err = device.call(Operation::Read, Instant::now()).unwrap_err();
        assert_eq!(
            err.downcast_ref::<io::Error>().unwrap().kind(),
            io::ErrorKind::TimedOut
        );
        assert!(matches!(
            rx.try_recv(),
            Err(mpsc::TryRecvError::Disconnected)
        ));
    }

    #[test]
    fn rejected_report_keeps_the_session_available_for_recovery() {
        let (mut device, rx) = test_device();
        let worker = thread::spawn(move || {
            let write = rx.recv().unwrap();
            let Operation::Set(data) = write.operation else {
                panic!("应为 Feature 写入");
            };
            let result = check_report(&data, 2, &[6]).map(|_| vec![]);
            write.reply.send(result).unwrap();
            let read = rx.recv().unwrap();
            assert!(matches!(read.operation, Operation::Get(6)));
            read.reply.send(Ok(vec![6, 1])).unwrap();
        });
        let limit = Duration::from_secs(1);
        assert!(device.set_feature(&[6], limit).is_err());
        assert_eq!(device.get_feature(6, limit).unwrap(), [6, 1]);
        worker.join().unwrap();
    }

    #[test]
    fn output_requires_full_frame_and_matching_report_id() {
        assert!(check_report(&[], 0, &[]).is_err());
        assert!(check_report(&[8; 16], 17, &[8]).is_err());
        assert!(check_report(&[8; 17], 17, &[]).is_err());
        assert!(check_report(&[7; 17], 17, &[8]).is_err());
        assert!(check_report(&[8; 17], 17, &[8]).is_ok());
    }
}
