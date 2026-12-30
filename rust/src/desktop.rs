use anyhow::{ensure, Context, Result};
use eframe::egui::{self, Color32, ViewportCommand};
use raw_window_handle::{HasWindowHandle, RawWindowHandle};
use serde::{Deserialize, Serialize};
use std::{fs, path::Path, time::Duration};
use tray_icon::{
    menu::{Menu, MenuEvent, MenuItem},
    Icon, MouseButton, MouseButtonState, TrayIcon, TrayIconBuilder, TrayIconEvent,
};
use windows_sys::Win32::{
    Foundation::HWND,
    UI::WindowsAndMessaging::{IsWindowVisible, KillTimer, PostMessageW, SetTimer, WM_PAINT},
};
use winreg::{
    enums::{HKEY_CURRENT_USER, KEY_SET_VALUE},
    RegKey,
};

pub fn icon() -> egui::IconData {
    let mut rgba = Vec::new();
    for y in 0..64i32 {
        for x in 0..64i32 {
            let corner = (x - 32).abs().saturating_sub(19).max(0).pow(2)
                + (y - 32).abs().saturating_sub(19).max(0).pow(2);
            let pixel = if corner > 169 {
                [0; 4]
            } else if (8..56).contains(&x)
                && (x - 8) % 7 < 4
                && (y - 32).abs() < [5, 10, 16, 23, 14, 8, 4][((x - 8) / 7) as usize]
            {
                [252, 252, 255, 255]
            } else {
                [25, 26, 30, 255]
            };
            rgba.extend(pixel);
        }
    }
    egui::IconData {
        rgba,
        width: 64,
        height: 64,
    }
}

pub fn animate() -> bool {
    use windows_sys::Win32::UI::WindowsAndMessaging::{
        SystemParametersInfoW, SPI_GETCLIENTAREAANIMATION,
    };
    let mut enabled = 0i32;
    unsafe {
        SystemParametersInfoW(
            SPI_GETCLIENTAREAANIMATION,
            0,
            std::ptr::addr_of_mut!(enabled).cast(),
            0,
        );
    }
    enabled != 0
}

pub struct Tray {
    pub icon: TrayIcon,
    pub window: NativeWindow,
}

#[derive(Clone, Copy)]
pub struct NativeWindow(isize);

pub fn run_native(
    mut options: eframe::NativeOptions,
    create: impl FnOnce(&eframe::CreationContext<'_>, NativeWindow) -> Result<Box<dyn eframe::App>>,
) -> Result<()> {
    // Imports use file dialogs. Skip winit's OLE drop target and its COM
    // initialization on the event-loop thread.
    options.viewport = options.viewport.with_drag_and_drop(false);
    let mut root = None;
    let result = eframe::run_native(
        "PulseDrive",
        options,
        Box::new(|cc| {
            let RawWindowHandle::Win32(handle) = cc.window_handle()?.as_raw() else {
                return Err("需要 Win32 窗口".into());
            };
            let window = NativeWindow(handle.hwnd.get());
            root = Some(window);
            Ok(create(cc, window)?)
        }),
    );
    if let Some(window) = root {
        window.finish_close()?;
    }
    result.map_err(|e| anyhow::anyhow!("桌面程序运行失败。{e}"))
}

impl NativeWindow {
    fn finish_close(self) -> Result<()> {
        use windows_sys::Win32::UI::WindowsAndMessaging::{
            DispatchMessageW, IsWindow, PeekMessageW, PM_REMOVE,
        };
        // winit posts a registered destruction message when its Window drops.
        // On Windows run_native may return before that message is dispatched.
        // Drain only registered messages for our root window before TLS teardown.
        let hwnd = self.0 as HWND;
        unsafe {
            let mut message = std::mem::zeroed();
            while IsWindow(hwnd) != 0
                && PeekMessageW(&mut message, hwnd, 0xc000, 0xffff, PM_REMOVE) != 0
            {
                DispatchMessageW(&message);
            }
            ensure!(IsWindow(hwnd) == 0, "主窗口未正常关闭");
        }
        Ok(())
    }

    pub fn hidden(self) -> bool {
        unsafe { IsWindowVisible(self.0 as HWND) == 0 }
    }

    // Windows can suppress winit's redraw requests for hidden windows. Post
    // a paint message to our own event loop so queued egui commands run.
    pub fn wake(self) {
        if self.hidden() {
            unsafe { PostMessageW(self.0 as HWND, WM_PAINT, 0, 0) };
        }
    }

    pub fn schedule_refresh(self, delay: Duration) {
        const REFRESH_TIMER: usize = 0x5044;
        unsafe extern "system" fn refresh(hwnd: HWND, _: u32, id: usize, _: u32) {
            unsafe { KillTimer(hwnd, id) };
            NativeWindow(hwnd as isize).wake();
        }
        let millis = delay.as_millis().clamp(1, u32::MAX as u128) as u32;
        unsafe { SetTimer(self.0 as HWND, REFRESH_TIMER, millis, Some(refresh)) };
    }

    fn action(self, ctx: &egui::Context, quit: bool) {
        tray_commands(ctx, quit);
        self.wake();
    }
}

fn tray_commands(ctx: &egui::Context, quit: bool) {
    ctx.send_viewport_cmd(ViewportCommand::Visible(true));
    ctx.send_viewport_cmd(ViewportCommand::Minimized(false));
    ctx.send_viewport_cmd(ViewportCommand::Focus);
    if quit {
        ctx.send_viewport_cmd(ViewportCommand::Close);
    }
}

pub fn tray(ctx: &egui::Context, window: NativeWindow) -> Result<Tray> {
    let menu = Menu::new();
    let open = MenuItem::new("打开 PulseDrive", true, None);
    let quit = MenuItem::new("退出", true, None);
    menu.append_items(&[&open, &quit])?;
    let icon = icon();
    let tray = TrayIconBuilder::new()
        .with_tooltip("PulseDrive")
        .with_menu(Box::new(menu))
        .with_menu_on_left_click(false)
        .with_icon(Icon::from_rgba(icon.rgba, icon.width, icon.height)?)
        .build()?;
    let quit_id = quit.id().clone();
    let app = ctx.clone();
    MenuEvent::set_event_handler(Some(move |event: MenuEvent| {
        window.action(&app, event.id == quit_id);
    }));
    let app = ctx.clone();
    TrayIconEvent::set_event_handler(Some(move |event| {
        if matches!(
            event,
            TrayIconEvent::Click {
                button: MouseButton::Left,
                button_state: MouseButtonState::Up,
                ..
            }
        ) {
            window.action(&app, false);
        }
    }));
    Ok(Tray { icon: tray, window })
}

#[cfg(test)]
#[test]
fn tray_open_and_quit_wake_the_window() {
    let ctx = egui::Context::default();
    for quit in [false, true] {
        tray_commands(&ctx, quit);
        let frame = ctx.run(Default::default(), |_| {});
        let commands = &frame.viewport_output[&egui::ViewportId::ROOT].commands;
        assert!(commands.starts_with(&[
            ViewportCommand::Visible(true),
            ViewportCommand::Minimized(false),
            ViewportCommand::Focus,
        ]));
        assert_eq!(commands.contains(&ViewportCommand::Close), quit);
    }
}

#[cfg(feature = "native-tray-test")]
pub fn native_tray_lifecycle() {
    use std::sync::mpsc;
    use std::time::Instant;
    use windows_sys::Win32::UI::WindowsAndMessaging::{ShowWindowAsync, SW_SHOW, WM_CLOSE};

    struct Check {
        app: crate::App,
        shown: Option<mpsc::Sender<(NativeWindow, egui::Context)>>,
        started: Instant,
        refresh: Option<mpsc::Sender<()>>,
    }

    impl eframe::App for Check {
        fn update(&mut self, ctx: &egui::Context, frame: &mut eframe::Frame) {
            self.app.update(ctx, frame);
            let window = self.app.tray.as_ref().unwrap().window;
            let Some(shown) = self.shown.take() else {
                // Exclude any extra paint requests from the initial window setup.
                if window.hidden() && self.started.elapsed() >= Duration::from_millis(300) {
                    if let Some(refresh) = self.refresh.take() {
                        let _ = refresh.send(());
                    }
                }
                return;
            };
            // eframe shows the native window only after the first paint.
            if window.hidden() {
                assert!(
                    self.started.elapsed() < Duration::from_secs(5),
                    "窗口未显示"
                );
                self.shown = Some(shown);
                ctx.request_repaint();
                return;
            }
            self.started = Instant::now();
            self.app.last_scan = self.started - Duration::from_millis(59_500);
            self.app.hide_to_tray(ctx);
            assert!(!self.app.failed, "{}", self.app.message);
            shown.send((window, ctx.clone())).unwrap();
        }
    }

    let options = eframe::NativeOptions::default();
    let (shown, ready) = mpsc::channel::<(NativeWindow, egui::Context)>();
    let (refresh, refreshed) = mpsc::channel();
    let (exit, closed) = mpsc::channel();
    let observer = std::thread::spawn(move || {
        // Exercise the icon callbacks without desktop input or HID access.
        let (window, ctx) = ready.recv().expect("窗口未显示");
        let hidden_refresh = refreshed.recv_timeout(Duration::from_secs(3)).is_ok();
        eprintln!("隐藏窗口定时刷新：{hidden_refresh}");
        window.action(&ctx, false);
        let deadline = Instant::now() + Duration::from_secs(3);
        while window.hidden() && Instant::now() < deadline {
            std::thread::sleep(Duration::from_millis(20));
        }
        let restored = !window.hidden();
        eprintln!("托盘唤回：{restored}");
        window.action(&ctx, true);
        drop(ctx);
        if closed.recv_timeout(Duration::from_secs(4)) == Err(mpsc::RecvTimeoutError::Timeout) {
            // Let a failed tray test leave the event loop even when hidden.
            unsafe {
                ShowWindowAsync(window.0 as HWND, SW_SHOW);
                PostMessageW(window.0 as HWND, WM_CLOSE, 0, 0);
            }
            panic!("托盘退出超时");
        }
        (hidden_refresh, restored)
    });
    let result = run_native(options, |cc, window| {
        let mut app = crate::App::test_window(&cc.egui_ctx);
        app.tray = Some(tray(&cc.egui_ctx, window)?);
        Ok(Box::new(Check {
            app,
            shown: Some(shown),
            started: Instant::now(),
            refresh: Some(refresh),
        }))
    });
    let _ = exit.send(());
    let observed = observer.join();
    result.unwrap();
    let (hidden_refresh, restored) = observed.unwrap();
    assert!(hidden_refresh, "隐藏后未按时刷新");
    assert!(restored, "托盘未唤回窗口");
    println!("native_tray_lifecycle ok");
}

const RUN: &str = r"Software\Microsoft\Windows\CurrentVersion\Run";

fn startup_command() -> Result<String> {
    Ok(format!(
        "\"{}\"",
        std::env::current_exe()?.to_str().context("路径无效")?
    ))
}

pub fn startup() -> Result<bool> {
    let run = RegKey::predef(HKEY_CURRENT_USER).open_subkey(RUN)?;
    match run.get_value::<String, _>("PulseDrive") {
        Ok(command) => Ok(command.eq_ignore_ascii_case(&startup_command()?)),
        Err(error) if error.kind() == std::io::ErrorKind::NotFound => Ok(false),
        Err(error) => Err(error.into()),
    }
}

pub fn set_startup(enabled: bool) -> Result<()> {
    let run = RegKey::predef(HKEY_CURRENT_USER).open_subkey_with_flags(RUN, KEY_SET_VALUE)?;
    if enabled {
        run.set_value("PulseDrive", &startup_command()?)?;
    } else {
        ensure!(startup()?, "启动项已变化，请刷新设置");
        run.delete_value("PulseDrive")?;
    }
    Ok(())
}

#[derive(Serialize, Deserialize)]
#[serde(rename_all = "PascalCase", default)]
pub struct Preferences {
    pub mode: String,
    pub light_base_color: Option<String>,
    pub dark_base_color: Option<String>,
    #[serde(skip)]
    pub refresh: bool,
}

impl Default for Preferences {
    fn default() -> Self {
        Self {
            mode: "light".into(),
            light_base_color: None,
            dark_base_color: None,
            refresh: true,
        }
    }
}

impl Preferences {
    pub fn load(root: &Path, offline: bool) -> Self {
        if offline {
            return Self::default();
        }
        let mut prefs: Self = fs::read(root.join("appearance.json"))
            .ok()
            .and_then(|bytes| serde_json::from_slice(&bytes).ok())
            .unwrap_or_default();
        prefs.refresh = !root.join("rust-refresh-disabled").exists();
        prefs
    }

    pub fn save(&self, root: &Path) -> Result<()> {
        fs::create_dir_all(root)?;
        let file = root.join("appearance.json");
        let tmp = root.join(format!("appearance-{}.tmp", std::process::id()));
        fs::write(&tmp, serde_json::to_vec(self)?)?;
        fs::rename(tmp, file)?;
        let flag = root.join("rust-refresh-disabled");
        if !self.refresh {
            fs::write(flag, [])?;
        } else if flag.try_exists()? {
            fs::remove_file(flag)?;
        }
        Ok(())
    }

    pub fn apply(&self, ctx: &egui::Context) {
        ctx.set_theme(match self.mode.as_str() {
            "system" => egui::ThemePreference::System,
            "dark" => egui::ThemePreference::Dark,
            _ => egui::ThemePreference::Light,
        });
        for dark in [true, false] {
            let theme = if dark {
                egui::Theme::Dark
            } else {
                egui::Theme::Light
            };
            let (background, surface, controls, hover, text, tint) = if dark {
                (
                    0x17181d,
                    0x222329,
                    0x303138,
                    0x41434a,
                    0xf5f6fa,
                    &self.dark_base_color,
                )
            } else {
                (
                    0xedeef3,
                    0xffffff,
                    0xf0f1f5,
                    0xe2e4ec,
                    0x191a20,
                    &self.light_base_color,
                )
            };
            let color =
                |rgb: u32| Color32::from_rgb((rgb >> 16) as u8, (rgb >> 8) as u8, rgb as u8);
            ctx.style_mut_of(theme, |style| {
                let v = &mut style.visuals;
                v.panel_fill = tint
                    .as_deref()
                    .and_then(|c| Color32::from_hex(c).ok())
                    .unwrap_or(color(background));
                v.window_fill = color(surface);
                v.extreme_bg_color = color(controls);
                v.faint_bg_color = color(controls);
                v.widgets.noninteractive.fg_stroke.color = color(text);
                v.widgets.noninteractive.bg_stroke.color = color(hover);
                for w in [
                    &mut v.widgets.inactive,
                    &mut v.widgets.hovered,
                    &mut v.widgets.active,
                    &mut v.widgets.open,
                ] {
                    w.fg_stroke.color = color(text);
                    w.corner_radius = 8.into();
                    w.bg_fill = color(hover);
                    w.weak_bg_fill = color(hover);
                    w.bg_stroke = egui::Stroke::NONE;
                }
                v.widgets.inactive.bg_fill = color(controls);
                v.widgets.inactive.weak_bg_fill = color(controls);
                v.selection.bg_fill = if dark {
                    color(0x484b5d)
                } else {
                    color(0xdce1f1)
                };
                v.selection.stroke.color = color(text);
                v.window_corner_radius = 16.into();
                style.spacing.item_spacing = egui::vec2(10., 9.);
                style.spacing.button_padding = egui::vec2(13., 7.);
                style.spacing.interact_size.y = 32.;
                style.spacing.combo_width = 120.;
                for font in style.text_styles.values_mut() {
                    font.size = 15.;
                }
                style
                    .text_styles
                    .get_mut(&egui::TextStyle::Heading)
                    .unwrap()
                    .size = 23.;
                style
                    .text_styles
                    .get_mut(&egui::TextStyle::Small)
                    .unwrap()
                    .size = 13.;
            });
        }
    }
}
