//! What the window shows: plain data for the UI.

use serde::Serialize;
use tm_core::{Cefr, MaterialType, exercises, topics};
use tm_library::relations::Relations;
use tm_library::review::{Doubt, doubt};
use tm_library::{Entry, Library, Origin, Status};

type Level = Option<(Cefr, Option<Cefr>)>;

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Row {
    id: String,
    name: String,
    folder: String,
    extension: String,
    level: Level,
    types: Vec<MaterialType>,
    topics: Vec<String>,
    pages: Option<u32>,
    favorite: bool,
    rating: u8,
    status: Status,
    has_key: bool,
    versions: usize,
}

pub fn row(e: &Entry, r: &Relations) -> Row {
    Row {
        id: e.id.clone(),
        name: e.stem().replace('_', " "),
        folder: e.folder().into(),
        extension: e.file_name().rsplit_once('.').map_or("", |s| s.1).to_uppercase(),
        level: e.now.level.map(|l| (l, e.now.level_max)),
        types: e.types().to_vec(),
        topics: e.topics().into_iter().map(String::from).collect(),
        pages: e.pages,
        favorite: e.edits.favorite,
        rating: e.edits.rating,
        status: e.status,
        has_key: r.key(&e.id).is_some(),
        versions: r.versions(&e.id).len() + r.copies(&e.id).len(),
    }
}

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Detail {
    #[serde(flatten)]
    row: Row,
    path: String,
    title: Option<String>,
    origin: Origin,
    /// The name or text that states the level.
    marker: Option<String>,
    rule_folder: Option<String>,
    /// Files in the same folder and below, for "use for the whole folder".
    in_folder: usize,
    estimate: Level,
    known_words: usize,
    words: usize,
    /// Shares of the words per level A1…C2 and of unlisted words.
    profile: Option<[f64; 7]>,
    size: u64,
    modified: i64,
    doubt: Option<Doubt>,
    exercises: Vec<String>,
    exam_part: Option<String>,
    language: Option<String>,
    tags: Vec<String>,
    note: String,
    online: bool,
    error: Option<String>,
    excerpt: String,
    key: Option<Row>,
    material: Option<Row>,
    copies: Vec<Row>,
    versions_list: Vec<Row>,
    similar: Vec<SimilarRow>,
}

/// A similar material and why it is one.
#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
pub struct SimilarRow {
    #[serde(flatten)]
    row: Row,
    /// Not `topics`: that is the row's own list.
    shared_topics: Vec<String>,
    same_level: bool,
    words: Vec<String>,
}

pub fn detail(library: &Library, r: &Relations, e: &Entry) -> Detail {
    let rows = |ids: &[String]| ids.iter().filter_map(|id| library.entry(id)).map(|e| row(e, r)).collect();
    let one = |id: Option<&String>| id.and_then(|id| library.entry(id)).map(|e| row(e, r));
    Detail {
        row: row(e, r),
        path: e.path.clone(),
        title: e.title.clone(),
        origin: e.now.origin,
        marker: e.analysis.level_marker.clone(),
        rule_folder: e.now.rule_folder.clone(),
        in_folder: library.count_in(e.folder()),
        estimate: e.now.estimate,
        known_words: e.analysis.known_words,
        words: e.analysis.word_count,
        profile: e.analysis.profile,
        size: e.size,
        modified: e.modified,
        doubt: doubt(e),
        exercises: e.analysis.exercises.clone(),
        exam_part: e.analysis.exam_part.clone(),
        language: e.analysis.language.clone(),
        tags: e.edits.tags.clone(),
        note: e.edits.note.clone(),
        online: e.url.is_some(),
        error: e.error.clone(),
        excerpt: excerpt(&e.text),
        key: one(r.key(&e.id)),
        material: one(r.material(&e.id)),
        copies: rows(r.copies(&e.id)),
        versions_list: rows(r.versions(&e.id)),
        similar: r
            .similar(library, e, 5)
            .into_iter()
            .map(|s| SimilarRow { row: row(s.entry, r), shared_topics: s.topics, same_level: s.same_level, words: s.words })
            .collect(),
    }
}

fn excerpt(text: &str) -> String {
    let lines: Vec<&str> = text.lines().map(str::trim).filter(|l| !l.is_empty()).take(40).collect();
    lines.join("\n").chars().take(1800).collect()
}

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Names {
    /// [id, English, Czech]
    types: Vec<(MaterialType, &'static str, &'static str)>,
    /// The fourth value is the category.
    topics: Vec<(&'static str, &'static str, &'static str, String)>,
    exercises: Vec<(&'static str, &'static str, &'static str)>,
}

pub fn names() -> Names {
    Names {
        types: MaterialType::ALL.into_iter().map(|t| (t, t.labels().0, t.labels().1)).collect(),
        topics: topics::ALL.iter().map(|t| (t.id, t.english, t.czech, format!("{:?}", t.category))).collect(),
        exercises: exercises::ALL.iter().map(|f| (f.id, f.english, f.czech)).collect(),
    }
}
