#![windows_subsystem = "windows"]

mod desktop;
mod devices;
mod ui;

use anyhow::{Context, Result};
use devices::{Baselines, Devices, Job, Kind, Output, Playback};
use eframe::egui::{self, ViewportCommand};
use pulsedrive::{atk, aula};
use std::{
    path::PathBuf,
    sync::{atomic::Ordering, mpsc},
    time::{Duration, Instant},
};

fn main() {
    #[cfg(feature = "native-tray-test")]
    if std::env::args_os().skip(1).eq(["--offline", "--test-tray"]) {
        desktop::native_tray_lifecycle();
        return;
    }
    if let Err(error) = start() {
        if std::env::args_os().any(|v| v == "--offline-preview") {
            eprintln!("{error:#}");
        } else {
            rfd::MessageDialog::new()
                .set_title("PulseDrive")
                .set_level(rfd::MessageLevel::Error)
                .set_description(format!("{error:#}"))
                .show();
        }
        std::process::exit(1);
    }
}

fn start() -> Result<()> {
    let root = PathBuf::from(std::env::var_os("LOCALAPPDATA").context("无法获取本地配置目录")?)
        .join("PulseDrive");
    let mut args = std::env::args_os().skip(1);
    let mut offline = false;
    let mut preview = None;
    while let Some(arg) = args.next() {
        if arg == "--offline" {
            offline = true;
        }
        if arg == "--offline-preview" {
            offline = true;
            let dir = PathBuf::from(args.next().context("请指定新建的离线截图目录")?);
            std::fs::create_dir(&dir)?;
            preview = Some(ui::Preview::new(dir));
        }
    }
    let options = eframe::NativeOptions {
        viewport: egui::ViewportBuilder::default()
            .with_inner_size([1120.0, 760.0])
            .with_min_inner_size([880.0, 630.0])
            .with_icon(desktop::icon())
            .with_active(preview.is_none()),
        centered: true,
        ..Default::default()
    };
    desktop::run_native(options, move |cc, window| {
        let mut app = App::create(&cc.egui_ctx, root, offline, preview)?;
        if !offline {
            app.tray = desktop::tray(&cc.egui_ctx, window).ok();
            app.scan(&cc.egui_ctx);
        }
        Ok(Box::new(app))
    })
}

impl App {
    fn create(
        ctx: &egui::Context,
        root: PathBuf,
        offline: bool,
        preview: Option<ui::Preview>,
    ) -> Result<Self> {
        let preferences = desktop::Preferences::load(&root, offline);
        ui::fonts(ctx);
        preferences.apply(ctx);
        Ok(App {
            screen: Screen::Home,
            title: String::new(),
            devices: Devices::default(),
            base: Baselines::default(),
            mouse: ui::Mouse::default(),
            keyboard: ui::Keyboard::default(),
            textures: ui::Artwork::load(ctx)?,
            root,
            preferences,
            offline,
            preview,
            tray: None,
            worker: None,
            music: None,
            confirm: None,
            library: None,
            recording: None,
            closing: false,
            failed: false,
            intro: (!offline && desktop::animate()).then(Instant::now),
            last_scan: Instant::now(),
            message: "离线模式 · 可编辑和保存本地档案".into(),
        })
    }

    #[cfg(test)]
    fn test_app() -> Self {
        Self::test_window(&egui::Context::default())
    }

    #[cfg(any(test, feature = "native-tray-test"))]
    fn test_window(ctx: &egui::Context) -> Self {
        use std::sync::atomic::AtomicUsize;
        static NEXT: AtomicUsize = AtomicUsize::new(0);
        let root = std::env::temp_dir().join(format!(
            "pulsedrive-ui-{}-{}-{}",
            std::process::id(),
            chrono::Utc::now().timestamp_nanos_opt().unwrap(),
            NEXT.fetch_add(1, Ordering::Relaxed)
        ));
        Self::create(ctx, root, true, None).unwrap()
    }
}

#[derive(Clone, Copy, PartialEq, Eq)]
enum Screen {
    Home,
    Editor(Kind),
    Settings,
}

struct App {
    root: PathBuf,
    screen: Screen,
    title: String,
    devices: Devices,
    base: Baselines,
    mouse: ui::Mouse,
    keyboard: ui::Keyboard,
    textures: ui::Artwork,
    offline: bool,
    preview: Option<ui::Preview>,
    intro: Option<Instant>,
    preferences: desktop::Preferences,
    tray: Option<desktop::Tray>,
    last_scan: Instant,
    worker: Option<mpsc::Receiver<Result<Output>>>,
    music: Option<Playback>,
    confirm: Option<(Kind, Job, String)>,
    library: Option<ui::Library>,
    recording: Option<ui::Recording>,
    closing: bool,
    message: String,
    failed: bool,
}

impl App {
    fn status(&mut self, text: impl Into<String>) {
        self.message = text.into();
        self.failed = false;
    }

    fn error(&mut self, error: impl std::fmt::Display) {
        self.message = format!("{error:#}");
        self.failed = true;
    }

    fn spawn(
        &mut self,
        ctx: &egui::Context,
        task: impl FnOnce() -> Result<Output> + Send + 'static,
    ) {
        if self.offline || self.worker.is_some() {
            return;
        }
        let (sender, receiver) = mpsc::channel();
        let ctx = ctx.clone();
        let window = self.tray.as_ref().map(|tray| tray.window);
        self.worker = Some(receiver);
        if let Err(error) = std::thread::Builder::new()
            .name("pulsedrive-device".into())
            .spawn(move || {
                let _ = sender.send(task());
                ctx.request_repaint();
                if let Some(window) = window {
                    window.wake();
                }
            })
        {
            self.worker = None;
            self.music = None;
            self.error(error);
        }
    }

    fn scan(&mut self, ctx: &egui::Context) {
        self.last_scan = Instant::now();
        let devices = self.devices.clone();
        let root = self.root.clone();
        self.status("正在检测 USB 设备和电量…");
        self.spawn(ctx, move || Ok(Output::Scan(devices.scan(&root)?)));
    }

    fn update_tray(&mut self, ctx: &egui::Context) -> bool {
        let Some(tray) = &self.tray else {
            return false;
        };
        let tooltip = format!("PulseDrive\n{}", self.devices.summary("\n"));
        if let Err(error) = tray.icon.set_tooltip(Some(tooltip)) {
            // Explorer may have restarted since the icon was registered.
            ctx.send_viewport_cmd(ViewportCommand::Visible(true));
            self.error(format!("系统托盘不可用，请重试。{error}"));
            return false;
        }
        true
    }

    fn hide_to_tray(&mut self, ctx: &egui::Context) {
        if self.update_tray(ctx) {
            if self.preferences.refresh {
                if let Some(tray) = &self.tray {
                    tray.window.schedule_refresh(self.refresh_delay());
                }
            }
            ctx.send_viewport_cmd(ViewportCommand::Visible(false));
        }
    }

    fn refresh_delay(&self) -> Duration {
        Duration::from_secs(60).saturating_sub(self.last_scan.elapsed())
    }

    fn run(&mut self, ctx: &egui::Context, kind: Kind, job: Job) {
        if self.offline || self.worker.is_some() {
            return;
        }
        let Some(ep) = self.devices.port(kind).endpoint.clone() else {
            self.error("请先连接设备并重新检测");
            return;
        };
        let playback = Playback::default();
        let message = match &job {
            Job::Read => "正在读取设备并核对配置…",
            Job::Music(_) => {
                self.music = Some(playback.clone());
                "正在备份配置并启动音乐律动…"
            }
            Job::Recover | Job::WiredRecovery(_) => "正在恢复中断事务并核对原配置…",
            _ => "正在核对基线、备份并写入设备，请保持连接…",
        };
        self.status(message);
        let root = self.root.clone();
        let base = self.base.clone();
        self.spawn(ctx, move || job.run(&root, kind, &ep, &base, playback));
    }

    fn stop(&mut self) {
        if let Some(player) = &self.music {
            player.stop.store(true, Ordering::Release);
            self.status("正在停止律动并验证板载配置…");
        }
    }

    fn poll(&mut self, ctx: &egui::Context) {
        let Some(worker) = &self.worker else { return };
        let output = match worker.try_recv() {
            Ok(value) => value,
            Err(mpsc::TryRecvError::Empty) => {
                ctx.request_repaint_after(Duration::from_millis(60));
                return;
            }
            Err(_) => Err(anyhow::anyhow!("设备线程意外退出，请检查恢复记录")),
        };
        self.worker = None;
        self.music = None;
        match output {
            Ok(Output::Scan(current)) => {
                if self.devices.mouse.endpoint != current.mouse.endpoint {
                    self.base.mouse = None;
                }
                if self.devices.wired.endpoint != current.wired.endpoint {
                    self.base.board = None;
                }
                if self.devices.radio.endpoint != current.radio.endpoint {
                    self.base.wireless = None;
                }
                self.devices = current;
                self.status(format!("检测完成  ·  {}", self.devices.summary("     ")));
                self.update_tray(ctx);
            }
            Ok(Output::Mouse(backup)) => {
                let result = backup.profile();
                self.base.mouse = Some(backup);
                match result {
                    Ok(draft) => {
                        self.mouse.draft = draft;
                        self.status("鼠标配置已完整读取并核对");
                    }
                    Err(error) => {
                        self.mouse.draft = atk::Profile::default();
                        self.error(error);
                    }
                }
            }
            Ok(Output::Board(board)) => {
                self.base.board = Some(board.clone());
                self.keyboard.set_board(board);
                self.status("键盘六个板载数据块已核对");
            }
            Ok(Output::Wireless(wireless)) => {
                self.keyboard.radio = wireless.settings();
                self.base.wireless = Some(wireless);
                self.status("无线键盘配置已回读");
            }
            Ok(Output::Stopped) => self.status("音乐律动已停止，板载配置核对一致"),
            Err(error) => {
                self.closing = false;
                self.error(error);
            }
        }
        if self.closing {
            ctx.send_viewport_cmd(ViewportCommand::Close);
        }
    }

    fn pending(&self, kind: Kind) -> bool {
        if self.offline {
            return false;
        }
        if kind == Kind::Mouse {
            return atk::pending(&self.root);
        }
        self.devices
            .port(kind)
            .endpoint
            .as_ref()
            .is_some_and(|ep| aula::pending(ep, &self.root.join("backups")))
    }
}

impl eframe::App for App {
    fn raw_input_hook(&mut self, _: &egui::Context, input: &mut egui::RawInput) {
        if self.preview.is_some() {
            // Capture the editor at rest even when the pointer is over a control.
            input.modifiers = egui::Modifiers::NONE;
            input
                .events
                .retain(|event| matches!(event, egui::Event::Screenshot { .. }));
        }
    }

    fn update(&mut self, ctx: &egui::Context, _: &mut eframe::Frame) {
        self.poll(ctx);
        if ctx.input(|i| i.viewport().close_requested()) && self.worker.is_some() {
            ctx.send_viewport_cmd(ViewportCommand::CancelClose);
            self.closing = true;
            self.stop();
        }
        if !self.offline
            && self.preferences.refresh
            && self.worker.is_none()
            && self.confirm.is_none()
            && self.library.is_none()
            && !self.closing
        {
            let remaining = self.refresh_delay();
            if remaining.is_zero() && !self.failed && self.recording.is_none() {
                self.scan(ctx);
            } else if !self.failed {
                let delay = remaining.max(Duration::from_secs(1));
                ctx.request_repaint_after(delay);
                if let Some(tray) = &self.tray {
                    if tray.window.hidden() {
                        tray.window.schedule_refresh(delay);
                    }
                }
            }
        }
        self.draw(ctx);
        self.update_title(ctx);
        if let Some(mut preview) = self.preview.take() {
            preview.step(self, ctx);
            self.preview = Some(preview);
        }
    }
}
