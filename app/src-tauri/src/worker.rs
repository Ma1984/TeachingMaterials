//! Work in the background: checking the folder, following its changes, saving.

use crate::App;
use notify::{RecommendedWatcher, RecursiveMode, Watcher};
use serde::Serialize;
use std::sync::atomic::Ordering::SeqCst;
use std::time::{Duration, Instant};
use tauri::{AppHandle, Emitter, Manager};
use tm_library::scan;

/// Files read before the library is updated and shown.
const BATCH: usize = 24;
/// Changes in the folder are left to settle: Office and Drive write a file in several steps.
const QUIET: Duration = Duration::from_secs(4);
/// Network drives often report no changes, so the folder is also checked from time to time.
const REGULAR: Duration = Duration::from_secs(600);

#[derive(Clone, Serialize)]
#[serde(tag = "state", rename_all = "camelCase")]
enum Progress {
    Listing,
    Reading {
        done: usize,
        total: usize,
    },
    Done {
        summary: scan::Summary,
        total: usize,
    },
    /// The drive or folder is not there; the saved library stays as it is.
    Unavailable,
}

/// Starts a check, or asks for another one when a check is running.
pub fn check(app: &AppHandle) {
    let state = app.state::<App>();
    state.check_again.store(true, SeqCst);
    if state.checking.swap(true, SeqCst) {
        return;
    }
    let app = app.clone();
    std::thread::spawn(move || {
        let state = app.state::<App>();
        while state.check_again.swap(false, SeqCst) {
            run(&app);
        }
        state.checking.store(false, SeqCst);
        // Asked for just before the flag was cleared.
        if state.check_again.load(SeqCst) {
            check(&app);
        }
    });
}

fn run(app: &AppHandle) {
    let state = app.state::<App>();
    let media = state.settings().media;
    let (root, generation) = match state.library().as_ref() {
        Some(l) => (l.root.clone(), state.generation.load(SeqCst)),
        None => return,
    };
    let report = |p: Progress| {
        if state.generation.load(SeqCst) == generation {
            let _ = app.emit("progress", p);
        }
    };
    report(Progress::Listing);
    let files = scan::list(&root, media);
    let mut guard = state.library();
    let Some(library) = guard.as_mut().filter(|_| state.generation.load(SeqCst) == generation) else { return };
    // A drive that is mounted but empty (Google Drive signed out) must not mark everything missing.
    let Some(files) = files.filter(|f| !f.is_empty() || library.entries.is_empty()) else {
        drop(guard);
        return report(Progress::Unavailable);
    };
    let mut plan = library.plan(files);
    drop(guard);
    state.changed(app);
    let jobs = std::mem::take(&mut plan.jobs);
    let done = std::sync::atomic::AtomicUsize::new(0);
    for batch in jobs.chunks(BATCH) {
        let readings = scan::read(batch, || {
            let n = done.fetch_add(1, SeqCst) + 1;
            report(Progress::Reading { done: n, total: jobs.len() });
        });
        let mut guard = state.library();
        let Some(library) = guard.as_mut().filter(|_| state.generation.load(SeqCst) == generation) else { return };
        library.merge(readings, &mut plan);
        drop(guard);
        state.changed(app);
    }
    let mut guard = state.library();
    let Some(library) = guard.as_mut().filter(|_| state.generation.load(SeqCst) == generation) else { return };
    let summary = library.finish(plan);
    let total = library.entries.len();
    drop(guard);
    state.changed(app);
    report(Progress::Done { summary, total });
}

/// Saves changes about once a second and starts checks when the folder changes.
pub fn start(app: &AppHandle) {
    let app = app.clone();
    std::thread::spawn(move || {
        let state = app.state::<App>();
        let mut watched: Option<(std::path::PathBuf, Option<RecommendedWatcher>)> = None;
        let mut last_check = Instant::now();
        loop {
            std::thread::sleep(Duration::from_secs(1));
            if let Err(e) = state.save() {
                let _ = app.emit("problem", e);
            }
            let settings = state.settings().clone();
            let root = settings.root.filter(|_| settings.auto_check);
            if watched.as_ref().map(|w| &w.0) != root.as_ref() {
                last_check = Instant::now();
                watched = root.map(|root| {
                    let handle = app.clone();
                    let watcher = notify::recommended_watcher(move |event: notify::Result<notify::Event>| {
                        if event.is_ok_and(|e| !e.kind.is_access()) {
                            *handle.state::<App>().touched.lock().unwrap() = Some(Instant::now());
                        }
                    })
                    .and_then(|mut w| w.watch(&root, RecursiveMode::Recursive).map(|()| w));
                    (root, watcher.ok())
                });
            }
            let settled = {
                let mut touched = state.touched.lock().unwrap();
                let settled = touched.is_some_and(|t| t.elapsed() >= QUIET);
                if settled {
                    *touched = None;
                }
                settled
            };
            if watched.is_some() && !state.checking.load(SeqCst) && (settled || last_check.elapsed() >= REGULAR) {
                last_check = Instant::now();
                check(&app);
            }
        }
    });
}
