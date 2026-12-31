use serde::{Deserialize, Serialize};
use std::collections::HashMap;
use std::path::{Path, PathBuf};
use tm_core::{Analysis, Cefr, FileKind, LevelSource, MaterialType, analyzer, level};

#[derive(Clone, Copy, Debug, Default, PartialEq, Eq, Serialize, Deserialize)]
pub enum Status {
    #[default]
    Ok,
    /// Not found at the last check. Kept, so edits are not lost while a drive is away.
    Missing,
    /// The file exists but its text could not be read; it is listed by its name.
    Error,
}

/// What the user set by hand. Wins over the analysis and survives changes, moves and renames of the file.
#[derive(Clone, Debug, Default, PartialEq, Serialize, Deserialize)]
#[serde(default)]
pub struct Edits {
    pub level: Option<Cefr>,
    pub level_max: Option<Cefr>,
    pub types: Option<Vec<MaterialType>>,
    pub topics: Option<Vec<String>>,
    pub tags: Vec<String>,
    pub note: String,
    pub favorite: bool,
    /// 1–5 stars given in the old version, 0 when not rated.
    pub rating: u8,
}

/// Where the level shown to the user comes from.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq, Serialize)]
pub enum Origin {
    #[default]
    Unknown,
    Manual,
    FolderRule,
    Name,
    Text,
    /// The same file elsewhere in the library has a stated level.
    Copy,
    Estimate,
}

/// Values worked out from the analysis, the edits and the folder rules. Not saved.
#[derive(Clone, Debug, Default)]
pub struct Effective {
    pub level: Option<Cefr>,
    pub level_max: Option<Cefr>,
    pub origin: Origin,
    pub confidence: f64,
    pub rule_folder: Option<String>,
    /// The level of the text itself, after the correction for this library.
    pub estimate: Option<(Cefr, Option<Cefr>)>,
}

#[derive(Clone, Debug, Default, Serialize, Deserialize)]
#[serde(default)]
pub struct Entry {
    /// Stays the same when the file is renamed or moved (lessons refer to it).
    pub id: String,
    /// Relative to the library folder, with '/' separators.
    pub path: String,
    pub kind: FileKind,
    pub size: u64,
    /// Last change, milliseconds since 1970.
    pub modified: i64,
    pub hash: Option<String>,
    pub status: Status,
    pub error: Option<String>,
    pub added: i64,
    pub url: Option<String>,
    pub title: Option<String>,
    pub pages: Option<u32>,
    /// The extracted text, so that search and new rules need not read the file again.
    pub text: String,
    /// Read from an old binary format, only roughly.
    pub approximate: bool,
    pub analyzer: u32,
    pub analysis: Analysis,
    pub edits: Edits,
    #[serde(skip)]
    pub now: Effective,
}

impl Entry {
    pub fn file_name(&self) -> &str {
        self.path.rsplit('/').next().unwrap_or(&self.path)
    }

    /// The file name without its extension.
    pub fn stem(&self) -> &str {
        self.file_name().rsplit_once('.').map_or(self.file_name(), |s| s.0)
    }

    /// The folder part of the path ("" for the library folder itself).
    pub fn folder(&self) -> &str {
        self.path.rsplit_once('/').map_or("", |s| s.0)
    }

    pub fn types(&self) -> &[MaterialType] {
        self.edits.types.as_deref().unwrap_or(&self.analysis.types)
    }

    pub fn topics(&self) -> Vec<&str> {
        match &self.edits.topics {
            Some(t) => t.iter().map(String::as_str).collect(),
            None => self.analysis.topics.iter().map(|t| t.id.as_str()).collect(),
        }
    }

    pub fn covers(&self, level: Cefr) -> bool {
        self.now.level.is_some_and(|low| (low..=self.now.level_max.unwrap_or(low)).contains(&level))
    }

    /// Levels apart; 0 when the ranges overlap.
    pub fn distance(&self, other: &Entry) -> Option<usize> {
        let (a, b) = (self.now.level?.index(), other.now.level?.index());
        let (a_max, b_max) = (self.now.level_max.map_or(a, Cefr::index), other.now.level_max.map_or(b, Cefr::index));
        Some(b.saturating_sub(a_max).max(a.saturating_sub(b_max)))
    }
}

/// A level for every file in a folder and below it, unless set by hand on the file.
#[derive(Clone, Debug, PartialEq, Eq, Serialize, Deserialize)]
pub struct FolderRule {
    pub folder: String,
    pub level: Cefr,
    pub level_max: Option<Cefr>,
}

/// A saved selection of materials.
#[derive(Clone, Debug, PartialEq, Eq, Serialize, Deserialize)]
pub struct Lesson {
    pub name: String,
    pub created: i64,
    pub entries: Vec<String>,
}

/// How well the estimate agrees with the levels stated in names or set by hand.
#[derive(Clone, Copy, Debug, Default, PartialEq, Serialize)]
pub struct Agreement {
    pub files: usize,
    /// The stated level is the estimated one, or inside the estimated range.
    pub exact: usize,
    /// At most one level apart (includes the exact ones).
    pub near: usize,
    /// Added to every score, so that the estimates suit this library.
    pub shift: f64,
}

#[derive(Clone, Debug, Default, Serialize, Deserialize)]
#[serde(default)]
pub struct Library {
    pub format: u32,
    pub root: PathBuf,
    pub checked: Option<i64>,
    pub entries: Vec<Entry>,
    pub rules: Vec<FolderRule>,
    /// Materials picked for the next lesson, in the order added.
    pub basket: Vec<String>,
    pub lessons: Vec<Lesson>,
    #[serde(skip)]
    pub agreement: Agreement,
}

/// References needed before the estimates are shifted to suit the library.
const MIN_REFERENCES: usize = 20;

impl Library {
    pub const FORMAT: u32 = 4;

    pub fn new(root: &Path) -> Library {
        Library { format: Self::FORMAT, root: root.into(), ..Default::default() }
    }

    pub fn entry(&self, id: &str) -> Option<&Entry> {
        self.entries.iter().find(|e| e.id == id)
    }

    pub fn entry_mut(&mut self, id: &str) -> Option<&mut Entry> {
        self.entries.iter_mut().find(|e| e.id == id)
    }

    pub fn full_path(&self, entry: &Entry) -> PathBuf {
        entry.path.split('/').fold(self.root.clone(), |p, part| p.join(part))
    }

    /// Sets or, with `level` None, removes the level of a folder.
    pub fn set_rule(&mut self, folder: &str, level: Option<(Cefr, Option<Cefr>)>) {
        self.rules.retain(|r| !same_folder(&r.folder, folder));
        if let Some((level, max)) = level {
            self.rules.push(FolderRule { folder: folder.into(), level, level_max: max.filter(|m| *m > level) });
        }
        self.refresh();
    }

    pub fn count_in(&self, folder: &str) -> usize {
        self.entries.iter().filter(|e| e.status != Status::Missing && inside(folder, e.folder())).count()
    }

    /// Every entry needs its own id: the list, the panel and the basket find materials by it. The catalogs of the C#
    /// versions 0.1 and 0.2 had no ids, so everything taken over from them shared an empty one, and every row of a
    /// list showed the same material. An empty or repeated id gets a new one; the basket and lessons keep only ids
    /// that still name one material.
    pub fn repair_ids(&mut self) -> usize {
        let mut seen = std::collections::HashSet::new();
        let mut shared = std::collections::HashSet::new();
        let mut repaired = 0;
        for e in &mut self.entries {
            if e.id.is_empty() || !seen.insert(e.id.clone()) {
                shared.insert(std::mem::take(&mut e.id));
                e.id = uuid::Uuid::new_v4().simple().to_string();
                seen.insert(e.id.clone());
                repaired += 1;
            }
        }
        if repaired > 0 {
            // A shared id named no single material; the first one that had it cannot be told from the others.
            let ok = |id: &String| !id.is_empty() && !shared.contains(id);
            for e in self.entries.iter_mut().filter(|e| shared.contains(&e.id)) {
                e.id = uuid::Uuid::new_v4().simple().to_string();
            }
            self.basket.retain(ok);
            for lesson in &mut self.lessons {
                lesson.entries.retain(ok);
            }
        }
        repaired
    }

    /// Works out the level of every entry again. Call after a check and after any edit.
    pub fn refresh(&mut self) {
        self.agreement = self.measure();
        let shift = self.agreement.shift;
        // The nearest (longest) folder wins.
        let mut rules: Vec<&FolderRule> = self.rules.iter().collect();
        rules.sort_by_key(|r| std::cmp::Reverse(r.folder.len()));
        for e in &mut self.entries {
            let estimate = e.analysis.score.map(|s| {
                let score = s + shift;
                let (level, range) = level::CURRENT.level_of(score);
                (range.map_or(level, |r| r.0), range.map(|r| r.1), analyzer::confidence(&e.analysis, score))
            });
            let mut now = Effective { estimate: estimate.map(|x| (x.0, x.1)), ..Default::default() };
            let rule = rules.iter().find(|r| inside(&r.folder, e.folder()));
            (now.level, now.level_max, now.origin, now.confidence) = if let Some(level) = e.edits.level {
                (Some(level), e.edits.level_max, Origin::Manual, 1.0)
            } else if let Some(r) = rule {
                now.rule_folder = Some(r.folder.clone());
                (Some(r.level), r.level_max, Origin::FolderRule, 1.0)
            } else {
                match e.analysis.level_source {
                    LevelSource::Path => (e.analysis.level, e.analysis.level_max, Origin::Name, 0.95),
                    LevelSource::Text => (e.analysis.level, e.analysis.level_max, Origin::Text, 0.85),
                    _ => estimate.map_or((None, None, Origin::Unknown, 0.0), |x| (Some(x.0), x.1, Origin::Estimate, x.2)),
                }
            };
            e.now = now;
        }
        let stated: HashMap<String, (Option<Cefr>, Option<Cefr>)> = self
            .entries
            .iter()
            .filter(|e| e.size > 0 && matches!(e.now.origin, Origin::Manual | Origin::FolderRule | Origin::Name))
            .filter_map(|e| Some((e.hash.clone()?, (e.now.level, e.now.level_max))))
            .collect();
        for e in self.entries.iter_mut().filter(|e| matches!(e.now.origin, Origin::Estimate | Origin::Unknown)) {
            if let Some(level) = e.hash.as_ref().and_then(|h| stated.get(h)) {
                (e.now.level, e.now.level_max) = *level;
                (e.now.origin, e.now.confidence) = (Origin::Copy, 0.9);
            }
        }
    }

    /// Compares the estimates with the stated levels. With enough of them, the median difference corrects the estimates:
    /// one teacher's B1 worksheets may all look like A2 to a model fitted on articles.
    fn measure(&self) -> Agreement {
        let references: Vec<(f64, Cefr, Cefr)> = self
            .entries
            .iter()
            .filter(|e| e.status == Status::Ok && !e.approximate)
            .filter_map(|e| {
                let (low, max) = if let Some(l) = e.edits.level {
                    (l, e.edits.level_max)
                } else if e.analysis.level_source == LevelSource::Path {
                    (e.analysis.level?, e.analysis.level_max)
                } else {
                    return None;
                };
                Some((e.analysis.score?, low, max.unwrap_or(low)))
            })
            .collect();
        let model = &level::CURRENT;
        let mut differences: Vec<f64> = references.iter().map(|(s, l, h)| (model.typical_score(*l) + model.typical_score(*h)) / 2.0 - s).collect();
        differences.sort_by(f64::total_cmp);
        let n = differences.len();
        let shift = if n < MIN_REFERENCES { 0.0 } else { (differences[n / 2] * n as f64 / (n as f64 + 20.0)).clamp(-1.0, 1.0) };
        let (mut exact, mut near) = (0, 0);
        for (score, low, high) in &references {
            let (level, range) = model.level_of(score + shift);
            let (a, b) = range.unwrap_or((level, level));
            let apart = low.index().saturating_sub(b.index()).max(a.index().saturating_sub(high.index()));
            exact += usize::from(apart == 0);
            near += usize::from(apart <= 1);
        }
        Agreement { files: n, exact, near, shift }
    }
}

pub fn same_folder(a: &str, b: &str) -> bool {
    a.to_lowercase() == b.to_lowercase()
}

/// `folder` is `parent` or below it.
pub fn inside(parent: &str, folder: &str) -> bool {
    let (parent, folder) = (parent.to_lowercase(), folder.to_lowercase());
    parent.is_empty() || folder == parent || folder.strip_prefix(&parent).is_some_and(|rest| rest.starts_with('/'))
}

pub fn now_ms() -> i64 {
    chrono::Utc::now().timestamp_millis()
}
