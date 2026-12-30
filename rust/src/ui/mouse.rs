use super::*;

pub struct Mouse {
    pub tab: usize,
    pub draft: atk::Profile,
    slot: usize,
    key: u16,
    delay: u16,
    profile: u8,
    choices: Vec<(u16, String)>,
    dpi: Vec<u16>,
}

impl Default for Mouse {
    fn default() -> Self {
        Self {
            tab: 0,
            draft: atk::Profile::demo(),
            slot: 0,
            key: 4,
            delay: 50,
            profile: 0,
            choices: atk::key_choices(),
            dpi: atk::dpi_values(),
        }
    }
}

fn parameter(ui: &mut Ui, title: &str, value: &mut Option<u16>, options: &[u16], unit: &str) {
    let display = |v: u16| format!("{v}{unit}");
    ui.horizontal(|ui| {
        ui.add_sized([136., 32.], Label::new(title).halign(Align::Min));
        ComboBox::from_id_salt(title)
            .width(146.)
            .selected_text(value.map_or_else(|| "保留原值".into(), display))
            .show_ui(ui, |ui| {
                ui.selectable_value(value, None, "保留原值");
                for &item in options {
                    ui.selectable_value(value, Some(item), display(item));
                }
            });
    });
}

fn toggle(ui: &mut Ui, title: &str, value: &mut Option<bool>) {
    ui.horizontal(|ui| {
        ui.add_sized([136., 32.], Label::new(title).halign(Align::Min));
        ui.selectable_value(value, None, "保留");
        ui.selectable_value(value, Some(true), "开启");
        ui.selectable_value(value, Some(false), "关闭");
    });
}

fn key_picker(ui: &mut Ui, id: impl std::hash::Hash, value: &mut u16, choices: &[(u16, String)]) {
    let name = choices
        .iter()
        .find(|(v, _)| *v == *value)
        .map_or("请选择", |(_, s)| s.as_str());
    ComboBox::from_id_salt(id)
        .width(110.)
        .selected_text(name)
        .show_ui(ui, |ui| {
            for (code, label) in choices {
                ui.selectable_value(value, *code, label);
            }
        });
}

fn color(ui: &mut Ui, value: &mut Option<u32>) {
    let [_, r, g, b] = value.unwrap_or(0xffffff).to_be_bytes();
    let mut rgb = [r, g, b];
    if ui.color_edit_button_srgb(&mut rgb).changed() {
        *value = Some(u32::from_be_bytes([0, rgb[0], rgb[1], rgb[2]]));
    }
    if value.is_none() {
        ui.weak("保留");
    } else if ui.small_button("×").on_hover_text("保留设备原色").clicked() {
        *value = None;
    }
}

fn axis(ui: &mut Ui, label: &str, value: &mut Option<u16>, dpi: &[u16], width: f32) -> bool {
    let mut index = value.and_then(|v| dpi.binary_search(&v).ok()).unwrap_or(12);
    let mut changed = false;
    ui.label(label);
    ui.scope(|ui| {
        ui.spacing_mut().slider_width = width;
        if ui
            .add(Slider::new(&mut index, 0..=dpi.len() - 1).show_value(false))
            .changed()
        {
            *value = Some(dpi[index]);
            changed = true;
        }
    });
    let mut raw = dpi[index];
    if ui
        .add(DragValue::new(&mut raw).range(200..=18000).speed(50))
        .changed()
    {
        let step = if raw > 10000 { 100 } else { 50 };
        *value = Some(((raw + step / 2) / step) * step);
        changed = true;
    }
    changed
}

impl Mouse {
    fn dpi(&mut self, ui: &mut Ui) {
        let p = &mut self.draft;
        header(ui, "DPI 设置");
        ui.horizontal(|ui| {
            ui.label("启用档数");
            choice(
                ui,
                "count",
                &mut p.count,
                &[
                    (None, "保留原值"),
                    (Some(1), "1"),
                    (Some(2), "2"),
                    (Some(3), "3"),
                    (Some(4), "4"),
                    (Some(5), "5"),
                    (Some(6), "6"),
                    (Some(7), "7"),
                    (Some(8), "8"),
                ],
            );
            if p.current > p.count && p.count.is_some() {
                p.current = p.count;
            }
            ui.label("当前档");
            ComboBox::from_id_salt("stage")
                .selected_text(p.current.map_or("保留原值".into(), |v| v.to_string()))
                .show_ui(ui, |ui| {
                    ui.selectable_value(&mut p.current, None, "保留原值");
                    for v in 1..=p.count.unwrap_or(8) {
                        ui.selectable_value(&mut p.current, Some(v), v.to_string());
                    }
                });
        });
        ui.separator();
        let width = ((ui.available_width() - 475.) / 2.).clamp(40., 250.);
        for i in 0..8 {
            ui.push_id(i, |ui| {
                ui.horizontal(|ui| {
                    ui.spacing_mut().item_spacing.x = 6.;
                    ui.spacing_mut().button_padding.x = 8.;
                    let active = p.current == Some(i as u16 + 1);
                    if ui
                        .add_enabled(
                            i < p.count.unwrap_or(8) as usize,
                            Button::new(format!("档 {}", i + 1)).selected(active),
                        )
                        .clicked()
                    {
                        p.current = Some(i as u16 + 1);
                    }
                    color(ui, &mut p.colors[i]);
                    if axis(ui, "X", &mut p.x[i], &self.dpi, width) && p.y[i].is_none() {
                        p.y[i] = p.x[i];
                    }
                    if axis(ui, "Y", &mut p.y[i], &self.dpi, width) && p.x[i].is_none() {
                        p.x[i] = p.y[i];
                    }
                    if ui
                        .small_button("同步")
                        .on_hover_text("将 X 值复制到 Y")
                        .clicked()
                    {
                        p.y[i] = p.x[i];
                    }
                    if ui
                        .selectable_label(p.x[i].is_none(), "保留")
                        .on_hover_text("保留原始 X 和 Y")
                        .clicked()
                    {
                        p.x[i] = None;
                        p.y[i] = None;
                    }
                });
            });
        }
        ui.small("双击数值可输入 DPI。200 至 10000 每档 50，以上每档 100，最高 18000。");
    }

    fn buttons(&mut self, ui: &mut Ui, image: &TextureHandle) {
        header(ui, "按键映射");
        let p = &mut self.draft;
        ui.horizontal_top(|ui| {
            let w = (ui.available_width() * 0.23).min(190.);
            ui.add(Image::new(image).fit_to_exact_size(vec2(w, w * 1.83)));
            ui.add_space(16.);
            ui.vertical(|ui| {
                for (i, title) in ["左键", "右键", "滚轮按下", "侧键 1", "侧键 2", "DPI 键"]
                    .iter()
                    .enumerate()
                {
                    ui.push_id(i, |ui| {
                        ui.horizontal(|ui| {
                            ui.add_sized([88., 32.], Label::new(*title).halign(Align::Min));
                            ComboBox::from_id_salt("action")
                                .width(158.)
                                .selected_text(atk::BUTTON_ACTIONS[p.buttons[i] as usize])
                                .show_ui(ui, |ui| {
                                    for (j, &name) in atk::BUTTON_ACTIONS.iter().enumerate() {
                                        ui.selectable_value(&mut p.buttons[i], j as u8, name);
                                    }
                                });
                            if (14..=20).contains(&p.buttons[i]) {
                                p.repeats[i] = p.repeats[i].max(1);
                                ui.label("重复码");
                                ui.add(DragValue::new(&mut p.repeats[i]).range(1..=255));
                            }
                        });
                        if p.buttons[i] == 13 {
                            let keys = p.shortcuts[i].get_or_insert_with(|| vec![0xe0, 6]);
                            ui.horizontal_wrapped(|ui| {
                                for (j, key) in keys.iter_mut().enumerate() {
                                    key_picker(ui, j, key, &self.choices);
                                }
                                if keys.len() < 3 && ui.button("+").clicked() {
                                    keys.push(4);
                                }
                                if keys.len() > 1 && ui.button("−").clicked() {
                                    keys.pop();
                                }
                            });
                        }
                        if p.buttons[i] == 23 {
                            p.fire_interval[i] = p.fire_interval[i].max(3);
                            ui.horizontal(|ui| {
                                ui.label("间隔");
                                ui.add(DragValue::new(&mut p.fire_interval[i]).range(3..=255));
                                ui.label("次数码");
                                ui.add(DragValue::new(&mut p.fire_times[i]).range(0..=3));
                            });
                        }
                    });
                }
                ui.small("至少保留一个左键。按键切档需要固件 2.11 或更高版本。");
            });
        });
    }

    fn performance(&mut self, ui: &mut Ui) {
        header(ui, "性能参数");
        let p = &mut self.draft;
        parameter(ui, "回报率", &mut p.rate, &[125, 250, 500, 1000], " Hz");
        parameter(
            ui,
            "按键防抖",
            &mut p.debounce,
            &[0, 1, 2, 4, 8, 15, 20],
            " ms",
        );
        parameter(ui, "抬起高度", &mut p.lift_off, &[1, 2], " mm");
        parameter(
            ui,
            "休眠时间",
            &mut p.sleep,
            &[10, 30, 50, 60, 120, 900, 1800],
            " 秒",
        );
        ui.separator();
        toggle(ui, "Motion Sync", &mut p.motion_sync);
        toggle(ui, "直线修正", &mut p.linear);
        toggle(ui, "波纹控制", &mut p.ripple);
        toggle(ui, "超远距离模式", &mut p.far_distance);
    }

    fn indicator(&mut self, ui: &mut Ui) {
        header(ui, "DPI 指示灯");
        let p = &mut self.draft;
        toggle(ui, "指示灯", &mut p.indicator);
        ui.horizontal(|ui| {
            ui.add_sized([136., 32.], Label::new("灯光效果").halign(Align::Min));
            choice(
                ui,
                "led",
                &mut p.indicator_effect,
                &[(None, "保留原值"), (Some(1), "常亮"), (Some(2), "呼吸")],
            );
        });
        parameter(ui, "亮度", &mut p.brightness, &[16, 128, 255], "");
        parameter(ui, "速度", &mut p.speed, &[1, 3, 5], "");
        ui.separator();
        ui.label("各档颜色");
        Grid::new("lights")
            .num_columns(4)
            .spacing(vec2(30., 16.))
            .show(ui, |ui| {
                for (i, opt) in p.colors.iter_mut().enumerate() {
                    ui.horizontal(|ui| {
                        ui.label(format!("档 {}", i + 1));
                        color(ui, opt);
                    });
                    if i % 4 == 3 {
                        ui.end_row();
                    }
                }
            });
    }

    fn macros(&mut self, ui: &mut Ui, recording: &mut Option<Recording>) {
        header(ui, "宏编辑");
        ui.horizontal_wrapped(|ui| {
            for i in 0..7 {
                ui.selectable_value(&mut self.slot, i, format!("宏 {}", i + 1));
            }
            if ui.button("录制窗口按键").clicked() {
                ui.memory_mut(|mem| mem.stop_text_input());
                *recording = Some(Recording::new(Some(self.slot)));
            }
        });
        let slot = &mut self.draft.macros[self.slot];
        ui.horizontal_wrapped(|ui| {
            key_picker(ui, "key", &mut self.key, &self.choices);
            ui.add(
                DragValue::new(&mut self.delay)
                    .range(1..=65535)
                    .suffix(" ms"),
            );
            for (title, events) in [
                ("添加按键", &[true, false][..]),
                ("按下", &[true][..]),
                ("释放", &[false][..]),
            ] {
                if ui
                    .add_enabled(
                        slot.as_ref().map_or(0, Vec::len) + events.len() <= 69,
                        Button::new(title),
                    )
                    .clicked()
                {
                    for &down in events {
                        slot.get_or_insert_with(Vec::new).push(atk::Step {
                            key: self.key,
                            down,
                            delay: self.delay,
                        });
                    }
                }
            }
        });
        ui.horizontal(|ui| {
            if ui.selectable_label(slot.is_none(), "保留原槽").clicked() {
                *slot = None;
            }
            if ui.button("清空草稿槽").clicked() {
                *slot = Some(vec![]);
            }
            if let Some(steps) = slot {
                ui.weak(format!("{} / 69 个事件", steps.len()));
            }
        });
        ui.separator();
        if let Some(steps) = slot {
            let mut remove = None;
            let mut reorder = None;
            for (i, step) in steps.iter_mut().enumerate() {
                ui.push_id(i, |ui| {
                    ui.horizontal(|ui| {
                        ui.label(format!("{:02}", i + 1));
                        key_picker(ui, "event", &mut step.key, &self.choices);
                        ui.selectable_value(&mut step.down, true, "按下");
                        ui.selectable_value(&mut step.down, false, "释放");
                        ui.add(
                            DragValue::new(&mut step.delay)
                                .range(1..=65535)
                                .suffix(" ms"),
                        );
                        if ui.add_enabled(i > 0, Button::new("上移")).clicked() {
                            reorder = Some(i);
                        }
                        if ui.button("移除").clicked() {
                            remove = Some(i);
                        }
                    });
                });
            }
            if let Some(index) = remove {
                steps.remove(index);
            }
            if let Some(index) = reorder {
                steps.swap(index, index - 1);
            }
        }
        if let Err(e) = self.draft.validate() {
            ui.colored_label(ui.visuals().warn_fg_color, format!("{e:#}"));
        }
    }
}

impl App {
    pub(super) fn mouse_editor(&mut self, ui: &mut Ui, writable: bool) -> Result<()> {
        match self.mouse.tab {
            0 => self.mouse.dpi(ui),
            1 => self.mouse.buttons(ui, self.textures.mouse(ui)),
            2 => self.mouse.performance(ui),
            3 => self.mouse.indicator(ui),
            4 => self.mouse.macros(ui, &mut self.recording),
            _ => self.mouse_files(ui, writable)?,
        }
        Ok(())
    }

    fn mouse_files(&mut self, ui: &mut Ui, writable: bool) -> Result<()> {
        header(ui, "本地配置");
        ui.horizontal_wrapped(|ui| -> Result<()> {
            if ui.button("配置库").clicked() {
                self.open_library(Category::Mouse)?;
            }
            if ui.button("打开配置").clicked() {
                if let Some(path) = file(&self.root, "profiles", "pdatk", "") {
                    self.mouse.draft = atk::Profile::load(&path)?;
                    self.status("鼠标档案已载入编辑区");
                }
            }
            if ui.button("保存配置").clicked() {
                if let Some(path) = file(&self.root, "profiles", "pdatk", "R1-SE") {
                    let _lock = Category::Mouse.lock_export(&self.root, &path)?;
                    self.mouse.draft.save(&path)?;
                    self.status("鼠标档案已保存");
                }
            }
            if ui.button("从备份提取草稿").clicked() {
                if let Some(path) = file(&self.root, "backups", "pdr1raw", "") {
                    self.mouse.draft = atk::Backup::load(&path)?.profile()?;
                    self.status("已提取可编辑字段");
                }
            }
            Ok(())
        })
        .inner?;
        ui.separator();
        header(ui, "板载档案与恢复");
        let Some(base) = &self.base.mouse else {
            ui.label("连接鼠标并读取配置后，可保存完整备份。写入与切档需要 USB 有线连接。");
            return Ok(());
        };
        let info = base.info();
        ui.label(format!(
            "固件 {}    型号 {:02X} / {:02X}    当前档案 {}    已读取 {} 帧",
            info.firmware,
            info.cid,
            info.mid,
            u16::from(info.profile) + 1,
            base.frame_count()
        ));
        ui.horizontal(|ui| -> Result<()> {
            if ui.button("导出原始备份").clicked() {
                if let Some(path) = file(
                    &self.root,
                    "backups",
                    "pdr1raw",
                    &format!("atk-r1se-{}", chrono::Local::now().format("%Y%m%d-%H%M%S")),
                ) {
                    base.save(&path)?;
                    self.message = "完整鼠标备份已保存".into();
                    self.failed = false;
                }
            }
            if ui
                .add_enabled(writable, Button::new("恢复原始备份"))
                .clicked()
            {
                if let Some(path) = file(&self.root, "backups", "pdr1raw", "") {
                    let saved = atk::Backup::load(&path)?;
                    self.confirm = Some((
                        Kind::Mouse,
                        Job::Restore(saved),
                        "将先备份当前鼠标配置，再按选定的原始备份恢复并校验。".into(),
                    ));
                }
            }
            Ok(())
        })
        .inner?;
        ui.horizontal(|ui| {
            choice(
                ui,
                "profile",
                &mut self.mouse.profile,
                &[(0, "档案 1"), (1, "档案 2"), (2, "档案 3"), (3, "档案 4")],
            );
            if ui
                .add_enabled(
                    writable && info.profile != self.mouse.profile,
                    Button::new("切换板载档案"),
                )
                .clicked()
            {
                self.confirm = Some((
                    Kind::Mouse,
                    Job::Switch(self.mouse.profile),
                    format!(
                        "备份后切换到档案 {}，并用新档案替换编辑区。",
                        self.mouse.profile + 1
                    ),
                ));
            }
        });
        if ui.button("重新载入已读配置").clicked() {
            self.mouse.draft = base.profile()?;
        }
        Ok(())
    }
}
