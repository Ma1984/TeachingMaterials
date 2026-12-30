#![cfg_attr(not(debug_assertions), windows_subsystem = "windows")]

mod settings;
mod view;
mod worker;

use serde::{Deserialize, Serialize};
use settings::{SavedSearch, Settings};
use std::path::PathBuf;
use std::sync::atomic::{AtomicBool, AtomicU64, Ordering::SeqCst};
use std::sync::{Mutex, MutexGuard};
use std::time::Instant;
use tauri::{AppHandle, Emitter, Manager, State};
use tauri_plugin_dialog::DialogExt;
use tauri_plugin_opener::OpenerExt;
use tm_core::{Cefr, MaterialType, topics};
use tm_library::relations::Relations;
use tm_library::search::{Filters, Found, Index, Sort};
use tm_library::{Agreement, Lesson, Library, Status, lesson, model, review, store};

type Result<T> = std::result::Result<T, String>;

struct App {
    dir: PathBuf,
    store: store::Store,
    settings: Mutex<Settings>,
    library: Mutex<Option<Library>>,
    index: Mutex<Index>,
    /// Built again when the files change.
    relations: Mutex<Option<Relations>>,
    unsaved: AtomicBool,
    /// Raised when another folder is opened; a check of the old one then stops.
    generation: AtomicU64,
    checking: AtomicBool,
    check_again: AtomicBool,
    touched: Mutex<Option<Instant>>,
}

impl App {
    fn new() -> App {
        // The same place the C# version uses: %APPDATA%\TeachingMaterials, ~/.config/TeachingMaterials.
        let dir = dirs::config_dir().unwrap_or_else(|| ".".into()).join("TeachingMaterials");
        let settings = Settings::load(&dir);
        let store = store::Store::new(&dir);
        let library = settings.root.as_ref().map(|r| store.load(r));
        App {
            store,
            library: Mutex::new(library),
            settings: Mutex::new(settings),
            dir,
            index: Mutex::default(),
            relations: Mutex::default(),
            unsaved: AtomicBool::new(false),
            generation: AtomicU64::new(0),
            checking: AtomicBool::new(false),
            check_again: AtomicBool::new(false),
            touched: Mutex::default(),
        }
    }

    fn settings(&self) -> MutexGuard<'_, Settings> {
        self.settings.lock().unwrap()
    }

    fn library(&self) -> MutexGuard<'_, Option<Library>> {
        self.library.lock().unwrap()
    }

    /// The files changed: relations are out of date, the window should ask again.
    fn changed(&self, app: &AppHandle) {
        *self.relations.lock().unwrap() = None;
        self.unsaved.store(true, SeqCst);
        let _ = app.emit("changed", ());
    }

    /// Runs `f` with the open library and its relations.
    fn with<T>(&self, f: impl FnOnce(&Library, &Relations) -> T) -> Result<T> {
        let guard = self.library();
        let library = guard.as_ref().ok_or("no folder is open")?;
        let mut relations = self.relations.lock().unwrap();
        Ok(f(library, relations.get_or_insert_with(|| Relations::build(library))))
    }

    /// Changes something the user decides and works out the levels again.
    fn edit<T>(&self, f: impl FnOnce(&mut Library) -> T) -> Result<T> {
        let mut guard = self.library();
        let library = guard.as_mut().ok_or("no folder is open")?;
        let result = f(library);
        library.refresh();
        self.unsaved.store(true, SeqCst);
        Ok(result)
    }

    fn save(&self) -> Result<()> {
        if self.unsaved.swap(false, SeqCst)
            && let Some(library) = self.library().as_ref()
        {
            self.store.save(library).map_err(|e| {
                self.unsaved.store(true, SeqCst);
                e.to_string()
            })?;
        }
        Ok(())
    }

    fn save_settings(&self) -> Result<()> {
        self.settings().save(&self.dir).map_err(|e| e.to_string())
    }
}

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
struct Overview {
    settings: Settings,
    root: Option<PathBuf>,
    total: usize,
    missing: usize,
    review: usize,
    checking: bool,
    agreement: Agreement,
    basket: Vec<view::Row>,
    lessons: Vec<Lesson>,
    tags: Vec<String>,
    version: &'static str,
}

#[tauri::command]
fn names() -> view::Names {
    view::names()
}

#[tauri::command]
fn overview(app: State<App>) -> Overview {
    let settings = app.settings().clone();
    let empty = Overview {
        settings: settings.clone(),
        root: None,
        total: 0,
        missing: 0,
        review: 0,
        checking: app.checking.load(SeqCst),
        agreement: Agreement::default(),
        basket: Vec::new(),
        lessons: Vec::new(),
        tags: Vec::new(),
        version: env!("CARGO_PKG_VERSION"),
    };
    app.with(|l, r| {
        let mut tags: Vec<String> = l.entries.iter().flat_map(|e| e.edits.tags.iter().cloned()).collect();
        tags.sort();
        tags.dedup();
        let missing = l.entries.iter().filter(|e| e.status == Status::Missing).count();
        Overview {
            root: Some(l.root.clone()),
            total: l.entries.len() - missing,
            missing,
            review: review::queue(l).len(),
            agreement: l.agreement,
            basket: l.basket.iter().filter_map(|id| l.entry(id)).map(|e| view::row(e, r)).collect(),
            lessons: l.lessons.clone(),
            tags,
            ..empty_like(&empty)
        }
    })
    .unwrap_or(empty)
}

fn empty_like(o: &Overview) -> Overview {
    Overview { settings: o.settings.clone(), root: None, checking: o.checking, basket: Vec::new(), lessons: Vec::new(), tags: Vec::new(), ..*o }
}

#[derive(Serialize)]
struct Results {
    #[serde(flatten)]
    found: Found,
    total: usize,
    rows: Vec<view::Row>,
}

#[tauri::command]
fn search(app: State<App>, query: String, filters: Filters, sort: Sort, limit: usize) -> Result<Results> {
    app.with(|l, r| {
        let mut found = app.index.lock().unwrap().search(l, r, &query, &filters, sort);
        let ids = std::mem::take(&mut found.ids);
        Results { total: ids.len(), rows: ids.iter().take(limit).filter_map(|id| l.entry(id)).map(|e| view::row(e, r)).collect(), found }
    })
}

#[tauri::command]
fn detail(app: State<App>, id: String) -> Result<Option<view::Detail>> {
    app.with(|l, r| l.entry(&id).map(|e| view::detail(l, r, e)))
}

/// The ids of the materials to check, the most doubtful first.
#[tauri::command]
fn review_queue(app: State<App>) -> Result<Vec<String>> {
    app.with(|l, _| review::queue(l).into_iter().map(|q| q.0.id.clone()).collect())
}

/// Changes to the user's own classification. A field that is not there stays as it is.
#[derive(Deserialize)]
struct Patch {
    level: Option<LevelChoice>,
    types: Option<Vec<MaterialType>>,
    topics: Option<Vec<String>>,
    tags: Option<Vec<String>>,
    note: Option<String>,
    favorite: Option<bool>,
    rating: Option<u8>,
}

/// `level` null means: back to the level found by the app.
#[derive(Deserialize)]
struct LevelChoice {
    level: Option<Cefr>,
    max: Option<Cefr>,
}

#[tauri::command]
fn edit(app: State<App>, id: String, patch: Patch) -> Result<()> {
    app.edit(|l| {
        let Some(e) = l.entry_mut(&id) else { return };
        if let Some(c) = patch.level {
            (e.edits.level, e.edits.level_max) = (c.level, c.max.filter(|m| Some(*m) > c.level && c.level.is_some()));
        }
        // The same as found by the app: nothing to remember, so later improvements still apply.
        if let Some(t) = patch.types {
            let same = t.len() == e.analysis.types.len() && t.iter().all(|x| e.analysis.types.contains(x));
            e.edits.types = (!same).then_some(t);
        }
        if let Some(t) = patch.topics {
            let t: Vec<String> = t.into_iter().filter(|id| topics::by_id(id).is_some()).collect();
            let same = t.len() == e.analysis.topics.len() && t.iter().all(|x| e.analysis.has_topic(x));
            e.edits.topics = (!same).then_some(t);
        }
        if let Some(t) = patch.tags {
            e.edits.tags = t.into_iter().map(|t| t.trim().to_string()).filter(|t| !t.is_empty()).collect();
            e.edits.tags.dedup();
        }
        if let Some(n) = patch.note {
            e.edits.note = n;
        }
        if let Some(f) = patch.favorite {
            e.edits.favorite = f;
        }
        if let Some(r) = patch.rating {
            e.edits.rating = r.min(5);
        }
    })
}

#[tauri::command]
fn set_folder_level(app: State<App>, folder: String, level: Option<Cefr>) -> Result<()> {
    app.edit(|l| {
        l.set_rule(&folder, level.map(|x| (x, None)));
        // The same level set by hand on its files is not needed any more.
        for e in
            l.entries.iter_mut().filter(|e| level.is_some() && e.edits.level == level && e.edits.level_max.is_none() && model::same_folder(e.folder(), &folder))
        {
            e.edits.level = None;
        }
    })
}

#[tauri::command]
fn set_basket(app: State<App>, ids: Vec<String>) -> Result<()> {
    app.edit(|l| l.basket = ids)
}

#[tauri::command]
fn save_lesson(app: State<App>, name: String) -> Result<()> {
    app.edit(|l| {
        let lesson = Lesson { name: name.trim().into(), created: model::now_ms(), entries: l.basket.clone() };
        l.lessons.retain(|x| x.name != lesson.name);
        l.lessons.insert(0, lesson);
        l.basket.clear();
    })
}

#[tauri::command]
fn delete_lesson(app: State<App>, name: String) -> Result<()> {
    app.edit(|l| l.lessons.retain(|x| x.name != name))
}

#[tauri::command]
fn rows(app: State<App>, ids: Vec<String>) -> Result<Vec<view::Row>> {
    app.with(|l, r| ids.iter().filter_map(|id| l.entry(id)).map(|e| view::row(e, r)).collect())
}

/// Forgets files that are gone, with everything set on them.
#[tauri::command]
fn forget_missing(handle: AppHandle, app: State<App>) -> Result<()> {
    app.edit(|l| {
        l.entries.retain(|e| e.status != Status::Missing);
        let left: std::collections::HashSet<String> = l.entries.iter().map(|e| e.id.clone()).collect();
        l.basket.retain(|id| left.contains(id));
    })?;
    app.changed(&handle);
    Ok(())
}

#[tauri::command]
fn open(handle: AppHandle, app: State<App>, id: String) -> Result<()> {
    let (path, url) = app.with(|l, _| l.entry(&id).map(|e| (l.full_path(e), e.url.clone())))?.ok_or("unknown file")?;
    match url {
        Some(url) if url.starts_with("https://") => handle.opener().open_url(url, None::<&str>),
        _ if !path.is_file() => return Err("missing".into()),
        _ => handle.opener().open_path(path.to_string_lossy(), None::<&str>),
    }
    .map_err(|e| e.to_string())
}

#[tauri::command]
fn reveal(handle: AppHandle, app: State<App>, id: String) -> Result<()> {
    let path = app.with(|l, _| l.entry(&id).map(|e| l.full_path(e)))?.ok_or("unknown file")?;
    handle.opener().reveal_item_in_dir(path).map_err(|e| e.to_string())
}

/// Copies files to a folder the user picks. None when the user gave up.
#[tauri::command]
async fn copy_files(handle: AppHandle, ids: Vec<String>) -> Result<Option<lesson::Copied>> {
    let Some(target) = pick_folder(&handle).await else { return Ok(None) };
    let app = handle.state::<App>();
    let copied = app.with(|l, _| lesson::copy_to(l, &ids, &target))?.map_err(|e| e.to_string())?;
    // The teacher sees at once what is there; a folder that does not open is no failure of the copy.
    if copied.copied > 0 {
        let _ = handle.opener().open_path(target.to_string_lossy(), None::<&str>);
    }
    Ok(Some(copied))
}

async fn pick_folder(handle: &AppHandle) -> Option<PathBuf> {
    let handle = handle.clone();
    tauri::async_runtime::spawn_blocking(move || handle.dialog().file().blocking_pick_folder()).await.ok()??.into_path().ok()
}

#[tauri::command]
async fn choose_folder(handle: AppHandle) -> Result<bool> {
    let Some(root) = pick_folder(&handle).await else { return Ok(false) };
    use_folder(&handle, root)?;
    Ok(true)
}

#[tauri::command]
fn switch_folder(handle: AppHandle, app: State<App>, root: PathBuf) -> Result<()> {
    // Only folders the user chose before.
    if !app.settings().recent.contains(&root) {
        return Err("unknown folder".into());
    }
    use_folder(&handle, root)
}

fn use_folder(handle: &AppHandle, root: PathBuf) -> Result<()> {
    let app = handle.state::<App>();
    let root = store::normalize(&root);
    app.save()?;
    let library = app.store.load(&root);
    app.generation.fetch_add(1, SeqCst);
    *app.library() = Some(library);
    app.index.lock().unwrap().clear();
    {
        let mut s = app.settings();
        s.recent.retain(|r| *r != root);
        s.recent.insert(0, root.clone());
        s.recent.truncate(8);
        s.root = Some(root);
    }
    app.save_settings()?;
    app.changed(handle);
    worker::check(handle);
    Ok(())
}

#[tauri::command]
fn check(handle: AppHandle) {
    worker::check(&handle);
}

/// Changed settings. A field that is not there stays as it is.
#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct SettingsPatch {
    language: Option<String>,
    theme: Option<String>,
    media: Option<bool>,
    auto_check: Option<bool>,
    sort: Option<Sort>,
    filters_open: Option<bool>,
    saved: Option<Vec<SavedSearch>>,
}

#[tauri::command]
fn change_settings(handle: AppHandle, app: State<App>, patch: SettingsPatch) -> Result<()> {
    fn set<T>(value: &mut T, new: Option<T>) {
        if let Some(new) = new {
            *value = new;
        }
    }
    let recheck = {
        let mut s = app.settings();
        let media = s.media;
        set(&mut s.language, patch.language);
        set(&mut s.theme, patch.theme);
        set(&mut s.media, patch.media);
        set(&mut s.auto_check, patch.auto_check);
        set(&mut s.sort, patch.sort);
        set(&mut s.filters_open, patch.filters_open);
        set(&mut s.saved, patch.saved);
        s.media != media
    };
    app.save_settings()?;
    if recheck {
        worker::check(&handle);
    }
    Ok(())
}

fn main() {
    tauri::Builder::default()
        // Two windows writing the same library would lose edits.
        .plugin(tauri_plugin_single_instance::init(|app, _, _| {
            if let Some(w) = app.get_webview_window("main") {
                let _ = w.unminimize();
                let _ = w.set_focus();
            }
        }))
        .plugin(tauri_plugin_dialog::init())
        .plugin(tauri_plugin_opener::init())
        .manage(App::new())
        .setup(|app| {
            worker::start(app.handle());
            worker::check(app.handle());
            Ok(())
        })
        .invoke_handler(tauri::generate_handler![
            names,
            overview,
            search,
            detail,
            review_queue,
            edit,
            set_folder_level,
            set_basket,
            save_lesson,
            delete_lesson,
            rows,
            forget_missing,
            open,
            reveal,
            copy_files,
            choose_folder,
            switch_folder,
            check,
            change_settings
        ])
        .build(tauri::generate_context!())
        .expect("the window could not be opened")
        .run(|handle, event| {
            if let tauri::RunEvent::Exit = event {
                let _ = handle.state::<App>().save();
            }
        });
}
