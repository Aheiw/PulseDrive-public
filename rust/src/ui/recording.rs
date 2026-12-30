use super::*;

struct EventStep {
    key: u8,
    name: &'static str,
    down: bool,
    delay: u32,
}

pub struct Recording {
    mouse_slot: Option<usize>,
    start: Instant,
    last: u32,
    held: Vec<&'static str>,
    steps: Vec<EventStep>,
}

impl Recording {
    pub(super) fn new(mouse_slot: Option<usize>) -> Self {
        Self {
            mouse_slot,
            start: Instant::now(),
            last: 0,
            held: vec![],
            steps: vec![],
        }
    }

    fn limit(&self) -> usize {
        if self.mouse_slot.is_some() {
            69
        } else {
            1024
        }
    }

    fn push(&mut self, name: &'static str, down: bool) {
        let Ok(key) = aula::usage(name) else { return };
        if self.mouse_slot.is_some() && !matches!(key,4..=0x52|0xe0..=0xe7) {
            return;
        }
        if down {
            if self.held.contains(&name) || self.steps.len() + self.held.len() + 2 > self.limit() {
                return;
            }
            self.held.push(name);
        } else if let Some(index) = self.held.iter().position(|&v| v == name) {
            self.held.remove(index);
        } else {
            return;
        }
        let now = (self.start.elapsed().as_millis() as u32).max(self.last + 1);
        if let Some(last) = self.steps.last_mut() {
            last.delay = now - self.last;
        }
        self.steps.push(EventStep {
            key,
            name,
            down,
            delay: 1,
        });
        self.last = now;
    }

    fn modifiers(&mut self, mods: Modifiers) {
        for (name, down) in [
            ("LCtrl", mods.ctrl),
            ("LShift", mods.shift),
            ("LAlt", mods.alt),
        ] {
            self.push(name, down);
        }
    }

    fn collect(&mut self, ctx: &Context) -> bool {
        let (events, focused, mods) = ctx.input(|i| (i.events.clone(), i.focused, i.modifiers));
        if !focused || self.start.elapsed().as_secs() >= 599 {
            return true;
        }
        for event in events {
            if let Event::Key {
                key,
                physical_key,
                pressed,
                repeat: false,
                modifiers,
            } = event
            {
                self.modifiers(modifiers);
                let name = match physical_key.unwrap_or(key) {
                    Key::Escape => return true,
                    Key::ArrowUp => "Up",
                    Key::ArrowDown => "Down",
                    Key::ArrowLeft => "Left",
                    Key::ArrowRight => "Right",
                    Key::OpenBracket => "LeftBracket",
                    Key::CloseBracket => "RightBracket",
                    Key::Backtick => "Grave",
                    Key::Equals => "Equal",
                    Key::Backslash => "Backslash",
                    Key::Semicolon => "Semicolon",
                    Key::Comma => "Comma",
                    Key::Period => "Period",
                    Key::Slash => "Slash",
                    Key::Minus => "Minus",
                    Key::Quote => "Quote",
                    other => other.name(),
                };
                self.push(name, pressed);
            }
        }
        self.modifiers(mods);
        self.steps.len() + self.held.len() + 2 > self.limit()
    }

    fn finish(mut self, app: &mut App) -> Result<()> {
        while let Some(&key) = self.held.last() {
            self.push(key, false);
        }
        if self.steps.is_empty() {
            return Ok(());
        }
        let count = self.steps.len();
        if let Some(index) = self.mouse_slot {
            let mut steps = Vec::with_capacity(count);
            for event in self.steps {
                let delay = event
                    .delay
                    .try_into()
                    .context("鼠标相邻事件的间隔超过 65535 ms，请重新录制")?;
                steps.push(atk::Step {
                    key: event.key.into(),
                    down: event.down,
                    delay,
                });
            }
            app.mouse.draft.macros[index] = Some(steps);
        } else {
            app.keyboard.sequence.start = 0;
            app.keyboard.sequence.steps = self
                .steps
                .into_iter()
                .map(|event| aula::Step {
                    action: format!("{}{}", if event.down { '+' } else { '-' }, event.name),
                    delay: event.delay,
                })
                .collect();
        }
        app.status(format!("录制完成，已将 {count} 个事件载入宏草稿"));
        Ok(())
    }
}

impl App {
    pub(super) fn recorder(&mut self, ctx: &Context) {
        let Some(mut recording) = self.recording.take() else {
            return;
        };
        let mut stop = recording.collect(ctx);
        let mut cancel = false;
        Modal::new(Id::new("record")).show(ctx, |ui| {
            ui.set_width(370.);
            header(ui, "正在录制本窗口按键");
            ui.label(format!(
                "{} / {} 个事件    {:.1} 秒",
                recording.steps.len(),
                recording.limit(),
                recording.start.elapsed().as_secs_f32()
            ));
            ui.label("按 Esc 或切换窗口结束录制。结束时用录制结果替换当前宏草稿。");
            ui.horizontal(|ui| {
                stop |= action(ui, "结束录制", true).clicked();
                cancel = ui.button("取消录制").clicked();
            });
        });
        if cancel {
            return;
        }
        if stop {
            if let Err(e) = recording.finish(self) {
                self.error(e);
            }
        } else {
            self.recording = Some(recording);
            ctx.request_repaint_after(Duration::from_millis(100));
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn focus_loss_balances_modifiers_and_filters_repeats() -> Result<()> {
        let mut app = App::test_app();
        let mut recording = Recording::new(None);
        recording.push("A", false);
        recording.modifiers(Modifiers::CTRL);
        recording.push("A", true);
        recording.push("A", true);
        let ctx = Context::default();
        ctx.begin_pass(RawInput {
            focused: false,
            ..Default::default()
        });
        assert!(recording.collect(&ctx));
        let _ = ctx.end_pass();
        recording.finish(&mut app)?;
        let steps = &app.keyboard.sequence.steps;
        assert_eq!(
            steps.iter().map(|s| s.action.as_str()).collect::<Vec<_>>(),
            ["+LCtrl", "+A", "-A", "-LCtrl"]
        );
        assert!(steps.iter().all(|s| s.delay > 0));
        Ok(())
    }

    #[test]
    fn mouse_slot_limit_reserves_releases_and_failure_keeps_draft() -> Result<()> {
        let mut app = App::test_app();
        let mut recording = Recording::new(Some(0));
        recording.push("F13", true);
        for _ in 0..40 {
            recording.push("B", true);
            recording.push("B", false);
        }
        recording.finish(&mut app)?;
        let before = app.mouse.draft.macros[0].clone().unwrap();
        assert_eq!(before.len(), 68);
        app.mouse.draft.validate()?;
        let mut invalid = Recording::new(Some(0));
        invalid.push("A", true);
        invalid.push("A", false);
        invalid.steps[0].delay = 65536;
        assert!(invalid.finish(&mut app).is_err());
        assert_eq!(app.mouse.draft.macros[0].as_ref(), Some(&before));
        Ok(())
    }
}
