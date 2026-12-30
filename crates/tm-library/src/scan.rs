//! Brings a library in line with its folder. New files are read; files whose size or time changed are hashed and read again
//! only when the content changed; moved files keep the user's edits; files that are gone are marked missing.
//!
//! The reading happens outside the library, in batches, so the library stays usable during a long first check:
//! `list` → `Library::plan` → for every batch `read` + `Library::merge` → `Library::finish`.

use crate::extract::{Extracted, extract};
use crate::model::{Entry, Library, Status, now_ms};
use serde::Serialize;
use sha2::{Digest, Sha256};
use std::collections::{HashMap, HashSet};
use std::io::Read;
use std::path::{Path, PathBuf};
use std::sync::atomic::{AtomicUsize, Ordering};
use tm_core::{Analysis, Document, FileKind, analyze, analyzer};

#[derive(Clone, Debug)]
pub struct Listed {
    pub path: String,
    pub full: PathBuf,
    pub kind: FileKind,
    pub size: u64,
    pub modified: i64,
}

/// A file to read, with the hash known from the last time.
#[derive(Clone, Debug)]
pub struct Job {
    file: Listed,
    known_hash: Option<String>,
}

pub enum Reading {
    /// Only the time changed.
    Same(Listed),
    Read(Listed, String, Extracted, Box<Analysis>),
    /// The file was found but could not be read; listed by its name.
    Failed(Listed, Option<String>, String, Box<Analysis>),
}

#[derive(Clone, Copy, Debug, Default, PartialEq, Eq, Serialize)]
pub struct Summary {
    pub added: usize,
    pub changed: usize,
    pub moved: usize,
    pub missing: usize,
    pub restored: usize,
    pub errors: usize,
}

/// What a check still has to do.
pub struct Plan {
    pub jobs: Vec<Job>,
    /// Entries whose file was not found: moved or missing.
    unseen: HashSet<String>,
    pub summary: Summary,
}

/// All files of the folder that belong in a library. None when the folder is not available (a drive not connected).
pub fn list(root: &Path, media: bool) -> Option<Vec<Listed>> {
    std::fs::read_dir(root).ok()?;
    let hidden = |name: &str| name.starts_with('.') || name.starts_with("~$") || name.to_lowercase().ends_with(".tmp");
    let mut files = Vec::new();
    for item in walkdir::WalkDir::new(root).into_iter().filter_entry(|e| e.depth() == 0 || !hidden(&e.file_name().to_string_lossy())).flatten() {
        let Some(kind) = FileKind::of(&item.file_name().to_string_lossy()).filter(|k| item.file_type().is_file() && (media || !k.is_media())) else {
            continue;
        };
        let (Ok(meta), Ok(relative)) = (item.metadata(), item.path().strip_prefix(root)) else { continue };
        let path = relative.iter().map(|p| p.to_string_lossy()).collect::<Vec<_>>().join("/");
        let modified = meta.modified().ok().and_then(|t| t.duration_since(std::time::UNIX_EPOCH).ok()).map_or(0, |d| d.as_millis() as i64);
        files.push(Listed { path, full: item.path().into(), kind, size: meta.len(), modified });
    }
    Some(files)
}

/// Reads a batch with a few threads (on a cloud drive every read may download the file), in the order given.
pub fn read(jobs: &[Job], done: impl Fn() + Sync) -> Vec<Reading> {
    let next = AtomicUsize::new(0);
    let mut results: Vec<(usize, Reading)> = std::thread::scope(|scope| {
        let workers: Vec<_> = (0..4)
            .map(|_| {
                scope.spawn(|| {
                    let mut out = Vec::new();
                    while let Some((i, job)) = Some(next.fetch_add(1, Ordering::Relaxed)).and_then(|i| Some((i, jobs.get(i)?))) {
                        out.push((i, read_one(job)));
                        done();
                    }
                    out
                })
            })
            .collect();
        workers.into_iter().flat_map(|w| w.join().unwrap_or_default()).collect()
    });
    results.sort_by_key(|r| r.0);
    results.into_iter().map(|r| r.1).collect()
}

fn read_one(job: &Job) -> Reading {
    let file = job.file.clone();
    let hash = match hash(&file) {
        Ok(h) => h,
        Err(e) => {
            let analysis = run(&file.path, file.kind, None, "");
            return Reading::Failed(file, None, e.to_string(), analysis);
        }
    };
    if job.known_hash.as_ref() == Some(&hash) {
        return Reading::Same(file);
    }
    match extract(&file.full) {
        Ok(x) => {
            let analysis = run(&file.path, file.kind, x.title.as_deref(), &x.text);
            Reading::Read(file, hash, x, analysis)
        }
        Err(e) => {
            let analysis = run(&file.path, file.kind, None, "");
            Reading::Failed(file, Some(hash), e, analysis)
        }
    }
}

fn run(path: &str, kind: FileKind, title: Option<&str>, text: &str) -> Box<Analysis> {
    Box::new(analyze(&Document { path, kind, title, text }))
}

/// The hash the C# version uses: SHA-256 of the content; for media "p:" and the first 64 KB with the length.
fn hash(file: &Listed) -> std::io::Result<String> {
    let mut source = std::fs::File::open(&file.full)?;
    let mut digest = Sha256::new();
    if file.kind.is_media() {
        let mut start = Vec::new();
        source.take(64 * 1024).read_to_end(&mut start)?;
        digest.update(&start);
        digest.update((file.size as i64).to_le_bytes());
        return Ok(format!("p:{}", crate::store::hex(&digest.finalize())));
    }
    std::io::copy(&mut source, &mut digest)?;
    Ok(crate::store::hex(&digest.finalize()))
}

impl Library {
    /// Compares the listed files with the entries. New rules are applied to the stored texts right away.
    pub fn plan(&mut self, files: Vec<Listed>) -> Plan {
        let mut summary = Summary::default();
        let index: HashMap<String, usize> = self.entries.iter().enumerate().map(|(i, e)| (key(&e.path), i)).collect();
        let mut unseen: HashSet<String> = self.entries.iter().map(|e| e.id.clone()).collect();
        let mut jobs = Vec::new();
        for file in files {
            let Some(e) = index.get(&key(&file.path)).map(|i| &mut self.entries[*i]) else {
                jobs.push(Job { file, known_hash: None });
                continue;
            };
            unseen.remove(&e.id);
            // The path decides the level and topics too; on Windows its case may have changed.
            e.path.clone_from(&file.path);
            if e.size != file.size || e.modified != file.modified || e.status == Status::Error {
                let known_hash = e.hash.clone().filter(|_| e.status != Status::Error);
                jobs.push(Job { file, known_hash });
            } else if e.status == Status::Missing {
                e.status = Status::Ok;
                summary.restored += 1;
            }
        }
        for e in self.entries.iter_mut().filter(|e| e.analyzer != analyzer::VERSION) {
            e.analysis = *run(&e.path, e.kind, e.title.as_deref(), &e.text);
            e.analyzer = analyzer::VERSION;
        }
        self.refresh();
        Plan { jobs, unseen, summary }
    }

    pub fn merge(&mut self, readings: Vec<Reading>, plan: &mut Plan) {
        let index: HashMap<String, usize> = self.entries.iter().enumerate().map(|(i, e)| (key(&e.path), i)).collect();
        for reading in readings {
            let (file, hash, result) = match reading {
                Reading::Same(file) => {
                    if let Some(i) = index.get(&key(&file.path)) {
                        let e = &mut self.entries[*i];
                        (e.modified, e.size) = (file.modified, file.size);
                        if e.status == Status::Missing {
                            plan.summary.restored += 1;
                        }
                        e.status = Status::Ok;
                    }
                    continue;
                }
                Reading::Read(file, hash, x, analysis) => (file, Some(hash), Ok((x, analysis))),
                Reading::Failed(file, hash, error, analysis) => (file, hash, Err((error, analysis))),
            };
            let position = index.get(&key(&file.path)).copied();
            // The same content as a file that disappeared: it was moved or renamed, and keeps its id and edits.
            let moved = if position.is_none() && hash.is_some() {
                self.entries.iter().position(|e| plan.unseen.contains(&e.id) && e.hash == hash && e.size == file.size)
            } else {
                None
            };
            let i = position.or(moved).unwrap_or_else(|| {
                self.entries.push(Entry { id: uuid::Uuid::new_v4().simple().to_string(), added: now_ms(), ..Default::default() });
                self.entries.len() - 1
            });
            let e = &mut self.entries[i];
            if moved.is_some() {
                plan.unseen.remove(&e.id);
                plan.summary.moved += 1;
            } else if result.is_err() {
                plan.summary.errors += 1;
            } else if position.is_some() {
                plan.summary.changed += 1;
            } else {
                plan.summary.added += 1;
            }
            (e.path, e.kind, e.size, e.modified, e.hash, e.analyzer) = (file.path, file.kind, file.size, file.modified, hash, analyzer::VERSION);
            match result {
                Ok((x, analysis)) => {
                    (e.status, e.error, e.analysis) = (Status::Ok, None, *analysis);
                    (e.text, e.title, e.pages, e.url, e.approximate) = (x.text, x.title, x.pages, x.url, x.approximate);
                }
                Err((error, analysis)) => {
                    (e.status, e.error, e.analysis) = (Status::Error, Some(error), *analysis);
                    e.text.clear();
                }
            }
        }
        self.refresh();
    }

    /// Marks what is left as missing and ends the check.
    pub fn finish(&mut self, plan: Plan) -> Summary {
        let mut summary = plan.summary;
        for e in self.entries.iter_mut().filter(|e| plan.unseen.contains(&e.id) && e.status != Status::Missing) {
            e.status = Status::Missing;
            summary.missing += 1;
        }
        self.entries.sort_by_cached_key(|e| e.path.to_lowercase());
        self.checked = Some(now_ms());
        self.refresh();
        summary
    }

    /// A whole check at once, for tests and tools. None when the folder is not available.
    pub fn check(&mut self, media: bool) -> Option<Summary> {
        let files = list(&self.root, media)?;
        let mut plan = self.plan(files);
        let readings = read(&plan.jobs, || {});
        self.merge(readings, &mut plan);
        Some(self.finish(plan))
    }
}

/// Windows paths are the same in upper and lower case.
fn key(path: &str) -> String {
    if cfg!(windows) { path.to_lowercase() } else { path.into() }
}
