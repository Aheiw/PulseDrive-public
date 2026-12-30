use anyhow::{ensure, Context, Result};
use pulsedrive::{
    atk, aula, music,
    transport::{self, Device, Endpoint, ExchangeStage},
};
use std::{
    path::Path,
    sync::{atomic::AtomicBool, Arc, Mutex},
};

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Kind {
    Mouse,
    Wired,
    Radio,
}

impl Kind {
    pub fn label(self) -> &'static str {
        match self {
            Self::Mouse => "ATK / VXE R1 SE+",
            Self::Wired => "AULA F87 Pro",
            Self::Radio => "F87 Pro · 2.4 GHz",
        }
    }

    fn select(self, all: &[Endpoint]) -> Port {
        let matches = all.iter().filter(|ep| match self {
            Self::Mouse => atk::is_candidate(ep),
            Self::Wired => aula::is_wired(ep),
            Self::Radio => aula::is_wireless(ep),
        });
        // A unique wired mouse takes priority regardless of HID enumeration order.
        if self == Self::Mouse && matches.clone().any(|ep| ep.pid == 0xf58f) {
            return Self::unique(matches.filter(|ep| ep.pid == 0xf58f));
        }
        Self::unique(matches)
    }

    fn unique<'a>(mut matches: impl Iterator<Item = &'a Endpoint>) -> Port {
        let Some(candidate) = matches.next() else {
            return Port::default();
        };
        if matches.next().is_some() {
            return Port {
                ambiguous: true,
                ..Default::default()
            };
        }
        Port {
            endpoint: Some(candidate.clone()),
            ..Default::default()
        }
    }
}

#[derive(Default, Clone)]
pub struct Port {
    pub endpoint: Option<Endpoint>,
    ambiguous: bool,
    battery: Option<(u8, bool)>,
    battery_error: Option<&'static str>,
}

// Only bounded, path-free descriptions reach the window title, tooltip and export.
fn battery_error(error: anyhow::Error) -> &'static str {
    let timed_out = error
        .downcast_ref::<std::io::Error>()
        .is_some_and(|e| e.kind() == std::io::ErrorKind::TimedOut);
    match (error.downcast_ref::<ExchangeStage>(), timed_out) {
        (Some(ExchangeStage::Send), true) => "电量请求超时",
        (Some(ExchangeStage::Receive), true) => "电量响应超时",
        (Some(ExchangeStage::Send), false) => "电量请求失败",
        (Some(ExchangeStage::Receive), false) => "电量接收失败",
        (None, true) => "电量查询超时",
        (None, false) => "电量回包无效",
    }
}

impl Port {
    fn update_battery(&mut self, previous: &Port, result: Result<(u8, bool), &'static str>) {
        match result {
            Ok(reading) => {
                self.battery = Some(reading);
                self.battery_error = None;
            }
            Err(reason) => {
                self.battery = previous
                    .battery
                    .filter(|_| self.endpoint.is_some() && self.endpoint == previous.endpoint);
                self.battery_error = Some(reason);
            }
        }
    }

    pub fn status(&self) -> String {
        if self.ambiguous {
            return "多个匹配接口，请仅连接一台".into();
        }
        let Some(ep) = &self.endpoint else {
            return "离线编辑".into();
        };
        let mode = if matches!(ep.pid, 0xf58e | 0xfa09) {
            "2.4 GHz"
        } else {
            "USB 有线"
        };
        let Some((value, charging)) = self.battery else {
            return if aula::is_wired(ep) {
                mode.into()
            } else {
                format!("{mode} · {}", self.battery_error.unwrap_or("电量未获取"))
            };
        };
        let suffix = if self.battery_error.is_some() {
            " · 上次读数"
        } else if charging {
            " · 充电中"
        } else {
            ""
        };
        format!("{mode}   {value}%{suffix}")
    }

    pub fn writable(&self) -> bool {
        self.endpoint
            .as_ref()
            .is_some_and(|ep| atk::can_write(ep) || aula::is_wired(ep) || aula::is_wireless(ep))
    }
}

#[derive(Default, Clone)]
pub struct Devices {
    pub mouse: Port,
    pub wired: Port,
    pub radio: Port,
    pub endpoints: Vec<Endpoint>,
}

impl Devices {
    pub fn port(&self, kind: Kind) -> &Port {
        match kind {
            Kind::Mouse => &self.mouse,
            Kind::Wired => &self.wired,
            Kind::Radio => &self.radio,
        }
    }

    pub fn keyboard(&self) -> Kind {
        if self.wired.endpoint.is_none() && self.radio.endpoint.is_some() {
            Kind::Radio
        } else {
            Kind::Wired
        }
    }

    pub fn summary(&self, separator: &str) -> String {
        let mut summary = format!(
            "R1 SE+  {}{separator}F87 Pro  {}",
            self.mouse.status(),
            self.port(self.keyboard()).status()
        );
        if self.wired.endpoint.is_some() && self.radio.endpoint.is_some() {
            summary.push_str(" / ");
            summary.push_str(&self.radio.status());
        }
        summary
    }

    pub fn diagnostics(&self) -> String {
        let mut summary = format!(
            "PulseDrive  {}  ·  Windows / Rust\n",
            env!("CARGO_PKG_VERSION")
        );
        for (label, port) in [
            (Kind::Mouse.label(), &self.mouse),
            (Kind::Wired.label(), &self.wired),
            (Kind::Wired.label(), &self.radio),
        ] {
            if port.endpoint.is_some() || port.ambiguous {
                summary.push_str(&format!("\n{label}    {}", port.status()));
                if let (Some(_), Some(reason)) = (port.battery, port.battery_error) {
                    summary.push_str(&format!(" · {reason}"));
                }
            }
        }
        if self.endpoints.is_empty() {
            summary.push_str("\n当前没有已检测的设备接口");
        }
        for ep in &self.endpoints {
            summary.push_str(&format!(
                "\n{:04X}:{:04X}    {:04X}:{:04X}    输入 {} {:?}    输出 {} {:?}    Feature {} {:?}",
                ep.vid, ep.pid, ep.usage_page, ep.usage, ep.input_len, ep.input_ids,
                ep.output_len, ep.output_ids, ep.feature_len, ep.feature_ids
            ));
        }
        summary
    }

    pub fn scan(&self, root: &Path) -> Result<Self> {
        let endpoints = transport::enumerate()?;
        let probe = |kind: Kind| {
            let mut port = kind.select(&endpoints);
            if let Some(ep) = &port.endpoint {
                let reading = match Device::open(ep, root) {
                    Err(_) => Err("接口打开失败"),
                    Ok(mut io) => match kind {
                        Kind::Mouse => atk::battery(&mut io),
                        _ => aula::battery(&mut io),
                    }
                    .map_err(battery_error),
                };
                port.update_battery(self.port(kind), reading);
            }
            port
        };
        Ok(Self {
            mouse: probe(Kind::Mouse),
            wired: Kind::Wired.select(&endpoints),
            radio: probe(Kind::Radio),
            endpoints,
        })
    }
}

pub enum Job {
    Read,
    Mouse(Box<atk::Profile>),
    Switch(u8),
    Restore(atk::Backup),
    Board(aula::Board),
    Wireless(aula::WirelessSettings),
    Recover,
    WiredRecovery(Box<aula::WiredRecovery>),
    Music(music::Settings),
}

#[derive(Clone, Default)]
pub struct Baselines {
    pub mouse: Option<atk::Backup>,
    pub board: Option<aula::Board>,
    pub wireless: Option<aula::Wireless>,
}

pub enum Output {
    Scan(Devices),
    Mouse(atk::Backup),
    Board(aula::Board),
    Wireless(aula::Wireless),
    Stopped,
}

#[derive(Clone, Default)]
pub struct Playback {
    pub stop: Arc<AtomicBool>,
    pub meter: Arc<Mutex<music::Monitor>>,
}

impl Job {
    pub fn run(
        self,
        root: &Path,
        kind: Kind,
        ep: &Endpoint,
        base: &Baselines,
        playback: Playback,
    ) -> Result<Output> {
        let latest = kind.select(&transport::enumerate()?);
        ensure!(
            latest.endpoint.as_ref() == Some(ep),
            "设备接口已变化，请重新扫描"
        );
        let mut io = Device::open(ep, root)?;
        let dir = root.join("backups");
        let mouse = || base.mouse.as_ref().context("请先读取鼠标");
        Ok(match self {
            Self::Read => match kind {
                Kind::Mouse => Output::Mouse(atk::read(&mut io, root)?),
                Kind::Wired => Output::Board(aula::read(&mut io)?),
                Kind::Radio => Output::Wireless(aula::read_wireless(&mut io)?),
            },
            Self::Recover => match kind {
                Kind::Mouse => Output::Mouse(atk::recover(&mut io, root)?),
                Kind::Wired => anyhow::bail!("请核对键盘恢复记录"),
                Kind::Radio => Output::Wireless(aula::recover_wireless(&mut io, &dir)?),
            },
            Self::WiredRecovery(record) => Output::Board(record.run(&mut io, base.board.as_ref())?),
            Self::Mouse(draft) => Output::Mouse(atk::apply(&mut io, root, mouse()?, &draft)?),
            Self::Switch(index) => {
                Output::Mouse(atk::switch_profile(&mut io, root, mouse()?, index)?)
            }
            Self::Restore(saved) => Output::Mouse(atk::restore(&mut io, root, mouse()?, &saved)?),
            Self::Board(draft) => Output::Board(aula::apply(
                &mut io,
                &dir,
                base.board.as_ref().context("请先读取有线键盘")?,
                &draft,
            )?),
            Self::Wireless(draft) => Output::Wireless(aula::apply_wireless(
                &mut io,
                &dir,
                base.wireless.as_ref().context("请先读取接收器")?,
                &draft,
            )?),
            Self::Music(settings) => {
                music::play(&mut io, &dir, settings, &playback.stop, |value| {
                    if let Ok(mut meter) = playback.meter.lock() {
                        *meter = value;
                    }
                })?;
                Output::Stopped
            }
        })
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn wired_keyboard() -> Endpoint {
        Endpoint {
            path: "wired".into(),
            vid: 0x258a,
            pid: 0x010c,
            usage: 1,
            usage_page: 0xff00,
            feature_len: 520,
            feature_ids: vec![6],
            ..Default::default()
        }
    }

    #[test]
    fn summary_distinguishes_both_keyboard_links_and_stale_readings() {
        let mut devices = Devices::default();
        devices.wired.endpoint = Some(wired_keyboard());
        devices.radio.endpoint = Some(Endpoint {
            path: "radio".into(),
            pid: 0xfa09,
            ..Default::default()
        });
        assert_eq!(
            devices.summary("\n"),
            "R1 SE+  离线编辑\nF87 Pro  USB 有线 / 2.4 GHz · 电量未获取"
        );
        devices.radio.battery = Some((67, true));
        assert!(devices.summary(" · ").ends_with("67% · 充电中"));
        devices.wired = Port::default();
        let previous = devices.radio.clone();
        devices.radio.update_battery(&previous, Err("电量响应超时"));
        assert_eq!(
            devices.summary(" · "),
            "R1 SE+  离线编辑 · F87 Pro  2.4 GHz   67% · 上次读数"
        );
        assert!(devices
            .diagnostics()
            .contains("67% · 上次读数 · 电量响应超时"));
        devices.radio.endpoint.as_mut().unwrap().path = "another receiver".into();
        devices.radio.update_battery(&previous, Err("接口打开失败"));
        assert_eq!(devices.radio.status(), "2.4 GHz · 接口打开失败");
        devices.radio.update_battery(&previous, Ok((0, false)));
        assert_eq!(devices.radio.status(), "2.4 GHz   0%");
    }

    #[test]
    fn battery_diagnostics_distinguish_failures_without_exporting_paths() {
        use std::io::{Error, ErrorKind};
        let mut devices = Devices::default();
        let ep = Endpoint {
            path: "private mouse path".into(),
            pid: 0xf58e,
            ..Default::default()
        };
        devices.mouse.endpoint = Some(ep.clone());
        devices.endpoints.push(ep);
        for (stage, kind, expected) in [
            (ExchangeStage::Send, ErrorKind::TimedOut, "电量请求超时"),
            (ExchangeStage::Receive, ErrorKind::TimedOut, "电量响应超时"),
            (
                ExchangeStage::Send,
                ErrorKind::PermissionDenied,
                "电量请求失败",
            ),
            (
                ExchangeStage::Receive,
                ErrorKind::BrokenPipe,
                "电量接收失败",
            ),
        ] {
            let error = anyhow::Error::new(Error::new(kind, "private error"))
                .context(stage)
                .context("ATK 命令 04 通信失败");
            devices
                .mouse
                .update_battery(&Port::default(), Err(battery_error(error)));
            assert!(devices.summary("\n").contains(expected));
            let report = devices.diagnostics();
            assert!(report.contains(expected));
            assert!(!report.contains("private"));
        }
        assert_eq!(
            battery_error(anyhow::anyhow!("键盘电量无效")),
            "电量回包无效"
        );
    }

    #[test]
    fn ambiguous_keyboards_are_not_writable() {
        let ep = wired_keyboard();
        let port = Kind::Wired.select(&[ep.clone(), ep]);
        assert!(!port.writable());
        assert!(port.ambiguous);
    }

    #[test]
    fn mouse_selection_prefers_a_unique_wired_port_in_every_order() {
        let wired = Endpoint {
            path: "usb".into(),
            vid: 0x3554,
            pid: 0xf58f,
            usage: 2,
            usage_page: 0xff02,
            input_len: 17,
            output_len: 17,
            input_ids: vec![8],
            output_ids: vec![8],
            ..Default::default()
        };
        let receiver = Endpoint {
            path: "radio".into(),
            pid: 0xf58e,
            ..wired.clone()
        };
        let mut ports = [wired.clone(), receiver.clone(), receiver.clone()];
        for _ in 0..3 {
            let selected = Kind::Mouse.select(&ports);
            assert!(selected.writable());
            assert_eq!(selected.endpoint.as_ref(), Some(&wired));
            ports.rotate_left(1);
        }
        assert!(!Kind::Mouse
            .select(std::slice::from_ref(&receiver))
            .writable());
        assert!(
            Kind::Mouse
                .select(&[wired.clone(), receiver, wired.clone()])
                .ambiguous
        );
        let mut incomplete = wired;
        incomplete.output_ids.clear();
        assert!(!Kind::Mouse.select(&[incomplete]).writable());
    }
}
