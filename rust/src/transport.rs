//! One exclusive lease covers a complete transaction, including recovery.
use anyhow::{bail, Result};
use std::time::Duration;

mod windows;
pub use windows::{enumerate, Device, ExchangeStage};

#[derive(Clone, Debug, Default, PartialEq, Eq)]
pub struct Endpoint {
    pub path: String,
    pub vid: u16,
    pub pid: u16,
    pub usage_page: u16,
    pub usage: u16,
    pub input_len: u16,
    pub output_len: u16,
    pub feature_len: u16,
    pub input_ids: Vec<u8>,
    pub output_ids: Vec<u8>,
    pub feature_ids: Vec<u8>,
}

pub trait Transport {
    fn endpoint(&self) -> &Endpoint;

    fn exchange(
        &mut self,
        _request: &[u8],
        _timeout: Duration,
        _accept: &mut dyn FnMut(&[u8]) -> bool,
    ) -> Result<Vec<u8>> {
        bail!("此接口不支持 HID 请求")
    }

    fn send(&mut self, _request: &[u8], _timeout: Duration) -> Result<()> {
        bail!("此接口不支持 HID 输出")
    }

    fn exchange_many(
        &mut self,
        _request: &[u8],
        _count: usize,
        _timeout: Duration,
    ) -> Result<Vec<Vec<u8>>> {
        bail!("此接口不支持分帧读取")
    }

    fn get_feature(&mut self, _report_id: u8, _timeout: Duration) -> Result<Vec<u8>> {
        bail!("此接口不支持 Feature 读取")
    }

    fn set_feature(&mut self, _report: &[u8], _timeout: Duration) -> Result<()> {
        bail!("此接口不支持 Feature 输出")
    }
}
