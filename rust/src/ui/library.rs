use super::*;
use sha2::{Digest, Sha256};
use std::fs;

#[derive(Clone, Copy, PartialEq, Eq)]
pub(super) enum Category {
    Mouse,
    Board,
    Assignment,
    Macro,
    Radio,
}

impl Category {
    fn definition(self) -> (&'static str, &'static str, &'static str) {
        match self {
            Self::Mouse => ("鼠标配置库", "profiles", "pdatk"),
            Self::Board => ("板载档案库", "board-profiles", "pdf87raw"),
            Self::Assignment => ("键位方案库", "keyboard/profiles", "pdassign"),
            Self::Macro => ("本地宏库", "macros", "pdm"),
            Self::Radio => ("无线档案库", "profiles", "pdprofile"),
        }
    }

    fn files(self, root: &Path) -> Result<Vec<PathBuf>> {
        let (_, dir, ext) = self.definition();
        let directory = root.join(dir);
        if !directory.try_exists()? {
            return Ok(vec![]);
        }
        let mut files = Vec::new();
        for entry in fs::read_dir(directory)? {
            let entry = entry?;
            if entry.file_type()?.is_file()
                && entry
                    .path()
                    .extension()
                    .is_some_and(|v| v.eq_ignore_ascii_case(ext))
            {
                files.push(entry.path());
            }
        }
        Ok(files)
    }

    fn lock(self, root: &Path) -> Result<fs::File> {
        let directory = root.join(self.definition().1);
        fs::create_dir_all(&directory)?;
        let lock = fs::OpenOptions::new()
            .write(true)
            .create(true)
            .truncate(false)
            .open(directory.join(".library.lock"))?;
        lock.try_lock().context("档案库正在使用")?;
        Ok(lock)
    }

    // File dialogs can also target the library or the assignment draft used by macro checks.
    pub(super) fn lock_export(self, root: &Path, path: &Path) -> Result<Option<fs::File>> {
        let parent = path.parent().context("档案保存路径无效")?;
        let matches = |dir: &Path| -> Result<bool> {
            Ok(parent == dir
                || (dir.try_exists()? && fs::canonicalize(parent)? == fs::canonicalize(dir)?))
        };
        if matches(&root.join(self.definition().1))?
            || (self == Self::Assignment && matches(&root.join("keyboard"))?)
        {
            return Ok(Some(self.lock(root)?));
        }
        Ok(None)
    }

    // Keep the exact bytes used by the parser until the caller has checked the snapshot.
    fn read(self, path: &Path) -> Result<(String, Item, Vec<u8>)> {
        let stem = path
            .file_stem()
            .context("无效的档案路径")?
            .to_string_lossy()
            .into_owned();
        Ok(match self {
            Self::Mouse => {
                let (profile, bytes) = atk::Profile::load_with_source(path)?;
                (stem, Item::Mouse(Box::new(profile)), bytes)
            }
            Self::Board => {
                let (board, bytes) = aula::Board::load_with_source(path)?;
                (stem, Item::Board(board), bytes)
            }
            Self::Assignment => {
                let (draft, bytes) = aula::Assignments::load_with_source(path)?;
                (draft.name.clone(), Item::Assignment(draft), bytes)
            }
            Self::Macro => {
                let (sequence, bytes) = aula::Macro::load_with_source(path)?;
                (sequence.name.clone(), Item::Macro(sequence), bytes)
            }
            Self::Radio => {
                let (name, settings, bytes) = aula::WirelessSettings::load_with_source(path)?;
                (name, Item::Radio(settings), bytes)
            }
        })
    }

    fn current(self, app: &App) -> (String, Item) {
        let kb = &app.keyboard;
        match self {
            Self::Mouse => (
                "R1 SE+".into(),
                Item::Mouse(Box::new(app.mouse.draft.clone())),
            ),
            Self::Board => ("F87 Pro".into(), Item::Board(kb.board.clone())),
            Self::Assignment => (
                kb.assignments.name.clone(),
                Item::Assignment(kb.assignments.clone()),
            ),
            Self::Macro => (kb.sequence.name.clone(), Item::Macro(kb.sequence.clone())),
            Self::Radio => (kb.radio_name.clone(), Item::Radio(kb.radio.clone())),
        }
    }
}

#[cfg_attr(test, derive(Debug, PartialEq))]
enum Item {
    Mouse(Box<atk::Profile>),
    Board(aula::Board),
    Assignment(aula::Assignments),
    Macro(aula::Macro),
    Radio(aula::WirelessSettings),
}

impl Item {
    fn save(mut self, path: &Path, name: &str) -> Result<()> {
        match &mut self {
            Self::Mouse(p) => p.save(path),
            Self::Board(board) => {
                ensure!(board.is_bound(), "请先读取设备或打开完整的板载档案");
                board.save(path)
            }
            Self::Assignment(draft) => {
                draft.name = name.into();
                draft.save(path)
            }
            Self::Macro(m) => {
                m.name = name.into();
                m.save(path)
            }
            Self::Radio(settings) => settings.save(path, name),
        }
    }

    fn load(self, app: &mut App, name: String) -> Result<()> {
        match self {
            Self::Mouse(p) => app.mouse.draft = *p,
            Self::Board(board) => {
                if let Some(base) = &app.base.board {
                    base.changes(&board)?;
                }
                app.keyboard.set_board(board);
            }
            Self::Assignment(draft) => app.keyboard.assignments = draft,
            Self::Macro(m) => app.keyboard.sequence = m,
            Self::Radio(settings) => {
                app.keyboard.radio_name = name.clone();
                app.keyboard.radio = settings;
            }
        }
        app.status(format!("已载入「{name}」到编辑区"));
        Ok(())
    }
}

pub(super) fn macros(root: &Path) -> Result<Vec<aula::Macro>> {
    Ok(Category::Macro
        .files(root)?
        .into_iter()
        .filter_map(|path| aula::Macro::load(&path).ok())
        .collect())
}

fn guard_references(app: &App, category: Category, name: &str) -> Result<Option<fs::File>> {
    if category != Category::Macro {
        return Ok(None);
    }
    let lock = Category::Assignment.lock(&app.root)?;
    let current = app.root.join("keyboard/current.pdassign");
    let mut paths = Category::Assignment.files(&app.root)?;
    if current.try_exists()? {
        paths.push(current);
    }
    ensure!(
        !app.keyboard.assignments.references(name),
        "当前键位草稿仍引用这个宏"
    );
    for path in paths {
        let draft =
            aula::Assignments::load(&path).context("请先修复损坏的键位方案，再检查宏引用")?;
        ensure!(
            !draft.references(name),
            "键位方案「{}」仍引用这个宏",
            draft.name
        );
    }
    Ok(Some(lock))
}

struct Entry {
    path: PathBuf,
    name: String,
    digest: Result<[u8; 32], String>,
}

impl Entry {
    fn read(&self, category: Category) -> Result<Item> {
        let expected = self.digest.as_ref().ok().context("档案不可用，请刷新")?;
        let (name, item, bytes) = category.read(&self.path).context("档案无法读取，请刷新")?;
        ensure!(
            name == self.name && Sha256::digest(bytes)[..] == *expected,
            "档案已变化，请刷新"
        );
        Ok(item)
    }
}

pub struct Library {
    category: Category,
    entries: Vec<Entry>,
    selected: Option<usize>,
    name: String,
    deleting: bool,
    error: String,
}

impl App {
    pub(super) fn open_library(&mut self, category: Category) -> Result<()> {
        let mut library = Library {
            category,
            entries: vec![],
            selected: None,
            name: category.current(self).0,
            deleting: false,
            error: String::new(),
        };
        library.refresh(&self.root)?;
        self.library = Some(library);
        Ok(())
    }
}

fn valid_filename(name: &str) -> bool {
    let stem = name
        .split('.')
        .next()
        .unwrap_or_default()
        .trim_end()
        .to_ascii_uppercase();
    let reserved = matches!(
        stem.as_str(),
        "CON" | "PRN" | "AUX" | "NUL" | "CONIN$" | "CONOUT$"
    ) || stem
        .strip_prefix("COM")
        .or_else(|| stem.strip_prefix("LPT"))
        .is_some_and(|n| n.len() == 1 && n.as_bytes()[0].is_ascii_digit());
    !name.is_empty()
        && name.trim() == name
        && name.encode_utf16().count() <= 64
        && !name.ends_with('.')
        && !reserved
        && !name
            .chars()
            .any(|c| c.is_control() || r#"\/:*?"<>|"#.contains(c))
}

impl Library {
    pub(super) fn title(&self) -> &'static str {
        self.category.definition().0
    }

    fn refresh(&mut self, root: &Path) -> Result<()> {
        let mut entries = vec![];
        for path in self.category.files(root)? {
            let (name, digest) = match self.category.read(&path) {
                Ok((name, _, bytes)) => (name, Ok(Sha256::digest(bytes).into())),
                Err(e) => (
                    path.file_name().unwrap().to_string_lossy().into_owned(),
                    Err(format!("{e:#}")),
                ),
            };
            entries.push(Entry { path, name, digest });
        }
        entries.sort_by_key(|entry| entry.name.to_lowercase());
        self.entries = entries;
        self.selected = None;
        self.deleting = false;
        self.error.clear();
        Ok(())
    }

    fn entry(&self) -> Result<&Entry> {
        self.selected
            .and_then(|index| self.entries.get(index))
            .context("请先选择一个档案")
    }

    fn load_selected(&self, app: &mut App) -> Result<()> {
        let entry = self.entry()?;
        entry.read(self.category)?.load(app, entry.name.clone())
    }

    fn save(&mut self, app: &App, rename: bool, copy: bool) -> Result<()> {
        let (_, dir, ext) = self.category.definition();
        let directory = app.root.join(dir);
        let name = &self.name;
        ensure!(valid_filename(name), "请输入可用的文件名，最长 64 个字符");
        let _lock = self.category.lock(&app.root)?;
        let id = format!(
            "{}-{}",
            std::process::id(),
            chrono::Utc::now().timestamp_nanos_opt().unwrap_or_default()
        );
        // The original libraries store display names inside these documents.
        let file_name = match self.category {
            Category::Mouse | Category::Board => name,
            _ => &id,
        };
        let path = directory.join(format!("{file_name}.{ext}"));
        let source = if rename || copy {
            Some(self.entry()?)
        } else {
            None
        };
        let target_name = name.to_lowercase();
        for existing in self.category.files(&app.root)? {
            // Read the selected file once, after checking the other names.
            let other = if let Some(entry) = source.filter(|e| e.path == existing) {
                entry.name.clone()
            } else if let Ok((other, ..)) = self.category.read(&existing) {
                other
            } else {
                continue;
            };
            ensure!(
                other.to_lowercase() != target_name,
                "已有同名档案，请换一个名称"
            );
        }
        ensure!(!path.try_exists()?, "目标文件已存在");
        let item = if let Some(entry) = source {
            if rename {
                let _assignments = guard_references(app, self.category, &entry.name)?;
                let item = entry.read(self.category)?;
                if matches!(self.category, Category::Mouse | Category::Board) {
                    pulsedrive::files::rename_new(&entry.path, &path)?;
                } else {
                    item.save(&entry.path, name)?;
                }
                return self.refresh(&app.root);
            }
            entry.read(self.category)?
        } else {
            if self.category == Category::Radio {
                ensure!(
                    app.base
                        .wireless
                        .as_ref()
                        .is_none_or(aula::Wireless::known_lighting),
                    "当前灯效含未知值，无法保存无线档案"
                );
            }
            self.category.current(app).1
        };
        // Publish with create-new semantics even when a second editor saves concurrently.
        let tmp = directory.join(format!(".{id}.tmp"));
        item.save(&tmp, name)?;
        if let Err(error) = pulsedrive::files::rename_new(&tmp, &path) {
            let _ = fs::remove_file(tmp);
            return Err(error.into());
        }
        self.refresh(&app.root)
    }

    fn remove_selected(&mut self, app: &App) -> Result<()> {
        let _lock = self.category.lock(&app.root)?;
        let entry = self.entry()?;
        let _assignments = guard_references(app, self.category, &entry.name)?;
        entry.read(self.category)?;
        fs::remove_file(&entry.path)?;
        self.refresh(&app.root)
    }

    fn controls(&mut self, app: &mut App, ui: &mut Ui) -> Result<bool> {
        let category = self.category;
        header(ui, category.definition().0);
        if self.deleting {
            let entry = self.entry()?;
            ui.label(format!("从本机永久删除「{}」？", entry.name));
            if ui.button("确认删除").clicked() {
                self.remove_selected(app)?;
            } else if ui.button("取消").clicked() {
                self.deleting = false;
            }
            return Ok(true);
        }
        ScrollArea::vertical().max_height(212.).show(ui, |ui| {
            if self.entries.is_empty() {
                ui.weak("库中还没有档案。");
            }
            for (index, entry) in self.entries.iter().enumerate() {
                let response = ui.selectable_label(self.selected == Some(index), &entry.name);
                if response.clicked() {
                    self.selected = Some(index);
                    self.name = entry.name.clone();
                    self.error = entry.digest.as_ref().err().cloned().unwrap_or_default();
                }
                if entry.digest.is_err() {
                    ui.colored_label(ui.visuals().error_fg_color, "文件损坏或版本不兼容");
                }
            }
        });
        ui.separator();
        let selected = self.entry().is_ok_and(|e| e.digest.is_ok());
        ui.horizontal(|ui| {
            ui.label("名称");
            ui.add(TextEdit::singleline(&mut self.name).desired_width(260.));
        });
        if ui.button("用此名称保存编辑区副本").clicked() {
            self.save(app, false, false)?;
        }
        let mut open = false;
        ui.horizontal_wrapped(|ui| -> Result<()> {
            open = action(ui, "载入选中项", selected).clicked();
            if ui.add_enabled(selected, Button::new("复制")).clicked() {
                self.save(app, false, true)?;
            }
            if ui.add_enabled(selected, Button::new("改名")).clicked() {
                self.save(app, true, false)?;
            }
            if ui.add_enabled(selected, Button::new("删除")).clicked() {
                self.deleting = true;
            }
            if ui.button("刷新").clicked() {
                self.refresh(&app.root)?;
            }
            Ok(())
        })
        .inner?;
        if open {
            self.load_selected(app)?;
            return Ok(false);
        }
        if category == Category::Assignment {
            let path = app.root.join("keyboard/current.pdassign");
            if ui.button("载入原版当前草稿").clicked() {
                let (name, item, _) = category.read(&path)?;
                item.load(app, name)?;
                return Ok(false);
            }
            if ui.button("将编辑区另存为当前草稿").clicked() {
                let draft = &app.keyboard.assignments;
                let save = rfd::FileDialog::new()
                    .set_directory(app.root.join("keyboard"))
                    .set_file_name("current.pdassign")
                    .add_filter("键位方案", &["pdassign"])
                    .save_file();
                if let Some(path) = save {
                    let _lock = category.lock_export(&app.root, &path)?;
                    draft.save(&path)?;
                }
            }
        }
        Ok(!ui.button("关闭").clicked())
    }

    pub(super) fn show(&mut self, app: &mut App, ctx: &Context) -> bool {
        let response = Modal::new(Id::new("library")).show(ctx, |ui| {
            ui.set_width(500.);
            let keep = match self.controls(app, ui) {
                Ok(keep) => keep,
                Err(e) => {
                    self.error = format!("{e:#}");
                    self.deleting = false;
                    true
                }
            };
            if !self.error.is_empty() {
                ui.colored_label(ui.visuals().error_fg_color, &self.error);
            }
            keep
        });
        response.inner && !response.should_close()
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    const CATEGORIES: [Category; 5] = [
        Category::Mouse,
        Category::Board,
        Category::Assignment,
        Category::Macro,
        Category::Radio,
    ];

    fn stale_selection(app: &mut App, category: Category) -> Result<Library> {
        let (_, dir, ext) = category.definition();
        let path = app.root.join(dir).join(format!("原档.{ext}"));
        let write_version = |file: &Path, version: u8| -> Result<()> {
            match category {
                Category::Mouse => {
                    let mut profile = atk::Profile::demo();
                    profile.debounce = Some(version.into());
                    profile.save(file)
                }
                Category::Board => {
                    let mut board = aula::Board::demo();
                    board.set_debounce(version)?;
                    board.save(file)
                }
                Category::Assignment => {
                    let mut draft = aula::Assignments::default();
                    draft.set(true, 49, &format!("F{version}"))?;
                    draft.save(file)
                }
                Category::Macro => aula::Macro {
                    start: version.into(),
                    ..Default::default()
                }
                .save(file),
                Category::Radio => aula::WirelessSettings {
                    brightness: version,
                    ..Default::default()
                }
                .save(file, "原档"),
            }
        };
        write_version(&path, 1)?;
        app.open_library(category)?;
        let mut library = app.library.take().unwrap();
        library.selected = Some(0);
        library.name = "新名称".into();

        let replacement = path.with_extension("tmp");
        write_version(&replacement, 2)?;
        let before = fs::read(&path)?;
        let after = fs::read(&replacement)?;
        assert_eq!(before.len(), after.len());
        assert_ne!(before, after);
        fs::rename(replacement, &path)?;
        assert_eq!(category.read(&path)?.0, library.entry()?.name);
        Ok(library)
    }

    #[test]
    fn stale_selection_cannot_delete_replacement() -> Result<()> {
        let mut app = App::test_app();
        for category in CATEGORIES {
            let mut library = stale_selection(&mut app, category)?;
            let path = library.entry()?.path.clone();
            let replacement = fs::read(&path)?;
            let error = library.remove_selected(&app).unwrap_err();
            assert_eq!(error.to_string(), "档案已变化，请刷新");
            assert_eq!(fs::read(&path)?, replacement);
            library.refresh(&app.root)?;
            assert!(library.selected.is_none());
            library.selected = Some(0);
            library.remove_selected(&app)?;
            assert!(!path.try_exists()?);
        }
        Ok(())
    }

    #[test]
    fn stale_selection_cannot_rename_or_copy_replacement() -> Result<()> {
        let mut app = App::test_app();
        for category in CATEGORIES {
            let mut library = stale_selection(&mut app, category)?;
            let path = library.entry()?.path.clone();
            let replacement = fs::read(&path)?;
            let error = library.save(&app, true, false).unwrap_err();
            assert_eq!(error.to_string(), "档案已变化，请刷新");
            let error = library.save(&app, false, true).unwrap_err();
            assert_eq!(error.to_string(), "档案已变化，请刷新");
            assert_eq!(category.files(&app.root)?, std::slice::from_ref(&path));
            assert_eq!(fs::read(&path)?, replacement);
            library.refresh(&app.root)?;
            library.selected = Some(0);
            library.save(&app, true, false)?;
            assert_eq!(library.entries[0].name, "新名称");
        }
        Ok(())
    }

    #[test]
    fn stale_load_preserves_editor_until_refresh() -> Result<()> {
        let mut app = App::test_app();
        for category in CATEGORIES {
            let mut library = stale_selection(&mut app, category)?;
            let before = category.current(&app);
            let error = library.load_selected(&mut app).unwrap_err();
            assert_eq!(error.to_string(), "档案已变化，请刷新");
            assert_eq!(category.current(&app), before);
            library.refresh(&app.root)?;
            library.selected = Some(0);
            library.load_selected(&mut app)?;
            let (_, replacement, _) = category.read(&library.entry()?.path)?;
            assert_eq!(category.current(&app).1, replacement);
        }
        Ok(())
    }

    #[test]
    fn selection_tracks_source_bytes_even_when_settings_match() -> Result<()> {
        let mut app = App::test_app();
        let path = app.root.join("profiles/test.pdatk");
        app.mouse.draft.save(&path)?;
        let mut bytes = fs::read(&path)?;
        bytes.push(b' ');
        fs::write(&path, &bytes)?;
        app.open_library(Category::Mouse)?;
        let mut library = app.library.take().unwrap();
        library.selected = Some(0);
        *bytes.last_mut().unwrap() = b'\n';
        fs::write(&path, &bytes)?;
        assert_eq!(atk::Profile::load(&path)?, app.mouse.draft);
        assert!(library.remove_selected(&app).is_err());
        assert_eq!(fs::read(&path)?, bytes);
        Ok(())
    }

    #[test]
    fn exports_and_macro_reference_checks_share_library_locks() -> Result<()> {
        let app = App::test_app();
        for category in CATEGORIES {
            let (_, dir, ext) = category.definition();
            let path = app.root.join(dir).join(format!("export.{ext}"));
            let lock = category.lock(&app.root)?;
            assert!(category.lock_export(&app.root, &path).is_err());
            let outside = app.root.join(format!("outside.{ext}"));
            assert!(category.lock_export(&app.root, &outside)?.is_none());
            drop(lock);
            let _export = category.lock_export(&app.root, &path)?;
            assert!(category.lock(&app.root).is_err());
        }
        let current = app.root.join("keyboard/current.pdassign");
        let guard = guard_references(&app, Category::Macro, "Quick")?;
        assert!(Category::Assignment
            .lock_export(&app.root, &current)
            .is_err());
        drop(guard);
        let _draft = Category::Assignment.lock_export(&app.root, &current)?;
        assert!(guard_references(&app, Category::Macro, "Quick").is_err());
        Ok(())
    }

    #[test]
    fn library_round_trip_duplicates_and_broken_files() -> Result<()> {
        for name in ["", "A.", " aux", "CON.ini", "COM1", "../x", "bad:stream"] {
            assert!(!valid_filename(name));
        }
        let mut app = App::test_app();
        for category in [Category::Mouse, Category::Radio, Category::Assignment] {
            app.open_library(category)?;
            let mut library = app.library.take().unwrap();
            library.name = "Original".into();
            library.save(&app, false, false)?;
            library.name = "original".into();
            assert!(library.save(&app, false, false).is_err());
            library.selected = Some(0);
            library.name = "新名称".into();
            library.save(&app, true, false)?;
            library.selected = Some(0);
            library.name = "Original".into();
            library.save(&app, false, true)?;
            assert_eq!(library.entries.len(), 2);
            library.selected = Some(0);
            library.load_selected(&mut app)?;
            let path = library.entry()?.path.clone();
            fs::write(&path, b"broken")?;
            assert!(library.remove_selected(&app).is_err());
            assert_eq!(fs::read(&path)?, b"broken");
            library.refresh(&app.root)?;
            assert_eq!(
                library
                    .entries
                    .iter()
                    .filter(|entry| entry.digest.is_err())
                    .count(),
                1
            );
        }
        Ok(())
    }

    #[test]
    fn macro_rename_and_delete_require_resolved_references() -> Result<()> {
        let mut app = App::test_app();
        app.keyboard.sequence.steps = ["+A", "-A"]
            .map(|key| aula::Step {
                action: key.into(),
                delay: 25,
            })
            .to_vec();
        app.open_library(Category::Macro)?;
        let mut library = app.library.take().unwrap();
        library.name = "Quick".into();
        library.save(&app, false, false)?;
        library.selected = Some(0);
        library.name = "New".into();
        app.keyboard.assignments.set(true, 49, "Macro:QUICK")?;
        assert!(library.save(&app, true, false).is_err());
        let current = app.root.join("keyboard/current.pdassign");
        app.keyboard.assignments.save(&current)?;
        app.keyboard.assignments = Default::default();
        assert!(library.remove_selected(&app).is_err());
        fs::write(&current, b"broken")?;
        assert!(library.remove_selected(&app).is_err());
        app.keyboard.assignments.save(&current)?;
        library.remove_selected(&app)?;
        assert!(library.entries.is_empty());
        Ok(())
    }
}
