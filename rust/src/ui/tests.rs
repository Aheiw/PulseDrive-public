use super::*;

fn draw(app: &mut App, ctx: &Context, size: Vec2, events: Vec<Event>) -> Vec<(String, Rect)> {
    let mut input = RawInput {
        screen_rect: Some(Rect::from_min_size(Pos2::ZERO, size)),
        events,
        ..Default::default()
    };
    eframe::App::raw_input_hook(app, ctx, &mut input);
    let output = ctx.run(input, |ctx| app.draw(ctx));
    let mut labels = Vec::new();
    for shape in output.shapes {
        let Shape::Text(text) = shape.shape else {
            continue;
        };
        let rect = text.visual_bounding_rect();
        for section in &text.galley.job.sections {
            let value = &text.galley.text()[section.byte_range.clone()];
            for ch in value.chars().filter(|ch| !ch.is_ascii()) {
                assert!(
                    ctx.fonts(|f| f.has_glyph(&section.format.font_id, ch)),
                    "缺少字形 {ch} ({value})"
                );
            }
        }
        if shape.clip_rect.intersects(rect) {
            assert!(
                rect.right() <= shape.clip_rect.right().min(size.x) + 2.,
                "窗口宽度 {}，{} 右边界 {} 超出裁剪区 {}",
                size.x,
                text.galley.text(),
                rect.right(),
                shape.clip_rect.right()
            );
            labels.push((text.galley.text().to_owned(), rect));
        }
    }
    labels
}

const DEFAULT: Vec2 = vec2(1120., 760.);

#[test]
fn chinese_labels_fit_at_default_and_minimum_window_width() {
    let ctx = Context::default();
    let mut app = App::test_window(&ctx);
    for size in [DEFAULT, vec2(880., 630.)] {
        for page in 0..=15 {
            app.screen = match page {
                1..=6 => {
                    app.mouse.tab = page - 1;
                    Screen::Editor(Kind::Mouse)
                }
                7..=12 => {
                    app.keyboard.tab = page - 7;
                    Screen::Editor(Kind::Wired)
                }
                13 => Screen::Editor(Kind::Radio),
                14 => Screen::Settings,
                _ => Screen::Home,
            };
            app.preferences.mode = if page == 15 { "dark" } else { "light" }.into();
            app.preferences.apply(&ctx);
            draw(&mut app, &ctx, size, vec![]);
            let labels = draw(&mut app, &ctx, size, vec![]);
            assert!(labels.iter().any(|(s, _)| s == "设备中心"));
            if page == 1 {
                assert_eq!(labels.iter().filter(|(s, _)| s == "同步").count(), 8);
            }
        }
    }
}

fn click(app: &mut App, ctx: &Context, label: &str) {
    draw(app, ctx, DEFAULT, vec![]);
    let labels = draw(app, ctx, DEFAULT, vec![]);
    let pos = labels
        .iter()
        .find(|(text, _)| text == label)
        .unwrap_or_else(|| panic!("找不到 {label}"))
        .1
        .center();
    for pressed in [true, false] {
        draw(
            app,
            ctx,
            DEFAULT,
            vec![
                Event::PointerMoved(pos),
                Event::PointerButton {
                    pos,
                    button: PointerButton::Primary,
                    pressed,
                    modifiers: Modifiers::NONE,
                },
            ],
        );
    }
}

fn key(key: Key, pressed: bool, repeat: bool) -> Event {
    Event::Key {
        key,
        physical_key: Some(key),
        pressed,
        repeat,
        modifiers: Modifiers::NONE,
    }
}

#[test]
fn automatic_preview_ignores_input_but_offline_editor_accepts_it() {
    let ctx = Context::default();
    let mut app = App::test_window(&ctx);
    app.preview = Some(Preview::new(app.root.join("preview")));
    click(&mut app, &ctx, Kind::Mouse.label());
    assert_eq!(ctx.input(|i| i.pointer.hover_pos()), None);
    assert!(app.screen == Screen::Home);

    app.preview = None;
    click(&mut app, &ctx, Kind::Mouse.label());
    assert!(app.screen == Screen::Editor(Kind::Mouse));
}

#[test]
fn keyboard_activation_does_not_record_the_start_button() {
    for (kind, activation) in [(Kind::Wired, Key::Enter), (Kind::Mouse, Key::Space)] {
        let ctx = Context::default();
        let mut app = App::test_window(&ctx);
        app.screen = Screen::Editor(kind);
        click(&mut app, &ctx, "宏编辑");
        let labels = draw(
            &mut app,
            &ctx,
            DEFAULT,
            vec![
                key(Key::Escape, true, false),
                key(Key::Escape, false, false),
            ],
        );
        let record = labels.iter().find(|(s, _)| s == "录制窗口按键").unwrap().1;
        for _ in 0..32 {
            draw(
                &mut app,
                &ctx,
                DEFAULT,
                vec![key(Key::Tab, true, false), key(Key::Tab, false, false)],
            );
            let focused = ctx
                .memory(|mem| mem.focused())
                .and_then(|id| ctx.read_response(id));
            if focused.is_some_and(|r| r.rect.contains(record.center())) {
                break;
            }
        }
        draw(&mut app, &ctx, DEFAULT, vec![key(activation, true, false)]);
        assert!(app.recording.is_some(), "无法用 {activation:?} 开始录制");
        draw(
            &mut app,
            &ctx,
            DEFAULT,
            vec![
                key(activation, false, false),
                key(Key::F7, true, false),
                key(Key::F7, false, false),
                key(Key::Escape, true, false),
            ],
        );
        assert!(app.recording.is_none());
        if kind == Kind::Wired {
            let steps = &app.keyboard.sequence.steps;
            assert_eq!(steps.len(), 2);
            assert_eq!(steps[0].action, "+F7");
            assert_eq!(steps[1].action, "-F7");
        } else {
            let steps = app.mouse.draft.macros[0].as_ref().unwrap();
            assert_eq!(steps.len(), 2);
            assert!(steps[0].down && !steps[1].down);
            assert!(steps
                .iter()
                .all(|step| step.key == u16::from(aula::usage("F7").unwrap())));
        }
    }
}

#[test]
fn navigate_record_and_save_using_the_editor_controls() -> Result<()> {
    let ctx = Context::default();
    let mut app = App::test_window(&ctx);
    click(&mut app, &ctx, Kind::Mouse.label());
    click(&mut app, &ctx, "档 2");
    assert_eq!(app.mouse.draft.current, Some(2));
    click(&mut app, &ctx, "设备中心");
    click(&mut app, &ctx, Kind::Wired.label());
    click(&mut app, &ctx, "宏编辑");
    click(&mut app, &ctx, "录制窗口按键");
    assert!(app.recording.is_some());
    draw(
        &mut app,
        &ctx,
        DEFAULT,
        vec![
            key(Key::C, true, false),
            key(Key::C, true, true),
            key(Key::C, false, false),
            key(Key::Escape, true, false),
        ],
    );
    assert!(app.recording.is_none());
    assert_eq!(app.keyboard.sequence.steps.len(), 2);
    assert_eq!(app.keyboard.sequence.steps[0].action, "+C");
    app.keyboard.sequence.name = "录制测试".into();
    click(&mut app, &ctx, "本地宏库");
    click(&mut app, &ctx, "用此名称保存编辑区副本");
    let saved = app.keyboard.sequence.clone();
    assert_eq!(library::macros(&app.root)?, std::slice::from_ref(&saved));
    click(&mut app, &ctx, "关闭");
    assert!(app.library.is_none());
    app.keyboard.sequence = Default::default();
    click(&mut app, &ctx, "本地宏库");
    click(&mut app, &ctx, &saved.name);
    click(&mut app, &ctx, "载入选中项");
    assert!(app.library.is_none());
    assert_eq!(app.keyboard.sequence, saved);
    click(&mut app, &ctx, "2.4 GHz 设置");
    assert!(app.screen == Screen::Editor(Kind::Radio));
    click(&mut app, &ctx, "应用设置");
    click(&mut app, &ctx, "深色");
    assert_eq!(app.preferences.mode, "dark");
    assert!(app.worker.is_none() && app.music.is_none());
    Ok(())
}
