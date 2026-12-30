mod keyboard;
mod library;
mod mouse;
mod recording;
#[cfg(test)]
mod tests;

pub use keyboard::Keyboard;
use library::Category;
pub use library::Library;
pub use mouse::Mouse;
pub use recording::Recording;

use crate::{desktop, App, Job, Kind, Screen};
use anyhow::{ensure, Context as _, Result};
use eframe::egui::*;
use pulsedrive::{atk, aula};
use std::{
    path::{Path, PathBuf},
    time::{Duration, Instant},
};

const MOUSE_TABS: &[&str] = &[
    "DPI 设置",
    "按键映射",
    "性能参数",
    "指示灯",
    "宏编辑",
    "配置与恢复",
];
const KEYBOARD_TABS: &[&str] = &[
    "按键指派",
    "灯光设置",
    "逐键颜色",
    "宏编辑",
    "音乐律动",
    "配置与恢复",
];

pub fn fonts(ctx: &Context) {
    let mut fonts = FontDefinitions::default();
    let dir = PathBuf::from(std::env::var_os("WINDIR").unwrap_or_else(|| "C:\\Windows".into()))
        .join("Fonts");
    for file in ["msyh.ttc", "simhei.ttf", "simsun.ttc", "msjh.ttc"] {
        if let Ok(data) = std::fs::read(dir.join(file)) {
            fonts
                .font_data
                .insert("chinese".into(), FontData::from_owned(data).into());
            for family in fonts.families.values_mut() {
                family.push("chinese".into());
            }
            break;
        }
    }
    ctx.set_fonts(fonts);
}

pub struct Artwork {
    black: TextureHandle,
    white: TextureHandle,
    keyboard: TextureHandle,
}

impl Artwork {
    pub fn load(ctx: &Context) -> Result<Self> {
        let decode = |name: &str, bytes: &[u8]| -> Result<TextureHandle> {
            let image = image::load_from_memory(bytes)?.into_rgba8();
            let size = [image.width() as usize, image.height() as usize];
            let pixels = ColorImage::from_rgba_unmultiplied(size, &image);
            Ok(ctx.load_texture(name, pixels, TextureOptions::LINEAR))
        };
        Ok(Self {
            black: decode("black", include_bytes!("../../assets/r1-black.png"))?,
            white: decode("white", include_bytes!("../../assets/r1-white.png"))?,
            keyboard: decode("keyboard", include_bytes!("../../assets/keyimg-wired.png"))?,
        })
    }
    fn mouse(&self, ui: &Ui) -> &TextureHandle {
        if ui.visuals().dark_mode {
            &self.white
        } else {
            &self.black
        }
    }
}

fn file(root: &Path, folder: &str, ext: &str, name: &str) -> Option<PathBuf> {
    let dir = root.join(folder);
    let mut dialog = rfd::FileDialog::new().add_filter(format!("PulseDrive · {ext}"), &[ext]);
    if dir.is_dir() {
        dialog = dialog.set_directory(dir);
    }
    if name.is_empty() {
        return dialog.pick_file();
    }
    let safe: String = name
        .chars()
        .map(|v| {
            if r#"\/:*?"<>|"#.contains(v) || v.is_control() {
                '_'
            } else {
                v
            }
        })
        .collect();
    let path = dialog.set_file_name(format!("{safe}.{ext}")).save_file()?;
    // Never replace a different file from the one approved in the save dialog.
    if path
        .extension()
        .is_some_and(|v| v.eq_ignore_ascii_case(ext))
    {
        Some(path)
    } else {
        None
    }
}

fn surface(ui: &Ui) -> Frame {
    Frame::new()
        .inner_margin(22)
        .corner_radius(18)
        .fill(ui.visuals().window_fill)
}

fn action(ui: &mut Ui, title: &str, enabled: bool) -> Response {
    let fg = ui.visuals().window_fill;
    ui.add_enabled(
        enabled,
        Button::new(RichText::new(title).color(fg).strong())
            .fill(ui.visuals().text_color())
            .min_size(vec2(102., 36.))
            .corner_radius(10),
    )
}

fn pulse(ui: &Ui, center: Pos2, scale: f32, progress: f32) {
    for (i, height) in [16., 32., 54., 76., 44., 26., 12.].into_iter().enumerate() {
        let phase = (progress * 3. - i as f32 * 0.16).clamp(0., 1.);
        let h = height * (0.14 + 0.86 * (1. - (1. - phase).powi(3)));
        let rect = Rect::from_center_size(
            center + vec2((i as f32 - 3.) * 14. * scale, 0.),
            vec2(8., h) * scale,
        );
        ui.painter()
            .rect_filled(rect, (4. * scale) as u8, ui.visuals().text_color());
    }
}

fn header(ui: &mut Ui, title: &str) {
    ui.label(RichText::new(title).size(22.).strong());
    ui.add_space(4.);
}

fn choice<T: Copy + PartialEq>(
    ui: &mut Ui,
    id: impl std::hash::Hash,
    value: &mut T,
    options: &[(T, &str)],
) -> bool {
    let before = *value;
    let label = options
        .iter()
        .find(|(v, _)| *v == before)
        .map_or("保留原值", |(_, s)| *s);
    ComboBox::from_id_salt(id)
        .selected_text(label)
        .show_ui(ui, |ui| {
            for &(v, s) in options {
                ui.selectable_value(value, v, s);
            }
        });
    *value != before
}

fn home_tile(
    ui: &mut Ui,
    rect: Rect,
    image: &TextureHandle,
    kind: Kind,
    status: &str,
    live: bool,
) -> bool {
    let response = ui
        .interact(rect, ui.id().with(kind.label()), Sense::click())
        .on_hover_cursor(CursorIcon::PointingHand);
    let hovered = response.hovered() || response.has_focus();
    let t = ui.ctx().animate_bool_with_time(response.id, hovered, 0.16);
    let panel = rect.translate(vec2(0., -5. * t));
    let painter = ui.painter();
    let text = ui.visuals().text_color();
    painter.rect_filled(
        panel.translate(vec2(0., 4.)),
        24,
        Color32::from_black_alpha((5. + t * 9.) as u8),
    );
    painter.rect_filled(panel, 24, ui.visuals().window_fill);
    if hovered {
        painter.rect_stroke(
            panel,
            24,
            Stroke::new(1.0_f32, text.gamma_multiply(0.35)),
            StrokeKind::Inside,
        );
    }
    let cover = Rect::from_min_max(panel.min + vec2(26., 26.), panel.max - vec2(26., 108.));
    let scale = (cover.width() / image.size_vec2().x).min(cover.height() / image.size_vec2().y);
    let target = Rect::from_center_size(
        cover.center(),
        image.size_vec2() * scale * (0.86 + 0.04 * t),
    );
    painter.image(
        image.id(),
        target,
        Rect::from_min_max(Pos2::ZERO, pos2(1., 1.)),
        Color32::WHITE,
    );
    let name = if kind == Kind::Mouse {
        Kind::Mouse.label()
    } else {
        Kind::Wired.label()
    };
    let left = panel.left() + 26.;
    let bottom = panel.bottom();
    painter.text(
        pos2(left, bottom - 72.),
        Align2::LEFT_CENTER,
        name,
        FontId::proportional(21.),
        text,
    );
    let dim = ui.visuals().weak_text_color();
    painter.circle_filled(
        pos2(left + 4., bottom - 37.),
        4.,
        if live {
            Color32::from_rgb(38, 178, 119)
        } else {
            dim.gamma_multiply(0.5)
        },
    );
    painter.text(
        pos2(left + 16., bottom - 37.),
        Align2::LEFT_CENTER,
        status,
        FontId::proportional(14.),
        dim,
    );
    let end = pos2(panel.right() - 30., bottom - 66.);
    painter.circle_filled(end, 17., ui.visuals().faint_bg_color);
    painter.arrow(
        end - vec2(7., 0.),
        vec2(14., 0.),
        Stroke::new(1.6_f32, text),
    );
    response.clicked()
}

impl App {
    pub(super) fn update_title(&mut self, ctx: &Context) {
        let page = if self.recording.is_some() {
            "正在录制窗口按键".into()
        } else if let Some(library) = &self.library {
            library.title().into()
        } else {
            match self.screen {
                Screen::Home if !self.offline && self.worker.is_none() && !self.failed => {
                    format!("设备中心 · {}", self.devices.summary(" · "))
                }
                Screen::Home => "设备中心".into(),
                Screen::Settings => "应用设置".into(),
                Screen::Editor(Kind::Mouse) => format!("R1 SE+ · {}", MOUSE_TABS[self.mouse.tab]),
                Screen::Editor(Kind::Wired) => {
                    format!("F87 Pro · {}", KEYBOARD_TABS[self.keyboard.tab])
                }
                Screen::Editor(Kind::Radio) => Kind::Radio.label().into(),
            }
        };
        let mode = if self.offline {
            "（离线）"
        } else if self.tray.is_none() {
            "（托盘不可用）"
        } else {
            ""
        };
        let title = format!("{page} — PulseDrive{mode}");
        if self.title != title {
            ctx.send_viewport_cmd(ViewportCommand::Title(title.clone()));
            self.title = title;
        }
    }

    pub fn draw(&mut self, ctx: &Context) {
        if let Some(start) = self.intro {
            let elapsed = start.elapsed().as_secs_f32();
            if elapsed < 0.96 && !ctx.input(|i| i.pointer.any_click() || i.key_pressed(Key::Escape))
            {
                CentralPanel::default().show(ctx, |ui| {
                    let center = ui.max_rect().center();
                    pulse(ui, center - vec2(0., 36.), 1., elapsed);
                    ui.painter().text(
                        center + vec2(0., 46.),
                        Align2::CENTER_CENTER,
                        "PulseDrive",
                        FontId::proportional(36.),
                        ui.visuals().text_color(),
                    );
                });
                ctx.request_repaint();
                return;
            }
            self.intro = None;
        }
        let busy = self.worker.is_some();
        let was_recording = self.recording.is_some();
        TopBottomPanel::top("top")
            .show_separator_line(false)
            .exact_height(74.)
            .show(ctx, |ui| {
                ui.horizontal_centered(|ui| {
                    ui.add_space(18.);
                    let (rect, _) = ui.allocate_exact_size(vec2(36., 30.), Sense::hover());
                    pulse(ui, rect.center(), 0.38, 1.);
                    if ui
                        .add(
                            Button::new(RichText::new("PulseDrive").size(22.).strong())
                                .frame(false),
                        )
                        .clicked()
                        && self.recording.is_none()
                    {
                        self.screen = Screen::Home;
                    }
                    ui.add_space(10.);
                    ui.add_enabled_ui(self.recording.is_none(), |ui| {
                        if ui
                            .selectable_label(self.screen == Screen::Home, "设备中心")
                            .clicked()
                        {
                            self.screen = Screen::Home;
                        }
                        if ui
                            .selectable_label(self.screen == Screen::Settings, "应用设置")
                            .clicked()
                        {
                            self.screen = Screen::Settings;
                        }
                    });
                    ui.with_layout(Layout::right_to_left(Align::Center), |ui| {
                        ui.add_space(18.);
                        let dark = ui.visuals().dark_mode;
                        if ui.button(if dark { "浅色" } else { "深色" }).clicked() {
                            self.preferences.mode = if dark { "light" } else { "dark" }.into();
                            self.update_preferences(ctx);
                        }
                        if !self.offline
                            && ui
                                .add_enabled(
                                    !busy && self.recording.is_none(),
                                    Button::new("重新检测"),
                                )
                                .clicked()
                        {
                            self.scan(ctx);
                        }
                        if self.tray.is_some() && ui.button("收至托盘").clicked() {
                            self.hide_to_tray(ctx);
                        }
                    });
                });
            });
        TopBottomPanel::bottom("status")
            .show_separator_line(false)
            .min_height(54.)
            .show(ctx, |ui| {
                ui.add_space(8.);
                ui.horizontal(|ui| {
                    ui.add_space(22.);
                    if let Some(player) = &self.music {
                        if ui
                            .add_enabled(
                                !player.stop.load(std::sync::atomic::Ordering::Acquire),
                                Button::new("停止律动"),
                            )
                            .clicked()
                        {
                            self.stop();
                        }
                    }
                    if busy {
                        ui.spinner();
                    }
                    let color = if self.failed {
                        ui.visuals().error_fg_color
                    } else {
                        ui.visuals().weak_text_color()
                    };
                    ui.add(
                        Label::new(RichText::new(&self.message).color(color).size(14.)).truncate(),
                    )
                    .on_hover_text(&self.message);
                });
            });
        CentralPanel::default()
            .frame(
                Frame::new()
                    .fill(ctx.style().visuals.panel_fill)
                    .inner_margin(Margin::symmetric(30, 6)),
            )
            .show(ctx, |ui| match self.screen {
                Screen::Home => self.home(ui),
                Screen::Editor(kind) => self.editor(ui, kind),
                Screen::Settings => self.settings(ui),
            });
        // Enter or Space may have just activated the Record button. Those
        // events belong to the editor, even if the release arrives later.
        if was_recording {
            self.recorder(ctx);
        } else if self.recording.is_some() {
            ctx.request_repaint();
        }
        if let Some(mut library) = self.library.take() {
            if library.show(self, ctx) {
                self.library = Some(library);
            }
        }
        if let Some((kind, job, detail)) = self.confirm.take() {
            let mut proceed = false;
            let mut cancel = false;
            let response = Modal::new(Id::new("confirm")).show(ctx, |ui| {
                ui.set_width(410.);
                header(ui, kind.label());
                ui.label(&detail);
                ui.add_space(12.);
                ui.horizontal(|ui| {
                    cancel = ui.button("取消").clicked();
                    proceed = action(ui, "确认继续", true).clicked();
                });
            });
            if proceed {
                self.run(ctx, kind, job);
            } else if !cancel && !response.should_close() {
                self.confirm = Some((kind, job, detail));
            }
        }
    }

    fn home(&mut self, ui: &mut Ui) {
        let area = ui.max_rect();
        let width = (area.width() - 34.).min(1280.);
        let height = (area.height() * 0.78).clamp(340., 540.);
        let row = Rect::from_center_size(area.center(), vec2(width, height));
        let left = Rect::from_min_size(row.min, vec2((width * 0.33).max(260.), height));
        let right = Rect::from_min_max(pos2(left.right() + 20., row.top()), row.max);
        let mouse = &self.devices.mouse;
        if home_tile(
            ui,
            left,
            self.textures.mouse(ui),
            Kind::Mouse,
            &mouse.status(),
            mouse.endpoint.is_some(),
        ) {
            self.screen = Screen::Editor(Kind::Mouse);
        }
        let kind = self.devices.keyboard();
        let keyboard = self.devices.port(kind);
        if home_tile(
            ui,
            right,
            &self.textures.keyboard,
            kind,
            &keyboard.status(),
            keyboard.endpoint.is_some(),
        ) {
            self.screen = Screen::Editor(kind);
        }
    }

    fn editor(&mut self, ui: &mut Ui, kind: Kind) {
        let port = self.devices.port(kind);
        let connected = port.endpoint.is_some();
        let can_write = port.writable();
        let status = port.status();
        let pending = self.pending(kind);
        let idle = self.worker.is_none() && self.recording.is_none();
        let ready = match kind {
            Kind::Mouse => self.base.mouse.is_some(),
            Kind::Wired => self.base.board.is_some(),
            Kind::Radio => self.base.wireless.is_some(),
        };
        ui.horizontal(|ui| {
            ui.label(RichText::new(kind.label()).size(22.).strong());
            ui.weak(status);
            ui.with_layout(Layout::right_to_left(Align::Center), |ui| {
                if pending {
                    if action(ui, "恢复中断事务", idle && can_write).clicked() {
                        if let Err(error) = self.prepare_recovery(kind) {
                            self.error(error);
                        }
                    }
                } else if action(ui, "应用到设备", idle && can_write && ready)
                    .on_disabled_hover_text("连接支持的设备，读取配置后再应用")
                    .clicked()
                {
                    if let Err(error) = self.prepare_write(kind) {
                        self.error(error);
                    }
                }
                if ui
                    .add_enabled(idle && connected, Button::new("读取配置"))
                    .clicked()
                {
                    self.confirm = Some((
                        kind,
                        Job::Read,
                        "读取设备当前配置并替换编辑区的草稿。请先保存需要保留的编辑。".into(),
                    ));
                }
            });
        });
        ui.add_space(7.);
        ui.horizontal_top(|ui| {
            ui.allocate_ui_with_layout(
                vec2(152., ui.available_height()),
                Layout::top_down(Align::Min),
                |ui| {
                    ui.add_enabled_ui(self.recording.is_none(), |ui| {
                        let (tabs, selected) = if kind == Kind::Mouse {
                            (MOUSE_TABS, &mut self.mouse.tab)
                        } else {
                            (KEYBOARD_TABS, &mut self.keyboard.tab)
                        };
                        for (i, &title) in tabs.iter().enumerate() {
                            let active = kind != Kind::Radio && *selected == i;
                            if ui
                                .add_sized(
                                    [144., 40.],
                                    Button::new(title).selected(active).frame(active),
                                )
                                .clicked()
                            {
                                *selected = i;
                                if kind == Kind::Radio {
                                    self.screen = Screen::Editor(Kind::Wired);
                                }
                            }
                        }
                        if kind != Kind::Mouse {
                            ui.separator();
                            if ui
                                .add_sized(
                                    [144., 40.],
                                    Button::new("2.4 GHz 设置").selected(kind == Kind::Radio),
                                )
                                .clicked()
                            {
                                self.screen = Screen::Editor(Kind::Radio);
                            }
                        }
                        ui.add_space(4.);
                        ui.small(if ready {
                            "已载入设备基线"
                        } else {
                            "本地草稿"
                        });
                    });
                },
            );
            // Scroll areas inherit the layout of their parent. Start a new
            // column here so editor controls flow down beside the sidebar.
            ui.vertical(|ui| {
                surface(ui).show(ui, |ui| {
                    ui.set_width(ui.available_width());
                    ui.set_min_height(ui.available_height());
                    ScrollArea::vertical()
                        .id_salt(("editor", kind.label(), self.mouse.tab, self.keyboard.tab))
                        .auto_shrink([false, false])
                        .show(ui, |ui| {
                            ui.add_enabled_ui(
                                self.worker.is_none()
                                    || self.music.is_some()
                                        && kind == Kind::Wired
                                        && self.keyboard.tab == 4,
                                |ui| {
                                    let result = match kind {
                                        Kind::Mouse => self.mouse_editor(ui, can_write && !pending),
                                        Kind::Wired => {
                                            self.keyboard_editor(ui, can_write && !pending)
                                        }
                                        Kind::Radio => self.wireless_editor(ui),
                                    };
                                    if let Err(error) = result {
                                        self.error(error);
                                    }
                                },
                            );
                        });
                })
            });
        });
    }

    fn prepare_recovery(&mut self, kind: Kind) -> Result<()> {
        let (job, detail) = if kind == Kind::Wired {
            let ep = self
                .devices
                .wired
                .endpoint
                .as_ref()
                .context("请连接有线键盘")?;
            let record = aula::WiredRecovery::open(ep, &self.root.join("backups"))?;
            let message = record.description(self.base.board.as_ref())?;
            (Job::WiredRecovery(Box::new(record)), message)
        } else {
            (
                Job::Recover,
                "从已保存的事务日志恢复该接口的原始状态，并执行完整回读。".into(),
            )
        };
        self.confirm = Some((kind, job, detail));
        Ok(())
    }

    fn prepare_write(&mut self, kind: Kind) -> Result<()> {
        let (job, detail) = match kind {
            Kind::Mouse => {
                let count = self
                    .base
                    .mouse
                    .as_ref()
                    .context("请先读取鼠标")?
                    .changed_blocks(&self.mouse.draft)?;
                ensure!(count > 0, "鼠标配置没有变化");
                (
                    Job::Mouse(Box::new(self.mouse.draft.clone())),
                    format!("将更新鼠标的 {count} 个数据块。"),
                )
            }
            Kind::Wired => {
                let changes = self
                    .base
                    .board
                    .as_ref()
                    .context("请先读取键盘")?
                    .changes(&self.keyboard.board)?;
                ensure!(!changes.is_empty(), "键盘配置没有变化");
                (
                    Job::Board(self.keyboard.board.clone()),
                    format!("将更新{}。", changes.join("、")),
                )
            }
            Kind::Radio => {
                let base = self.base.wireless.as_ref().context("请先读取无线设置")?;
                ensure!(base.has_changes(&self.keyboard.radio)?, "无线设置没有变化");
                (
                    Job::Wireless(self.keyboard.radio.clone()),
                    "将更新无线灯效和性能设置。".into(),
                )
            }
        };
        self.confirm = Some((
            kind,
            job,
            format!("{detail}写入前自动备份，完成后回读核对。操作期间请保持连接。"),
        ));
        Ok(())
    }

    fn update_preferences(&mut self, ctx: &Context) {
        self.preferences.apply(ctx);
        if !self.offline {
            if let Err(error) = self.preferences.save(&self.root) {
                self.error(error);
            }
        }
    }

    fn settings(&mut self, ui: &mut Ui) {
        ScrollArea::vertical().show(ui, |ui| {
            surface(ui).show(ui, |ui| {
                ui.set_width(ui.available_width());
                header(ui, "应用设置");
                let mut changed = false;
                ui.horizontal(|ui| {
                    ui.label("外观");
                    for (key, text) in [("system", "跟随系统"), ("light", "浅色"), ("dark", "深色")]
                    {
                        changed |= ui
                            .selectable_value(&mut self.preferences.mode, key.into(), text)
                            .changed();
                    }
                });
                ui.horizontal(|ui| {
                    ui.label("背景色");
                    let mut color = ui.visuals().panel_fill;
                    let tint = if ui.visuals().dark_mode {
                        &mut self.preferences.dark_base_color
                    } else {
                        &mut self.preferences.light_base_color
                    };
                    if ui.color_edit_button_srgba(&mut color).changed() {
                        *tint = Some(format!(
                            "#{:02X}{:02X}{:02X}",
                            color.r(),
                            color.g(),
                            color.b()
                        ));
                        changed = true;
                    }
                    if ui.button("恢复默认色").clicked() {
                        *tint = None;
                        changed = true;
                    }
                });
                if !self.offline {
                    changed |= ui
                        .checkbox(&mut self.preferences.refresh, "每分钟自动刷新托盘电量")
                        .changed();
                    if let Ok(mut enabled) = desktop::startup() {
                        if ui
                            .checkbox(&mut enabled, "登录时启动当前 PulseDrive")
                            .changed()
                        {
                            if let Err(error) = desktop::set_startup(enabled) {
                                self.error(error);
                            }
                        }
                    }
                }
                if changed {
                    self.update_preferences(ui.ctx());
                }
                ui.separator();
                header(ui, "设备诊断");
                let summary = self.devices.diagnostics();
                ui.label(&summary);
                if ui.button("导出诊断摘要").clicked() {
                    if let Some(path) = file(&self.root, "", "txt", "PulseDrive-diagnostics") {
                        match std::fs::write(path, summary) {
                            Ok(_) => self.status("已导出设备诊断摘要"),
                            Err(e) => self.error(e),
                        }
                    }
                }
            });
        });
    }
}

// The preview follows the native renderer, with device, tray and audio I/O disabled.
pub struct Preview {
    dir: PathBuf,
    page: usize,
    frames: u32,
}
impl Preview {
    pub fn new(dir: PathBuf) -> Self {
        Self {
            dir,
            page: 0,
            frames: 0,
        }
    }
    pub fn step(&mut self, app: &mut App, ctx: &Context) {
        self.frames += 1;
        ctx.request_repaint();
        if self.frames == 4 {
            ctx.send_viewport_cmd(ViewportCommand::Screenshot(Default::default()));
        }
        let capture = ctx.input(|i| {
            i.events.iter().find_map(|e| match e {
                Event::Screenshot { image, .. } => Some(image.clone()),
                _ => None,
            })
        });
        if let Some(image) = capture {
            let pixels: Vec<u8> = image.pixels.iter().flat_map(|c| c.to_array()).collect();
            let path = self.dir.join(format!("{:02}.png", self.page));
            if image::save_buffer(
                path,
                &pixels,
                image.width() as u32,
                image.height() as u32,
                image::ColorType::Rgba8,
            )
            .is_err()
            {
                std::process::exit(2);
            }
            self.frames = 0;
            self.page += 1;
            match self.page {
                1..=6 => {
                    app.screen = Screen::Editor(Kind::Mouse);
                    app.mouse.tab = self.page - 1;
                }
                7..=12 => {
                    app.screen = Screen::Editor(Kind::Wired);
                    app.keyboard.tab = self.page - 7;
                }
                13 => app.screen = Screen::Editor(Kind::Radio),
                14 => app.screen = Screen::Settings,
                15 => {
                    app.screen = Screen::Home;
                    app.preferences.mode = "dark".into();
                    app.update_preferences(ctx);
                }
                _ => ctx.send_viewport_cmd(ViewportCommand::Close),
            }
        }
    }
}
