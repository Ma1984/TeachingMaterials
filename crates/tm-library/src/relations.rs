//! How files belong together: copies (same content), versions ("v2", "(1)", "kopie"), a test and its answer key, similar materials.

use crate::model::{Entry, Library, Status, same_folder};
use regex::Regex;
use std::collections::HashMap;
use std::sync::LazyLock;
use tm_core::{MaterialType, text, topics};

macro_rules! patterns {
    ($($name:ident = $pattern:expr;)*) => { $(static $name: LazyLock<Regex> = LazyLock::new(|| Regex::new($pattern).unwrap());)* };
}

patterns! {
    SEPARATORS = r#"[_\-–—.,;:+()\[\]{}'"!?\s]+"#;
    NUMBERED = r"\s*\(\d{1,2}\)\s*$";
    COPY = r"\b(?:copy of|copy|kopie souboru|kopie|duplicate)\b(?:\s?\d+)?";
    VERSION = r"\b(?:v|ver|verze|version)\s?\d+\b|\b(?:final|finalni|konecna|konecny|new|nova|novy|nove|old|stara|stary|upraveno|upravena|upraveny|edited|updated|draft|oprava|opraveno)\b";
    KEY = r"\b(?:answer keys?|answer sheet|answers|keys?|solutions?|klice?(?: k testu)?|reseni|spravne odpovedi|odpovedi)\b";
}

#[derive(Default)]
pub struct Relations {
    copies: HashMap<String, Vec<String>>,
    versions: HashMap<String, Vec<String>>,
    key_of: HashMap<String, String>,
    material_of: HashMap<String, String>,
}

impl Relations {
    pub fn build(library: &Library) -> Relations {
        let mut r = Relations::default();
        let present: Vec<&Entry> = library.entries.iter().filter(|e| e.status != Status::Missing).collect();
        for group in groups(present.iter().copied().filter(|e| e.size > 0), |e| e.hash.clone()) {
            link(&mut r.copies, &group, |_, _| true);
        }
        let different = |a: &Entry, b: &Entry| a.hash.is_none() || a.hash != b.hash;
        for group in groups(present.iter().copied(), |e| Some(version_key(e.stem()).0).filter(|k| !k.is_empty())) {
            for in_folder in groups(group.iter().copied(), |e| Some(e.folder().to_lowercase())) {
                link(&mut r.versions, &in_folder, different);
            }
            // "Unit 3 test - kopie" in another folder is a version of "Unit 3 test".
            let (marked, plain): (Vec<&Entry>, Vec<&Entry>) = group.iter().partition(|e| version_key(e.stem()).1);
            for copy in marked {
                for original in &plain {
                    link(&mut r.versions, &[copy, original], different);
                }
            }
        }
        let materials: Vec<(&Entry, String, bool)> = present
            .iter()
            .filter(|e| !is_key(e))
            .map(|e| {
                let (key, marked) = version_key(e.stem());
                (*e, key, marked)
            })
            .collect();
        for key in present.iter().filter(|e| is_key(e)) {
            let base = squeeze(&KEY.replace_all(&version_key(key.stem()).0, " "));
            // The same folder first, then the plain "Test 3" before "Test 3 v2".
            let best = materials
                .iter()
                .filter(|m| !base.is_empty() && m.1 == base && near(m.0.folder(), key.folder()) && !r.key_of.contains_key(&m.0.id))
                .min_by_key(|m| (!same_folder(m.0.folder(), key.folder()), m.2, m.0.stem().len()));
            if let Some((material, ..)) = best {
                r.key_of.insert(material.id.clone(), key.id.clone());
                r.material_of.insert(key.id.clone(), material.id.clone());
            }
        }
        r
    }

    pub fn copies(&self, id: &str) -> &[String] {
        self.copies.get(id).map_or(&[], Vec::as_slice)
    }

    pub fn versions(&self, id: &str) -> &[String] {
        self.versions.get(id).map_or(&[], Vec::as_slice)
    }

    pub fn key(&self, id: &str) -> Option<&String> {
        self.key_of.get(id)
    }

    pub fn material(&self, id: &str) -> Option<&String> {
        self.material_of.get(id)
    }

    /// Materials that are clearly about the same thing: at least one shared topic (an exam alone is not enough), and
    /// besides it the same level, a second topic, or several of the same words. A shared topic at a level two steps
    /// away, or nothing but a few common words, is not shown: a teacher should be able to trust the list.
    pub fn similar<'a>(&self, library: &'a Library, e: &Entry, max: usize) -> Vec<Similar<'a>> {
        let related: Vec<&String> = self.copies(&e.id).iter().chain(self.versions(&e.id)).chain(self.key(&e.id)).chain(self.material(&e.id)).collect();
        let own_topics = e.topics();
        let mut list: Vec<(f64, Similar)> = library
            .entries
            .iter()
            .filter(|o| o.id != e.id && o.status != Status::Missing && !is_key(o) && !related.contains(&&o.id))
            .filter(|o| o.analysis.language.is_none() || e.analysis.language.is_none() || o.analysis.language == e.analysis.language)
            .filter_map(|o| {
                let topics: Vec<String> = o
                    .topics()
                    .into_iter()
                    .filter(|t| own_topics.contains(t) && topics::by_id(t).is_none_or(|t| t.category != topics::Category::Exam))
                    .map(String::from)
                    .collect();
                if topics.is_empty() {
                    return None;
                }
                let words: Vec<String> = o.analysis.keywords.iter().filter(|k| e.analysis.keywords.contains(k)).take(4).cloned().collect();
                let distance = o.distance(e);
                let level = match distance {
                    Some(0) => 2.0,
                    Some(1) => 0.5,
                    Some(_) => return None,
                    None => 0.0,
                };
                let evidence = topics.len() as f64 * 3.0 + words.len() as f64 * 0.7 + level;
                if evidence < Self::SURE {
                    return None;
                }
                // Among the sure ones: another kind of activity and favourites first.
                let other_kind = !o.types().iter().any(|t| e.types().contains(t));
                let score = evidence + f64::from(u8::from(other_kind)) * 0.5 + f64::from(u8::from(o.edits.favorite)) * 0.3;
                Some((score, Similar { entry: o, topics, same_level: distance == Some(0), words }))
            })
            .collect();
        list.sort_by(|a, b| b.0.total_cmp(&a.0).then(a.1.entry.path.cmp(&b.1.entry.path)));
        // One of several copies is enough.
        let mut out: Vec<Similar> = Vec::new();
        for (_, o) in list {
            if out.len() < max && !out.iter().any(|x| self.copies(&x.entry.id).contains(&o.entry.id)) {
                out.push(o);
            }
        }
        out
    }

    /// A shared topic and the same level (5), two topics (6), or a topic, a neighbouring level and three words (5.6).
    const SURE: f64 = 5.0;
}

/// A similar material and why it is one.
pub struct Similar<'a> {
    pub entry: &'a Entry,
    pub topics: Vec<String>,
    pub same_level: bool,
    pub words: Vec<String>,
}

pub fn is_key(e: &Entry) -> bool {
    // The same rules that tell "Key words" from a key when the types are found.
    KEY.is_match(&clean(e.stem())) && e.analysis.types.contains(&MaterialType::AnswerKey)
}

/// The name without marks of a version or a copy: "Unit 3 test_v2 (1)" → "unit 3 test"; and whether it had a copy mark.
pub fn version_key(stem: &str) -> (String, bool) {
    let numbered = NUMBERED.replace(stem, "");
    let name = clean(&numbered);
    let plain = COPY.replace_all(&name, " ");
    let marked = numbered != stem || plain != name;
    (squeeze(&VERSION.replace_all(&plain, " ")), marked)
}

fn clean(name: &str) -> String {
    squeeze(&SEPARATORS.replace_all(&text::fold(name), " "))
}

fn squeeze(s: &str) -> String {
    s.split_whitespace().collect::<Vec<_>>().join(" ")
}

/// The same folder, or one is right inside the other ("Tests" and "Tests/Keys").
fn near(a: &str, b: &str) -> bool {
    let parent = |f: &str| (!f.is_empty()).then(|| f.rsplit_once('/').map_or("", |s| s.0).to_string());
    same_folder(a, b) || parent(a).is_some_and(|p| same_folder(&p, b)) || parent(b).is_some_and(|p| same_folder(&p, a))
}

fn groups<'a>(entries: impl Iterator<Item = &'a Entry>, key: impl Fn(&Entry) -> Option<String>) -> Vec<Vec<&'a Entry>> {
    let mut map: HashMap<String, Vec<&Entry>> = HashMap::new();
    for e in entries {
        if let Some(k) = key(e) {
            map.entry(k).or_default().push(e);
        }
    }
    map.into_values().filter(|g| g.len() > 1).collect()
}

fn link(map: &mut HashMap<String, Vec<String>>, group: &[&Entry], related: impl Fn(&Entry, &Entry) -> bool) {
    for a in group {
        for b in group {
            if a.id != b.id && related(a, b) {
                let list = map.entry(a.id.clone()).or_default();
                if !list.contains(&b.id) {
                    list.push(b.id.clone());
                }
            }
        }
    }
}
