//! Search in everyday words: "B1 hra jídlo", "6. třída písemka minulý čas", "speaking cards travel".
//!
//! Levels, kinds and topics are recognized in Czech and English; what is left is looked up in the names and texts.
//! "In quotes" is always looked up as written, -word excludes, and folder:, tag: and ext: narrow the search.

use crate::model::{Entry, Library, Status};
use crate::relations::Relations;
use regex::Regex;
use serde::{Deserialize, Serialize};
use std::collections::{BTreeMap, HashMap};
use std::sync::LazyLock;
use tm_core::{Cefr, FileKind, MaterialType, exercises, markers, text, topics};

#[derive(Clone, Debug, PartialEq, Eq, Serialize)]
#[serde(tag = "kind", content = "value")]
pub enum Meaning {
    Level(Cefr, Option<Cefr>),
    Type(MaterialType),
    Topic(String),
    Exercise(String),
    Favorite,
    Duplicates,
    Missing,
    Folder(String),
    Tag(String),
    Extension(String),
    Words(String),
    Phrase(String),
    Without(String),
    NoLevel,
    Language(String),
    Kind(FileKind),
    Unreadable,
    /// At least this many stars.
    Rating(u8),
}

/// What is ticked in the panel of filters. Values of one filter are alternatives; different filters must all match.
#[derive(Clone, Debug, Default, PartialEq, Eq, Serialize, Deserialize)]
#[serde(default, rename_all = "camelCase")]
pub struct Filters {
    pub levels: Vec<Cefr>,
    pub no_level: bool,
    pub types: Vec<MaterialType>,
    pub topics: Vec<String>,
    pub exercises: Vec<String>,
    pub tags: Vec<String>,
    /// Codes ("en"); "?" for files without a known language.
    pub languages: Vec<String>,
    pub kinds: Vec<FileKind>,
    /// This folder and what is below it.
    pub folder: Option<String>,
    pub favorite: bool,
    pub duplicates: bool,
    pub unreadable: bool,
    pub missing: bool,
    pub rating: u8,
}

impl Filters {
    fn meanings(&self) -> Vec<Meaning> {
        let mut out: Vec<Meaning> = Vec::new();
        out.extend(self.levels.iter().map(|l| Meaning::Level(*l, None)));
        out.extend(self.types.iter().map(|t| Meaning::Type(*t)));
        out.extend(self.topics.iter().cloned().map(Meaning::Topic));
        out.extend(self.exercises.iter().cloned().map(Meaning::Exercise));
        out.extend(self.tags.iter().cloned().map(Meaning::Tag));
        out.extend(self.languages.iter().cloned().map(Meaning::Language));
        out.extend(self.kinds.iter().map(|k| Meaning::Kind(*k)));
        out.extend(self.folder.iter().cloned().map(Meaning::Folder));
        let flags = [
            (self.no_level, Meaning::NoLevel),
            (self.favorite, Meaning::Favorite),
            (self.duplicates, Meaning::Duplicates),
            (self.unreadable, Meaning::Unreadable),
            (self.missing, Meaning::Missing),
            (self.rating > 0, Meaning::Rating(self.rating)),
        ];
        out.extend(flags.into_iter().filter(|f| f.0).map(|f| f.1));
        out
    }
}

#[derive(Clone, Copy, Debug, Default, PartialEq, Eq, Serialize, Deserialize)]
pub enum Sort {
    /// The best match; without a question the newest.
    #[default]
    Best,
    Newest,
    Name,
    Level,
    Rating,
    Folder,
}

/// A part of the query and what it was understood as.
#[derive(Clone, Debug, PartialEq, Eq, Serialize)]
pub struct Part {
    /// As typed, to take it out of the query again.
    pub typed: String,
    #[serde(flatten)]
    pub meaning: Meaning,
}

/// Words for each kind. Fewer than the rules for file names: "words" in a query is more likely a word to look up.
static TYPES: LazyLock<Vec<(MaterialType, Regex)>> = LazyLock::new(|| {
    use MaterialType::*;
    [
        (Test, "testy?|tests|quiz(?:zes)?|kvizy?|pisemk[ayu]|pisemky|zkousk[ay]|proverk[ay]"),
        (Game, "games?|hr[ayu]|board games?|deskov[ae] hr[ay]|bingo|pexes[oa]|domino"),
        (Grammar, "grammar|gramatik[ayu]"),
        (Vocabulary, "vocabulary|vocab|slovicka|slovni zasoba"),
        (Reading, "reading|cteni"),
        (Listening, "listening|poslech(?:y)?"),
        (Writing, "writing|psani|sloh"),
        (Speaking, "speaking|mluveni|konverzace|conversation|discussion|diskuze|diskuse"),
        (Pronunciation, "pronunciation|vyslovnost"),
        (Worksheet, "worksheets?|pracovni listy?|handouts?|cviceni|exercises?"),
        (LessonPlan, "lesson plans?|priprav[ay](?: na hodinu)?|metodika"),
        (Flashcards, "flash ?cards?|kartick[ya]"),
        (Song, "songs?|pisnick[ay]|pisne|pisen"),
        (Presentation, "presentations?|prezentace|powerpointy?"),
        (ExamPrep, "exam practice|exam preparation|priprava na zkousk[uy]"),
        (AnswerKey, "answer keys?|klice?|reseni"),
    ]
    .into_iter()
    .map(|(t, p)| (t, whole(p)))
    .collect()
});

static SPECIAL: LazyLock<Vec<(Meaning, Regex)>> = LazyLock::new(|| {
    vec![
        (Meaning::Favorite, whole("oblibene|favou?rites?|favou?rite")),
        (Meaning::Duplicates, whole("duplicity|kopie|duplicates|copies")),
        (Meaning::Missing, whole("chybejici|missing")),
    ]
});

fn whole(pattern: &str) -> Regex {
    Regex::new(&format!("^(?:{pattern})$")).unwrap()
}

/// At most this many words form one term.
const LONGEST: usize = 6;

pub fn parse(query: &str) -> Vec<Part> {
    let mut parts = Vec::new();
    let mut words: Vec<String> = Vec::new();
    for token in split(query) {
        let special = special_token(&token);
        if let Some(meaning) = special {
            understand(&words, &mut parts);
            words.clear();
            parts.push(Part { typed: token, meaning });
        } else {
            words.push(token);
        }
    }
    understand(&words, &mut parts);
    parts
}

fn special_token(token: &str) -> Option<Meaning> {
    if let Some(phrase) = token.strip_prefix('"') {
        return Some(Meaning::Phrase(phrase.trim_end_matches('"').trim().into()));
    }
    if let Some(word) = token.strip_prefix('-').filter(|w| w.chars().any(char::is_alphanumeric)) {
        return Some(Meaning::Without(word.into()));
    }
    let (key, value) = token.split_once(':').filter(|s| !s.1.is_empty())?;
    let value = value.trim_matches('"').to_string();
    match text::fold(key).as_str() {
        "folder" | "slozka" => Some(Meaning::Folder(value.replace('\\', "/").trim_matches('/').into())),
        "tag" | "stitek" => Some(Meaning::Tag(value)),
        "lang" | "jazyk" => Some(Meaning::Language(value.to_lowercase())),
        // "type:game", "level:a2" of the old version: the plain word means the same.
        "level" | "uroven" | "type" | "typ" | "topic" | "tema" => meaning(&value),
        "ext" | "format" => Some(Meaning::Extension(value.trim_start_matches('.').to_lowercase())),
        _ => None,
    }
}

/// The longest terms win: "past simple" is a topic, not the word "past" and the word "simple".
fn understand(words: &[String], parts: &mut Vec<Part>) {
    let mut i = 0;
    while i < words.len() {
        let found = (1..=LONGEST.min(words.len() - i)).rev().find_map(|n| {
            let typed = words[i..i + n].join(" ");
            meaning(&typed).map(|m| (n, Part { typed, meaning: m }))
        });
        let (n, part) = found.unwrap_or_else(|| (1, Part { typed: words[i].clone(), meaning: Meaning::Words(words[i].clone()) }));
        // Punctuation alone says nothing.
        if !matches!(&part.meaning, Meaning::Words(w) if !w.chars().any(char::is_alphanumeric)) {
            parts.push(part);
        }
        i += n;
    }
}

fn meaning(typed: &str) -> Option<Meaning> {
    let folded = text::fold(typed);
    let term = folded.trim_matches(|c: char| !c.is_alphanumeric());
    // "PET" in capitals is the exam, "pet" an animal.
    let topic = topics::by_query(if typed == "PET" { "b1 preliminary" } else { term });
    if let Some(m) = markers::in_name(typed).filter(|m| text::fold(&m.evidence).trim_matches(|c: char| !c.is_alphanumeric()) == term) {
        // An exam is better found as a topic than as its level.
        if topic.is_none() {
            return Some(Meaning::Level(m.level, m.max));
        }
    }
    if let Some((m, _)) = SPECIAL.iter().find(|s| s.1.is_match(term)) {
        return Some(m.clone());
    }
    if let Some((t, _)) = TYPES.iter().find(|t| t.1.is_match(term)) {
        return Some(Meaning::Type(*t));
    }
    if let Some(id) = topic {
        return Some(Meaning::Topic(id.into()));
    }
    exercises::by_query(term).map(|id| Meaning::Exercise(id.into()))
}

/// Splits at spaces; "quoted phrases" and folder:"quoted values" stay together, with their quotes.
fn split(query: &str) -> Vec<String> {
    let mut tokens = vec![String::new()];
    let mut quoted = false;
    for c in query.chars() {
        if c == '"' {
            quoted = !quoted;
        }
        if c.is_whitespace() && !quoted || c == ',' && !quoted {
            tokens.push(String::new());
        } else {
            tokens.last_mut().unwrap().push(c);
        }
    }
    tokens.retain(|t| !t.is_empty());
    tokens
}

/// Folded texts of the entries, kept between searches.
#[derive(Default)]
pub struct Index {
    entries: HashMap<String, Folded>,
}

struct Folded {
    stamp: (i64, String),
    name: String,
    labels: String,
    text: String,
}

/// The results, and for every filter the number of files each of its values would give with the other filters as they are.
#[derive(Default, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Found {
    pub parts: Vec<Part>,
    /// Ids in the order asked for.
    pub ids: Vec<String>,
    pub levels: Vec<(Cefr, usize)>,
    pub no_level: usize,
    pub types: Vec<(MaterialType, usize)>,
    pub topics: Vec<(String, usize)>,
    pub exercises: Vec<(String, usize)>,
    pub tags: Vec<(String, usize)>,
    pub languages: Vec<(String, usize)>,
    pub kinds: Vec<(FileKind, usize)>,
    /// Folders right inside the chosen one.
    pub folders: Vec<(String, usize)>,
    pub favorites: usize,
    pub rated: usize,
    pub duplicates: usize,
    pub unreadable: usize,
    /// Missing files in the whole library.
    pub missing: usize,
}

/// Values of one group are alternatives ("test hra" finds both); the groups must all match. Grammar and themes are
/// separate groups: "minulý čas jídlo" is a past simple exercise about food.
const GROUPS: usize = 10;

fn group(m: &Meaning) -> Option<usize> {
    Some(match m {
        Meaning::Level(..) | Meaning::NoLevel => 0,
        Meaning::Type(_) => 1,
        Meaning::Topic(id) => topic_group(id),
        Meaning::Exercise(_) => 5,
        Meaning::Extension(_) | Meaning::Kind(_) => 6,
        Meaning::Tag(_) => 7,
        Meaning::Language(_) => 8,
        Meaning::Folder(_) => 9,
        _ => return None,
    })
}

fn topic_group(id: &str) -> usize {
    match topics::by_id(id).map(|t| t.category) {
        Some(topics::Category::Grammar) => 2,
        Some(topics::Category::Exam) => 3,
        _ => 4,
    }
}

impl Index {
    pub fn clear(&mut self) {
        self.entries.clear();
    }

    pub fn search(&mut self, library: &Library, relations: &Relations, query: &str, filters: &Filters, sort: Sort) -> Found {
        self.entries.retain(|id, _| library.entry(id).is_some());
        let typed = parse(query);
        let ticked = filters.meanings().into_iter().map(|meaning| Part { typed: String::new(), meaning });
        let parts: Vec<Part> = typed.iter().cloned().chain(ticked).collect();
        let wants_missing = parts.iter().any(|p| p.meaning == Meaning::Missing);
        let wants_key = parts.iter().any(|p| p.meaning == Meaning::Type(MaterialType::AnswerKey));
        let asked: [bool; GROUPS] = std::array::from_fn(|g| parts.iter().any(|p| group(&p.meaning) == Some(g)));
        let mut hits: Vec<(f64, &Entry)> = Vec::new();
        // For every group: the entries that pass all the others.
        let mut open: [Vec<&Entry>; GROUPS] = Default::default();
        for e in library.entries.iter().filter(|e| wants_missing == (e.status == Status::Missing)) {
            let folded = self.folded(e);
            let mut score = 0.0;
            let mut best = [None::<f64>; GROUPS];
            let mut ok = true;
            for part in &parts {
                let s = matches(e, folded, relations, part);
                match (group(&part.meaning), s) {
                    (Some(g), s) => best[g] = best[g].into_iter().chain(s).max_by(f64::total_cmp),
                    (None, Some(s)) => score += s,
                    (None, None) => ok = false,
                }
            }
            if !ok {
                continue;
            }
            let failed: Vec<usize> = (0..GROUPS).filter(|g| asked[*g] && best[*g].is_none()).collect();
            for (g, list) in open.iter_mut().enumerate() {
                if failed.iter().all(|f| *f == g) {
                    list.push(e);
                }
            }
            if !failed.is_empty() {
                continue;
            }
            score += best.iter().flatten().sum::<f64>();
            score += if e.edits.favorite { 1.5 } else { 0.0 } + f64::from(e.edits.rating) * 0.2;
            // The test before its key.
            score -= if !wants_key && e.types().contains(&MaterialType::AnswerKey) { 1.0 } else { 0.0 };
            hits.push((score, e));
        }
        order(&mut hits, if sort == Sort::Best && typed.is_empty() { Sort::Newest } else { sort });
        let count = |test: &dyn Fn(&Entry) -> bool| hits.iter().filter(|h| test(h.1)).count();
        let topics = [2, 3, 4].into_iter().flat_map(|g| {
            let ids = open[g].iter().flat_map(|e| e.topics()).filter(move |id| topic_group(id) == g).map(String::from);
            tally(ids.collect::<Vec<_>>().into_iter())
        });
        let inside = filters.folder.as_deref().unwrap_or("");
        Found {
            levels: Cefr::ALL.into_iter().map(|l| (l, open[0].iter().filter(|e| e.covers(l)).count())).collect(),
            no_level: open[0].iter().filter(|e| e.now.level.is_none()).count(),
            types: tally(open[1].iter().flat_map(|e| e.types().iter().copied())),
            topics: topics.collect(),
            exercises: tally(open[5].iter().flat_map(|e| e.analysis.exercises.iter().cloned())),
            tags: tally(open[7].iter().flat_map(|e| e.edits.tags.iter().cloned())),
            languages: tally(open[8].iter().map(|e| language(e).to_string())),
            kinds: tally(open[6].iter().map(|e| e.kind)),
            folders: {
                let mut list = tally(open[9].iter().filter_map(|e| child_folder(inside, e.folder())));
                list.sort_by_key(|f| f.0.to_lowercase());
                list
            },
            favorites: count(&|e| e.edits.favorite),
            rated: count(&|e| e.edits.rating > 0),
            duplicates: count(&|e| is_duplicate(relations, e)),
            unreadable: count(&|e| e.status == Status::Error),
            missing: library.entries.iter().filter(|e| e.status == Status::Missing).count(),
            ids: hits.iter().map(|h| h.1.id.clone()).collect(),
            parts: typed,
        }
    }

    fn folded(&mut self, e: &Entry) -> &Folded {
        let stamp = (e.modified, format!("{}|{}|{:?}", e.path, e.edits.note, e.edits.tags));
        let stale = self.entries.get(&e.id).is_none_or(|f| f.stamp != stamp);
        if stale {
            let labels = format!("{} {} {}", e.edits.tags.join(" "), e.edits.note, e.title.as_deref().unwrap_or(""));
            let f = Folded {
                stamp,
                name: text::fold(&tm_core::names::split_camel_case(&e.path)).replace('_', " "),
                labels: text::fold(&labels),
                text: text::fold(&e.text),
            };
            self.entries.insert(e.id.clone(), f);
        }
        &self.entries[&e.id]
    }
}

fn order(hits: &mut [(f64, &Entry)], sort: Sort) {
    use std::cmp::Reverse;
    let name = |e: &Entry| (e.stem().to_lowercase(), e.path.clone());
    match sort {
        Sort::Best => hits.sort_by(|a, b| b.0.total_cmp(&a.0).then_with(|| name(a.1).cmp(&name(b.1)))),
        Sort::Newest => hits.sort_by_cached_key(|h| (Reverse(h.1.modified), name(h.1))),
        Sort::Name => hits.sort_by_cached_key(|h| name(h.1)),
        // Files without a level come last.
        Sort::Level => hits.sort_by_cached_key(|h| (h.1.now.level.is_none(), h.1.now.level, h.1.now.level_max, name(h.1))),
        Sort::Rating => hits.sort_by_cached_key(|h| (Reverse(h.1.edits.rating), Reverse(h.1.edits.favorite), name(h.1))),
        Sort::Folder => hits.sort_by_cached_key(|h| h.1.path.to_lowercase()),
    }
}

fn language(e: &Entry) -> &str {
    e.analysis.language.as_deref().unwrap_or("?")
}

fn is_duplicate(relations: &Relations, e: &Entry) -> bool {
    !relations.copies(&e.id).is_empty() || !relations.versions(&e.id).is_empty()
}

/// The folder right inside `parent` on the way to `folder`: ("English", "English/B1/Games") → "English/B1".
fn child_folder(parent: &str, folder: &str) -> Option<String> {
    let depth = if parent.is_empty() { 0 } else { parent.split('/').count() };
    let parts: Vec<&str> = folder.split('/').filter(|p| !p.is_empty()).collect();
    (parts.len() > depth).then(|| parts[..=depth].join("/"))
}

fn tally<T: Ord>(values: impl Iterator<Item = T>) -> Vec<(T, usize)> {
    let mut counts: BTreeMap<T, usize> = BTreeMap::new();
    for v in values {
        *counts.entry(v).or_default() += 1;
    }
    let mut list: Vec<_> = counts.into_iter().collect();
    list.sort_by_key(|c| std::cmp::Reverse(c.1));
    list
}

/// How well an entry answers one part of the query, or None when it does not.
fn matches(e: &Entry, f: &Folded, relations: &Relations, part: &Part) -> Option<f64> {
    let typed = text::fold(&part.typed);
    // The word itself in the name counts too: the analysis may have missed what the teacher wrote there.
    let named = |known: bool| if known { Some(4.0) } else { starts(&f.name, &stem(&typed)).then_some(2.0) };
    let yes = |b: bool| b.then_some(0.0);
    match &part.meaning {
        Meaning::Level(low, max) => {
            let wanted = *low..=max.unwrap_or(*low);
            let (a, b) = (e.now.level?, e.now.level_max.or(e.now.level)?);
            if a > *wanted.end() || b < *wanted.start() {
                return None;
            }
            // A plain B1 before A2–B1.
            Some(if a >= *wanted.start() && b <= *wanted.end() { 2.0 } else { 1.0 })
        }
        // What the user set by hand is final.
        Meaning::Type(t) if e.edits.types.is_some() => e.types().contains(t).then_some(4.0),
        Meaning::Type(t) => named(e.types().contains(t)),
        Meaning::Topic(id) if e.edits.topics.is_some() => e.topics().contains(&id.as_str()).then_some(4.0),
        Meaning::Topic(id) => named(e.topics().contains(&id.as_str())),
        Meaning::Exercise(id) => named(e.analysis.exercises.contains(id)),
        Meaning::Favorite => yes(e.edits.favorite),
        Meaning::Duplicates => yes(is_duplicate(relations, e)),
        Meaning::NoLevel => yes(e.now.level.is_none()),
        Meaning::Language(code) => yes(language(e) == code),
        Meaning::Kind(kind) => yes(e.kind == *kind),
        Meaning::Unreadable => yes(e.status == Status::Error),
        Meaning::Rating(stars) => yes(e.edits.rating >= *stars),
        Meaning::Missing => Some(0.0),
        Meaning::Folder(folder) => yes(crate::model::inside(folder, e.folder()) || e.folder().to_lowercase().split('/').any(|p| p == folder.to_lowercase())),
        Meaning::Tag(tag) => yes(e.edits.tags.iter().any(|t| text::fold(t) == text::fold(tag))),
        Meaning::Extension(x) => yes(e.path.to_lowercase().ends_with(&format!(".{x}"))),
        Meaning::Words(w) => look_up(f, &stem(text::fold(w).trim_matches(|c: char| !c.is_alphanumeric())), true),
        Meaning::Phrase(p) => look_up(f, &text::fold(p), false),
        Meaning::Without(w) => yes(look_up(f, &stem(&text::fold(w)), true).is_none()),
    }
}

fn look_up(f: &Folded, term: &str, word_start: bool) -> Option<f64> {
    let has = |s: &str| if word_start { starts(s, term) } else { s.contains(term) };
    let file = f.name.rsplit('/').next().unwrap_or("");
    match () {
        () if has(file) => Some(6.0),
        () if has(&f.labels) => Some(5.0),
        () if has(&f.name) => Some(3.0),
        () if has(&f.text) => Some(1.0 + (f.text.matches(term).count().min(20) as f64).ln() * 0.5),
        () => None,
    }
}

/// `term` stands at the start of a word.
fn starts(s: &str, term: &str) -> bool {
    !term.is_empty() && s.match_indices(term).any(|(i, _)| !s[..i].chars().next_back().is_some_and(char::is_alphanumeric))
}

/// Simple English plurals, so that "games" finds "game" (terms match the starts of words).
fn stem(term: &str) -> String {
    let n = term.chars().count();
    for (suffix, least, cut) in [("ies", 5, 3), ("ches", 5, 2), ("shes", 5, 2), ("sses", 5, 2), ("xes", 5, 2)] {
        if n >= least && term.ends_with(suffix) {
            return term[..term.len() - cut].into();
        }
    }
    if n >= 4 && term.ends_with('s') && !term.ends_with("ss") && !term.ends_with("us") { term[..term.len() - 1].into() } else { term.into() }
}
