use super::*;
use pulsedrive::music;

pub struct Keyboard {
    pub tab: usize,
    pub board: aula::Board,
    pub(super) assignments: aula::Assignments,
    pub radio: aula::WirelessSettings,
    pub(super) radio_name: String,
    selected: usize,
    layer: bool,
    action: String,
    palette: usize,
    paint: [u8; 3],
    pub(super) sequence: aula::Macro,
    music: music::Settings,
}

impl Default for Keyboard {
    fn default() -> Self {
        Self {
            tab: 0,
            board: aula::Board::demo(),
            radio: Default::default(),
            radio_name: "F87 Pro".into(),
            selected: 49,
            layer: false,
            action: "LCtrl+C".into(),
            palette: 0,
            paint: [68, 149, 255],
            assignments: Default::default(),
            sequence: Default::default(),
            music: Default::default(),
        }
    }
}

fn sleep_name(value: u8) -> String {
    if value == 0 {
        "关闭休眠".into()
    } else {
        format!("{} 分钟", f32::from(value) * 0.5)
    }
}

fn color_editor(ui: &mut Ui, rgb: &mut [u8; 3]) -> bool {
    let old = *rgb;
    ui.horizontal(|ui| {
        ui.color_edit_button_srgb(rgb);
        for (label, channel) in ["R", "G", "B"].into_iter().zip(rgb.iter_mut()) {
            ui.add(
                DragValue::new(channel)
                    .prefix(format!("{label} "))
                    .range(0..=255),
            );
        }
        ui.monospace(format!("#{}", hex::encode_upper(*rgb)));
    });
    old != *rgb
}

impl Keyboard {
    pub fn set_board(&mut self, board: aula::Board) {
        self.assignments = aula::Assignments::from_board(&board);
        self.board = board;
    }

    fn bind(&mut self) -> Result<()> {
        let mut draft = self.assignments.clone();
        draft.set(
            self.layer,
            self.selected,
            &format!("Macro:{}", self.sequence.name),
        )?;
        self.board
            .bind_macro(self.layer, self.selected, &self.sequence)?;
        self.assignments = draft;
        Ok(())
    }

    fn layout(&mut self, ui: &mut Ui, image: &TextureHandle, paint: bool) {
        let width = ui.available_width().min(890.);
        let scale = width / 618.;
        let (rect, _) =
            ui.allocate_exact_size(vec2(ui.available_width(), 237. * scale), Sense::hover());
        let frame = Rect::from_center_size(rect.center(), vec2(width, 237. * scale));
        ui.painter().image(
            image.id(),
            frame,
            Rect::from_min_max(Pos2::ZERO, pos2(1., 1.)),
            Color32::WHITE,
        );
        for (i, key) in aula::KEYS.iter().enumerate() {
            let position = |x: u16, y: u16| frame.min + vec2(f32::from(x), f32::from(y)) * scale;
            let area =
                Rect::from_min_max(position(key.left, key.top), position(key.right, key.bottom));
            let response = ui
                .interact(area.expand(1.), ui.id().with(("layout", i)), Sense::click())
                .on_hover_cursor(CursorIcon::PointingHand)
                .on_hover_text(format!(
                    "{}    {}",
                    key.label,
                    self.board.assignment(self.layer, i)
                ));
            if response.clicked() {
                self.selected = i;
            }
            if paint {
                let [r, g, b] = self.board.color(i);
                ui.painter().rect_filled(
                    area.shrink(1.),
                    3,
                    Color32::from_rgba_unmultiplied(r, g, b, 120),
                );
            }
            if response.hovered() || i == self.selected {
                let accent = Color32::from_rgb(45, 139, 255);
                ui.painter().rect_stroke(
                    area.expand(1.),
                    4,
                    Stroke::new(2.5_f32, accent),
                    StrokeKind::Outside,
                );
            }
        }
        ui.add_space(5.);
    }

    fn keys(&mut self, ui: &mut Ui, image: &TextureHandle) -> Result<()> {
        ui.horizontal(|ui| {
            ui.label(RichText::new("按键指派").size(22.).strong());
            ui.selectable_value(&mut self.layer, false, "KEY");
            ui.selectable_value(&mut self.layer, true, "FN1");
        });
        self.layout(ui, image, false);
        let key = aula::KEYS[self.selected];
        ui.label(format!(
            "{}    板载草稿    {}      本地方案    {}",
            key.label,
            self.board.assignment(self.layer, self.selected),
            self.assignments
                .description(self.layer, self.selected)
                .unwrap_or_default()
        ));
        if !key.writable() {
            ui.weak("该键位受保护，请选择其它键位。");
            return Ok(());
        }
        ui.horizontal_wrapped(|ui| {
            ComboBox::from_id_salt("assignments")
                .selected_text("选择预设动作")
                .width(155.)
                .show_ui(ui, |ui| {
                    for &item in aula::ACTIONS {
                        ui.selectable_value(&mut self.action, item.into(), item);
                    }
                });
            ui.add(
                TextEdit::singleline(&mut self.action)
                    .desired_width(170.)
                    .hint_text("LCtrl+C"),
            );
            if action(ui, "更新草稿", true).clicked() {
                let mut draft = self.assignments.clone();
                draft.set(self.layer, self.selected, &self.action)?;
                self.board.assign(self.layer, self.selected, &self.action)?;
                self.assignments = draft;
            }
            if ui.button("仅存入方案").clicked() {
                self.assignments
                    .set(self.layer, self.selected, &self.action)?;
            }
            if ui.button("绑定当前宏").clicked() {
                self.bind()?;
            }
            Ok::<_, anyhow::Error>(())
        })
        .inner?;
        ui.small("可直接输入键名或组合键，例如 A、LCtrl+LShift+S。选 Default 恢复已知默认映射。");
        Ok(())
    }

    fn lighting(&mut self, ui: &mut Ui) -> Result<()> {
        header(ui, "灯光设置");
        let mut mode = self.board.effect();
        ui.horizontal_wrapped(|ui| {
            for (index, effect) in aula::EFFECTS.iter().enumerate() {
                ui.selectable_value(&mut mode, Some(index), effect.name);
            }
        });
        if let Some(index) = mode {
            let effect = aula::EFFECTS[index];
            let (mut speed, mut brightness, mut color) = self.board.effect_params(index);
            ui.add_space(5.);
            let speed_edit = effect.speed
                && ui
                    .add(
                        Slider::new(&mut speed, 0..=4)
                            .text("速度")
                            .clamping(SliderClamping::Edits),
                    )
                    .changed();
            let brightness_edit = effect.brightness
                && ui
                    .add(
                        Slider::new(&mut brightness, 0..=4)
                            .text("亮度")
                            .clamping(SliderClamping::Edits),
                    )
                    .changed();
            let color_edit = effect.color
                && ui
                    .horizontal(|ui| {
                        ui.label("颜色槽");
                        choice(
                            ui,
                            "effect_color",
                            &mut color,
                            &[
                                (0, "0"),
                                (1, "1"),
                                (2, "2"),
                                (3, "3"),
                                (4, "4"),
                                (5, "5"),
                                (6, "6"),
                                (7, "光谱"),
                            ],
                        )
                    })
                    .inner;
            if mode != self.board.effect() || speed_edit || brightness_edit || color_edit {
                self.board.set_effect(
                    index,
                    speed_edit.then_some(speed),
                    brightness_edit.then_some(brightness),
                    color_edit.then_some(color),
                )?;
            }
        }
        ui.separator();
        ui.horizontal_wrapped(|ui| -> Result<()> {
            ui.label("自动休眠");
            let mut sleep = self.board.sleep();
            ComboBox::from_id_salt("sleep")
                .selected_text(sleep_name(sleep))
                .show_ui(ui, |ui| {
                    for value in aula::SLEEP {
                        ui.selectable_value(&mut sleep, value, sleep_name(value));
                    }
                });
            if sleep != self.board.sleep() {
                self.board.set_sleep(sleep)?;
            }
            ui.label("按键防抖");
            let mut debounce = self.board.debounce();
            if choice(
                ui,
                "bounce",
                &mut debounce,
                &[
                    (0, "1 ms"),
                    (1, "2 ms"),
                    (2, "3 ms"),
                    (3, "4 ms"),
                    (4, "5 ms"),
                ],
            ) {
                self.board.set_debounce(debounce)?;
            }
            Ok(())
        })
        .inner?;
        ui.separator();
        ui.horizontal(|ui| {
            ui.label("调色板");
            let mut index = self.palette + 1;
            ui.add(DragValue::new(&mut index).range(1..=91).suffix(" / 91"));
            self.palette = index - 1;
        });
        let mut rgb = self.board.palette(self.palette);
        if color_editor(ui, &mut rgb) {
            self.board.set_palette(self.palette, rgb)?;
        }
        ui.horizontal_wrapped(|ui| {
            ui.spacing_mut().item_spacing = vec2(5., 5.);
            for i in 0..91 {
                let [r, g, b] = self.board.palette(i);
                let (rect, response) = ui.allocate_exact_size(vec2(19., 19.), Sense::click());
                ui.painter()
                    .rect_filled(rect, 4, Color32::from_rgb(r, g, b));
                if i == self.palette {
                    ui.painter().rect_stroke(
                        rect,
                        4,
                        Stroke::new(2.0_f32, Color32::LIGHT_BLUE),
                        StrokeKind::Outside,
                    );
                }
                if response
                    .on_hover_text(format!("颜色槽 {}", i + 1))
                    .clicked()
                {
                    self.palette = i;
                }
            }
        });
        Ok(())
    }
}

impl App {
    pub(super) fn keyboard_editor(&mut self, ui: &mut Ui, writable: bool) -> Result<()> {
        match self.keyboard.tab {
            0 => {
                self.assignment_files(ui)?;
                self.keyboard.keys(ui, &self.textures.keyboard)?;
            }
            1 => self.keyboard.lighting(ui)?,
            2 => self.colors(ui)?,
            3 => self.sequence(ui)?,
            4 => self.music_panel(ui, writable),
            _ => self.board_files(ui)?,
        }
        Ok(())
    }

    fn assignment_files(&mut self, ui: &mut Ui) -> Result<()> {
        ui.horizontal_wrapped(|ui| -> Result<()> {
            if ui.button("键位方案库").clicked() {
                self.open_library(Category::Assignment)?;
            }
            if ui.button("导入方案").clicked() {
                let path = rfd::FileDialog::new()
                    .add_filter("F87 Pro", &["pdassign", "dct", "json"])
                    .pick_file();
                if let Some(path) = path {
                    self.keyboard.assignments = aula::Assignments::load(&path)?;
                    self.status("已载入本地方案。选择键位或整层转入板载草稿。");
                }
            }
            if ui.button("导出方案").clicked() {
                let draft = &self.keyboard.assignments;
                if let Some(path) = file(&self.root, "keyboard/profiles", "pdassign", &draft.name) {
                    let _lock = Category::Assignment.lock_export(&self.root, &path)?;
                    draft.save(&path)?;
                    self.status("已导出键位方案");
                }
            }
            let single = ui.button("转入选中键").clicked();
            if single
                || ui
                    .button("转入本层改键")
                    .on_hover_text("仅转入相对原始布局的改动。遇到不支持的指派会取消本次转换。")
                    .clicked()
            {
                let library = library::macros(&self.root)?;
                let kb = &mut self.keyboard;
                kb.board = kb.assignments.merge(
                    &kb.board,
                    kb.layer,
                    single.then_some(kb.selected),
                    &library,
                )?;
                self.status("已转入板载草稿，可在配置与恢复中检查差异");
            }
            Ok(())
        })
        .inner
    }

    fn colors(&mut self, ui: &mut Ui) -> Result<()> {
        header(ui, "逐键颜色");
        let kb = &mut self.keyboard;
        kb.layout(ui, &self.textures.keyboard, true);
        ui.horizontal(|ui| {
            ui.label(format!("选中    {}", aula::KEYS[kb.selected].label));
            if ui.button("拾取当前颜色").clicked() {
                kb.paint = kb.board.color(kb.selected);
            }
        });
        color_editor(ui, &mut kb.paint);
        ui.horizontal_wrapped(|ui| -> Result<()> {
            if action(ui, "填充选中键", true).clicked() {
                kb.board.set_color(kb.selected, kb.paint)?;
            }
            if ui.button("填充 87 键").clicked() {
                for i in 0..aula::KEYS.len() {
                    kb.board.set_color(i, kb.paint)?;
                }
            }
            if ui.button("导入色稿").clicked() {
                if let Some(path) = file(&self.root, "profiles", "pdrgb", "") {
                    kb.board.load_colors(&path)?;
                }
            }
            if ui.button("导出色稿").clicked() {
                if let Some(path) = file(&self.root, "profiles", "pdrgb", "F87-RGB") {
                    kb.board.save_colors(&path)?;
                }
            }
            Ok(())
        })
        .inner
    }

    fn sequence(&mut self, ui: &mut Ui) -> Result<()> {
        header(ui, "宏编辑");
        let kb = &mut self.keyboard;
        if ui.button("本地宏库").clicked() {
            self.open_library(Category::Macro)?;
            return Ok(());
        }
        let m = &mut kb.sequence;
        ui.horizontal_wrapped(|ui| -> Result<()> {
            ui.add(TextEdit::singleline(&mut m.name).desired_width(150.));
            if ui.button("打开宏").clicked() {
                if let Some(path) = file(&self.root, "macros", "pdm", "") {
                    *m = aula::Macro::load(&path)?;
                }
            }
            if ui.button("保存宏").clicked() {
                ensure!(!m.name.is_empty(), "请输入宏名称");
                if let Some(path) = file(&self.root, "macros", "pdm", &m.name) {
                    let _lock = Category::Macro.lock_export(&self.root, &path)?;
                    m.save(&path)?;
                }
            }
            if ui.button("录制窗口按键").clicked() {
                ui.memory_mut(|mem| mem.stop_text_input());
                self.recording = Some(Recording::new(None));
            }
            Ok(())
        })
        .inner?;
        ui.horizontal_wrapped(|ui| {
            choice(
                ui,
                "loop",
                &mut m.mode,
                &[(1, "按次数循环"), (2, "释放时停止"), (4, "任意键停止")],
            );
            if m.mode == 1 {
                ui.add(DragValue::new(&mut m.repeat).range(1..=999).suffix(" 次"));
            }
            if m.mode == 2 {
                ui.label("触发键");
                ui.add(TextEdit::singleline(&mut m.trigger).desired_width(70.));
            }
            ui.label("起始延时");
            ui.add(DragValue::new(&mut m.start).range(0..=600000).suffix(" ms"));
        });
        ui.horizontal_wrapped(|ui| {
            if ui
                .add_enabled(m.steps.len() <= 1022, Button::new("添加按键对"))
                .clicked()
            {
                for key in ["+A", "-A"] {
                    m.steps.push(aula::Step {
                        action: key.into(),
                        delay: 50,
                    });
                }
            }
            if ui
                .add_enabled(m.steps.len() < 1024, Button::new("添加事件"))
                .clicked()
            {
                m.steps.push(aula::Step {
                    action: "Wheel:1".into(),
                    delay: 50,
                });
            }
            ui.label(format!("{} / 1024 个事件", m.steps.len()));
        });
        ui.small(
            "动作示例    +A 按下    -A 释放    +MouseLeft    X:5    Y:-1    Wheel:1    Wait:50",
        );
        ui.separator();
        let mut remove = None;
        let mut up = None;
        ScrollArea::vertical()
            .id_salt("events")
            .max_height(236.)
            .show_rows(ui, 34., m.steps.len(), |ui, range| {
                for index in range {
                    let step = &mut m.steps[index];
                    ui.push_id(index, |ui| {
                        ui.horizontal(|ui| {
                            ui.label(format!("{:03}", index + 1));
                            ui.add(TextEdit::singleline(&mut step.action).desired_width(160.));
                            ui.label("后延时");
                            ui.add(
                                DragValue::new(&mut step.delay)
                                    .range(0..=600000)
                                    .suffix(" ms"),
                            );
                            if ui.add_enabled(index > 0, Button::new("上移")).clicked() {
                                up = Some(index);
                            }
                            if ui.button("删除").clicked() {
                                remove = Some(index);
                            }
                        });
                    });
                }
            });
        if let Some(i) = up {
            m.steps.swap(i, i - 1);
        }
        if let Some(i) = remove {
            m.steps.remove(i);
        }
        ui.separator();
        let key = aula::KEYS[kb.selected];
        let layer = if kb.layer { "FN1" } else { "KEY" };
        if action(
            ui,
            &format!("绑定到 {layer} · {}", key.label),
            key.writable() && !m.steps.is_empty(),
        )
        .clicked()
        {
            kb.bind()?;
            self.status("宏已绑定至键盘草稿");
        }
        match self.keyboard.board.macro_names() {
            Ok(names) if !names.is_empty() => {
                ui.label(format!("草稿宏列表    {}", names.join("、")));
            }
            Err(e) => {
                ui.weak(e.to_string());
            }
            _ => {}
        }
        Ok(())
    }

    fn music_panel(&mut self, ui: &mut Ui, writable: bool) {
        header(ui, "音乐律动");
        let settings = &mut self.keyboard.music;
        ui.add_enabled_ui(self.music.is_none(), |ui| {
            ui.horizontal_wrapped(|ui| {
                for (i, name) in music::MODES.iter().enumerate() {
                    ui.selectable_value(&mut settings.mode, i, *name);
                }
            });
            ui.separator();
            ui.horizontal_wrapped(|ui| {
                for (i, name) in music::COLORS.iter().enumerate() {
                    ui.selectable_value(&mut settings.color, i, *name);
                }
            });
            ui.add(Slider::new(&mut settings.gain, 0.0..=8.0).text("增益"));
            ui.add(Slider::new(&mut settings.smooth, 0.0..=0.98).text("平滑"));
        });
        let meter = self
            .music
            .as_ref()
            .and_then(|p| p.meter.lock().ok().map(|v| *v))
            .unwrap_or_default();
        let (rect, _) = ui.allocate_exact_size(vec2(ui.available_width(), 110.), Sense::hover());
        let values = meter.bands.unwrap_or([(meter.peak * 100.) as u8; 23]);
        let width = rect.width() / values.len() as f32;
        for (i, value) in values.into_iter().enumerate() {
            let height = 4. + f32::from(value);
            let bar = Rect::from_min_size(
                pos2(rect.left() + width * i as f32, rect.bottom() - height),
                vec2(width - 5., height),
            );
            ui.painter().rect_filled(bar, 4, ui.visuals().text_color());
        }
        ui.horizontal(|ui| {
            ui.label("30 Hz");
            ui.with_layout(Layout::right_to_left(Align::Center), |ui| {
                ui.label("16 kHz");
            });
        });
        if self.music.is_none() {
            if action(ui, "开始律动", writable).clicked() {
                self.confirm=Some((Kind::Wired,Job::Music(*settings),"将读取默认播放设备的音频电平和频谱，备份键盘配置并发送实时灯光。停止时自动核对板载配置。".into()));
            }
            ui.small("需要 F87 Pro 有线连接。音频仅在本机实时分析。");
        } else {
            ui.label(if meter.bands.is_some() {
                "系统声音 · 23 频段"
            } else {
                "系统声音 · 峰值"
            });
        }
    }

    fn board_files(&mut self, ui: &mut Ui) -> Result<()> {
        header(ui, "板载档案与恢复");
        ui.label("完整档案包含设备宏、KEY、FN1、逐键颜色、调色板及灯效与设置。载入后可预览差异，再应用到原接口。");
        ui.horizontal_wrapped(|ui| -> Result<()> {
            if ui.button("板载档案库").clicked() {
                self.open_library(Category::Board)?;
            }
            if ui.button("打开板载档案").clicked() {
                if let Some(path) = file(&self.root, "board-profiles", "pdf87raw", "") {
                    let draft = aula::Board::load(&path)?;
                    if let Some(base) = &self.base.board {
                        base.changes(&draft)?;
                    }
                    self.keyboard.set_board(draft);
                    self.status("已载入板载档案草稿");
                }
            }
            if ui
                .add_enabled(self.keyboard.board.is_bound(), Button::new("另存板载档案"))
                .clicked()
            {
                if let Some(path) = file(&self.root, "board-profiles", "pdf87raw", "F87-Pro") {
                    let _lock = Category::Board.lock_export(&self.root, &path)?;
                    self.keyboard.board.save(&path)?;
                    self.status("已另存键盘档案");
                }
            }
            Ok(())
        })
        .inner?;
        ui.separator();
        let Some(base) = &self.base.board else {
            ui.label("连接有线键盘并读取后，可导出原始备份或恢复已保存的档案。");
            return Ok(());
        };
        let changes = base.changes(&self.keyboard.board)?;
        ui.label(if changes.is_empty() {
            "草稿与已读配置一致".into()
        } else {
            format!("待更新    {}", changes.join("、"))
        });
        ui.horizontal_wrapped(|ui| -> Result<()> {
            if ui.button("导出原始备份").clicked() {
                if let Some(path) = file(
                    &self.root,
                    "backups",
                    "pdf87raw",
                    &format!("F87-{}", chrono::Local::now().format("%Y%m%d-%H%M%S")),
                ) {
                    let _lock = Category::Board.lock_export(&self.root, &path)?;
                    base.save(&path)?;
                    self.message = "已导出原始键盘备份".into();
                    self.failed = false;
                }
            }
            if ui.button("从备份载入").clicked() {
                if let Some(path) = file(&self.root, "backups", "pdf87raw", "") {
                    let draft = aula::Board::load(&path)?;
                    base.changes(&draft)?;
                    self.keyboard.set_board(draft);
                }
            }
            if ui.button("撤销草稿修改").clicked() {
                self.keyboard.set_board(base.clone());
            }
            Ok(())
        })
        .inner
    }

    pub(super) fn wireless_editor(&mut self, ui: &mut Ui) -> Result<()> {
        header(ui, "无线设置");
        if ui.button("无线档案库").clicked() {
            self.open_library(Category::Radio)?;
        }
        let kb = &mut self.keyboard;
        let settings = &mut kb.radio;
        let wireless = self.base.wireless.as_ref();
        let lighting = wireless.is_none_or(aula::Wireless::known_lighting);
        if !lighting {
            ui.label("当前无线灯效含自定义或未知参数，设备将保留原灯效。");
        }
        ui.add_enabled_ui(lighting, |ui| {
            ui.horizontal_wrapped(|ui| {
                for id in aula::WIRELESS_EFFECTS {
                    let name = if id == 0 {
                        "关闭"
                    } else {
                        aula::EFFECTS[id as usize - 1].name
                    };
                    ui.selectable_value(&mut settings.effect_id, id, name);
                }
            });
            ui.add_enabled_ui(settings.effect_id != 0, |ui| {
                ui.add(
                    Slider::new(&mut settings.brightness, 0..=4)
                        .text("亮度")
                        .clamping(SliderClamping::Edits),
                );
                ui.add(
                    Slider::new(&mut settings.speed, 0..=4)
                        .text("速度")
                        .clamping(SliderClamping::Edits),
                );
                ui.checkbox(&mut settings.spectrum_mode, "光谱模式");
            });
            if settings.effect_id != 0 && !settings.spectrum_mode {
                let mut custom = settings.color.is_some();
                if ui.checkbox(&mut custom, "在本地档案中指定单色").changed() {
                    settings.color = custom.then_some(aula::Rgb { r: 255, g: 0, b: 0 });
                }
                if let Some(c) = &mut settings.color {
                    let mut rgb = [c.r, c.g, c.b];
                    if color_editor(ui, &mut rgb) {
                        [c.r, c.g, c.b] = rgb;
                    }
                }
            } else {
                settings.color = None;
            }
        });
        ui.small("无线模式沿用设备原有调色板。自定义颜色仅保存在本机。");
        ui.separator();
        ui.horizontal_wrapped(|ui| {
            ui.label("休眠");
            if wireless.is_some_and(|w| !w.known_sleep()) {
                ui.weak("保留未知值");
            } else {
                ComboBox::from_id_salt("wireless-sleep")
                    .selected_text(sleep_name((settings.sleep_minutes * 2.) as u8))
                    .show_ui(ui, |ui| {
                        for raw in (0..=120).filter(|v| v % 2 == 0 || *v == 3) {
                            ui.selectable_value(
                                &mut settings.sleep_minutes,
                                f64::from(raw) / 2.,
                                sleep_name(raw),
                            );
                        }
                    });
            }
            ui.label("防抖");
            if wireless.is_some_and(|w| !w.known_debounce()) {
                ui.weak("保留未知值");
            } else {
                choice(
                    ui,
                    "wireless-debounce",
                    &mut settings.debounce_milliseconds,
                    &[
                        (1, "1 ms"),
                        (2, "2 ms"),
                        (3, "3 ms"),
                        (4, "4 ms"),
                        (5, "5 ms"),
                    ],
                );
            }
        });
        ui.separator();
        ui.horizontal_wrapped(|ui| -> Result<()> {
            ui.add(TextEdit::singleline(&mut kb.radio_name).desired_width(170.));
            if ui.button("导入无线档案").clicked() {
                if let Some(path) = file(&self.root, "profiles", "pdprofile", "") {
                    (kb.radio_name, *settings) = aula::WirelessSettings::load(&path)?;
                }
            }
            if ui.button("导出无线档案").clicked() {
                ensure!(lighting, "当前灯效含未知值，无法导出无线档案");
                ensure!(!kb.radio_name.is_empty(), "请输入无线档案名称");
                if let Some(path) = file(&self.root, "profiles", "pdprofile", &kb.radio_name) {
                    let _lock = Category::Radio.lock_export(&self.root, &path)?;
                    settings.save(&path, &kb.radio_name)?;
                }
            }
            Ok(())
        })
        .inner
    }
}
