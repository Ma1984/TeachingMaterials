//! One gzip-compressed JSON file per library folder. The previous version is kept as .bak.
//!
//! The C# versions (up to 0.3) keep their catalog in "<hash>.catalog.json.gz"; it is read once, when the folder has no
//! library yet, and never changed, so the old app keeps working.

use crate::model::{Edits, Entry, FolderRule, Lesson, Library, Status};
use flate2::{Compression, read::GzDecoder, write::GzEncoder};
use serde::Deserialize;
use sha2::{Digest, Sha256};
use std::fs;
use std::io::{self, BufReader, BufWriter, Write};
use std::path::{Path, PathBuf};
use tm_core::{Cefr, FileKind, MaterialType};

pub struct Store {
    dir: PathBuf,
}

impl Store {
    /// `dir`: the app's data folder (%APPDATA%\TeachingMaterials or ~/.config/TeachingMaterials).
    pub fn new(dir: &Path) -> Store {
        Store { dir: dir.join("Catalogs") }
    }

    fn file(&self, root: &Path, kind: &str) -> PathBuf {
        let mut key = root.to_string_lossy().into_owned();
        if cfg!(windows) {
            key = key.to_uppercase();
        }
        let hash = hex(&Sha256::digest(key.as_bytes()));
        self.dir.join(format!("{}.{kind}.json.gz", &hash[..16]))
    }

    /// The saved library of a folder, else the catalog of the old version, else an empty library.
    pub fn load(&self, root: &Path) -> Library {
        let path = self.file(root, "library");
        let mut library = [path.clone(), backup(&path)]
            .iter()
            .find_map(|f| read::<Library>(f))
            .or_else(|| {
                let old = self.file(root, "catalog");
                [old.clone(), backup(&old)].iter().find_map(|f| read::<OldCatalog>(f)).map(|c| c.convert(root))
            })
            .unwrap_or_else(|| Library::new(root));
        library.root = root.into();
        library.format = Library::FORMAT;
        let repaired = library.repair_ids() > 0;
        library.refresh();
        // Kept at once, so that the new ids hold from now on (the previous file stays as .bak).
        if repaired {
            let _ = self.save(&library);
        }
        library
    }

    /// Writes a temporary file, keeps the previous library as .bak, then replaces it.
    pub fn save(&self, library: &Library) -> io::Result<()> {
        fs::create_dir_all(&self.dir)?;
        let path = self.file(&library.root, "library");
        let temp = path.with_extension("tmp");
        let mut out = GzEncoder::new(BufWriter::new(fs::File::create(&temp)?), Compression::fast());
        serde_json::to_writer(&mut out, library)?;
        let mut file = out.finish()?;
        file.flush()?;
        file.get_ref().sync_all()?;
        drop(file);
        if path.exists() {
            fs::copy(&path, backup(&path))?;
        }
        fs::rename(&temp, &path)
    }
}

fn backup(path: &Path) -> PathBuf {
    let mut name = path.as_os_str().to_owned();
    name.push(".bak");
    name.into()
}

fn read<T: for<'de> Deserialize<'de>>(path: &Path) -> Option<T> {
    serde_json::from_reader(BufReader::new(GzDecoder::new(fs::File::open(path).ok()?))).ok()
}

pub(crate) fn hex(bytes: &[u8]) -> String {
    bytes.iter().map(|b| format!("{b:02x}")).collect()
}

/// The full path without a trailing separator, as the old version wrote it.
pub fn normalize(root: &Path) -> PathBuf {
    let full = std::path::absolute(root).unwrap_or_else(|_| root.into());
    full.components().collect()
}

// ---- The catalog of the C# version ----

#[derive(Deserialize, Default)]
#[serde(rename_all = "PascalCase", default)]
struct OldCatalog {
    entries: Vec<OldEntry>,
    folder_rules: Vec<OldRule>,
    basket: Vec<String>,
    lesson_sets: Vec<OldSet>,
}

#[derive(Deserialize, Default)]
#[serde(rename_all = "PascalCase", default)]
struct OldEntry {
    id: String,
    relative_path: String,
    size: u64,
    last_write_utc: String,
    hash: Option<String>,
    status: String,
    added_utc: String,
    url: Option<String>,
    property_title: Option<String>,
    text: Option<String>,
    analysis: Option<OldAnalysis>,
    edits: Option<OldEdits>,
}

#[derive(Deserialize, Default)]
#[serde(rename_all = "PascalCase", default)]
struct OldAnalysis {
    page_count: Option<u32>,
}

#[derive(Deserialize, Default)]
#[serde(rename_all = "PascalCase", default)]
struct OldEdits {
    level: Option<Cefr>,
    level_max: Option<Cefr>,
    types: Option<Vec<MaterialType>>,
    tags: Vec<String>,
    note: Option<String>,
    favorite: bool,
    rating: u8,
}

#[derive(Deserialize)]
#[serde(rename_all = "PascalCase")]
struct OldRule {
    folder: String,
    level: Cefr,
    level_max: Option<Cefr>,
}

#[derive(Deserialize, Default)]
#[serde(rename_all = "PascalCase", default)]
struct OldSet {
    name: String,
    created_utc: String,
    entry_ids: Vec<String>,
}

fn milliseconds(date: &str) -> i64 {
    chrono::DateTime::parse_from_rfc3339(date).map_or(0, |d| d.timestamp_millis())
}

impl OldCatalog {
    fn convert(self, root: &Path) -> Library {
        let entries = self
            .entries
            .into_iter()
            .map(|e| {
                let edits = e.edits.unwrap_or_default();
                // `analyzer` stays 0: the next check runs the new rules on the stored text, without reading the file.
                Entry {
                    kind: FileKind::of(&e.relative_path).unwrap_or_default(),
                    approximate: [".doc", ".dot", ".ppt", ".pps", ".xls"].iter().any(|x| e.relative_path.to_lowercase().ends_with(x)),
                    id: e.id,
                    path: e.relative_path,
                    size: e.size,
                    modified: milliseconds(&e.last_write_utc),
                    hash: e.hash,
                    status: match e.status.as_str() {
                        "Missing" => Status::Missing,
                        "Error" => Status::Error,
                        _ => Status::Ok,
                    },
                    added: milliseconds(&e.added_utc),
                    url: e.url,
                    title: e.property_title,
                    pages: e.analysis.and_then(|a| a.page_count),
                    text: e.text.unwrap_or_default().replace("\r\n", "\n"),
                    edits: Edits {
                        level: edits.level,
                        level_max: edits.level_max,
                        types: edits.types,
                        topics: None,
                        tags: edits.tags,
                        note: edits.note.unwrap_or_default(),
                        favorite: edits.favorite,
                        rating: edits.rating,
                    },
                    ..Default::default()
                }
            })
            .collect();
        Library {
            entries,
            rules: self.folder_rules.into_iter().map(|r| FolderRule { folder: r.folder, level: r.level, level_max: r.level_max }).collect(),
            basket: self.basket,
            lessons: self.lesson_sets.into_iter().map(|s| Lesson { name: s.name, created: milliseconds(&s.created_utc), entries: s.entry_ids }).collect(),
            ..Library::new(root)
        }
    }
}
