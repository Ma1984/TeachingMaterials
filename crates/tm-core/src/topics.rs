//! What a document is about: grammar points, vocabulary themes, occasions and exams.

use crate::model::{Cefr, TopicHit};
use crate::{grammar, names::Name, text, whole_words};
use regex::Regex;
use std::collections::{BTreeSet, HashMap, HashSet};
use std::sync::LazyLock;

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Category {
    Grammar,
    Vocabulary,
    Occasion,
    Exam,
}

pub struct Topic {
    pub id: &'static str,
    pub category: Category,
    pub english: &'static str,
    pub czech: &'static str,
    pub pattern: Regex,
    /// The pattern is the topic's own name ("present perfect"), not a set of words (food: "apple|bread|…").
    pub named: bool,
    /// Extra names used in file and folder names only: Czech ones ("predpritomny cas") and short forms ("much many").
    file_names: Option<Regex>,
}

impl Topic {
    /// Grammar points and exams may be named anywhere up the path ("Grammar/Present perfect/…"). Vocabulary themes only
    /// count in the file's own name, its folder and its title.
    pub fn in_name(&self, name: &Name) -> bool {
        let place = if self.named { name.without(self.id) } else { name.near.as_str().into() };
        self.pattern.is_match(&place) || self.file_names.as_ref().is_some_and(|re| re.is_match(&place))
    }
}

/// Phrases that name a grammar point in a heading but are ordinary English in running text ("a lot of", "used to").
static WEAK: LazyLock<HashSet<&'static str>> = LazyLock::new(|| include_str!("../data/weak-phrases.txt").lines().collect());

pub static ALL: LazyLock<Vec<Topic>> = LazyLock::new(|| {
    let extra: Vec<(&str, &str)> =
        [include_str!("../data/names-cs.txt"), include_str!("../data/names-en.txt")].iter().flat_map(|d| d.lines()).filter_map(|l| l.split_once('|')).collect();
    include_str!("../data/topics.txt")
        .lines()
        .map(|line| {
            let p: Vec<&str> = line.splitn(6, '|').collect();
            let category = match p[1] {
                "Grammar" => Category::Grammar,
                "Vocabulary" => Category::Vocabulary,
                "Occasion" => Category::Occasion,
                _ => Category::Exam,
            };
            let own: Vec<&str> = extra.iter().filter(|e| e.0 == p[0]).map(|e| e.1).collect();
            let file_names = (!own.is_empty()).then(|| whole_words(&own.join("|")));
            Topic { id: p[0], category, english: p[2], czech: p[3], pattern: whole_words(p[5]), named: p[4] == "G", file_names }
        })
        .collect()
});

pub fn by_id(id: &str) -> Option<&'static Topic> {
    ALL.iter().find(|t| t.id == id)
}

/// The level a grammar point is usually taught at, or an exam is for. Set by hand from the order of common coursebooks.
pub fn taught_at(id: &str) -> Option<Cefr> {
    static LEVELS: LazyLock<HashMap<&'static str, Cefr>> = LazyLock::new(|| {
        include_str!("../data/taught-at.txt").lines().filter_map(|l| l.split_once(' ')).filter_map(|(id, l)| Some((id, Cefr::parse(l)?))).collect()
    });
    LEVELS.get(id).copied()
}

/// The topic a search term names, in Czech or English: "jidlo", "food", "past simple". Not a word of a theme ("apple").
pub fn by_query(folded: &str) -> Option<&'static str> {
    if WEAK_QUERY.contains(&folded) {
        return None;
    }
    let plain = text::plain(folded);
    let is_whole = |re: &Regex| re.find(folded).is_some_and(|m| m.len() == folded.len());
    ALL.iter()
        .find(|t| {
            let part = |p: &str| text::plain(p) == plain;
            [t.english, t.czech].iter().any(|l| part(l) || l.split(['&', ',']).flat_map(|p| p.split(" a ")).any(part))
                || t.named && is_whole(&t.pattern)
                || t.file_names.as_ref().is_some_and(is_whole)
        })
        .map(|t| t.id)
}

/// Single words that name a grammar point in a file name but are too common in a query.
const WEAK_QUERY: &[&str] = &["movers", "flyers", "starters", "can", "could", "will", "should", "hodiny"];

const MIN_DENSITY: f64 = 0.02;
const MAX_TOPICS: usize = 4;

/// `folded`: the text in lower case without accents.
pub fn detect(name: &Name, folded: &str, word_count: usize) -> Vec<TopicHit> {
    let body = text::matchable(folded);
    let words = word_count.max(1) as f64;
    let mut hits: Vec<TopicHit> = Vec::new();
    for topic in ALL.iter() {
        if topic.in_name(name) {
            hits.push(TopicHit { id: topic.id.into(), from_name: true, score: 1000.0, ..Default::default() });
            continue;
        }
        let matches: Vec<(usize, &str)> = topic
            .pattern
            .find_iter(&body)
            .filter(|m| !topic.named || !WEAK.contains(m.as_str()) || in_heading(&body, m.start()))
            .map(|m| (m.start(), m.as_str()))
            .collect();
        if matches.is_empty() {
            continue;
        }
        let mut distinct: Vec<&str> = Vec::new();
        for (_, w) in &matches {
            if !distinct.contains(w) {
                distinct.push(w);
            }
        }
        let list = |n: usize| distinct.iter().take(n).map(|w| w.to_string()).collect::<Vec<_>>();
        if topic.named {
            // Exam acronyms in running text ("pet") are too ambiguous.
            if topic.category == Category::Exam && matches.iter().all(|m| m.1.len() <= 3) {
                continue;
            }
            if matches.len() >= 2 || body[..matches[0].0].chars().count() < 300 {
                hits.push(TopicHit { id: topic.id.into(), count: matches.len(), words: list(3), score: 20.0 + matches.len() as f64, ..Default::default() });
            }
            continue;
        }
        let n = matches.len() as f64;
        if distinct.len() >= 4 && n >= (words * MIN_DENSITY).max(5.0) && spread(&body, &matches) >= 3 {
            let score = n / words * 100.0 + distinct.len() as f64;
            hits.push(TopicHit { id: topic.id.into(), count: matches.len(), words: list(6), score, ..Default::default() });
        }
    }
    for (id, lines) in grammar::detect(folded) {
        if !hits.iter().any(|h| h.id == id) {
            hits.push(TopicHit { id: id.into(), from_exercises: true, count: lines, score: 15.0 + lines as f64, ..Default::default() });
        }
    }
    // Keep named topics, plus text topics close to the strongest one of their kind.
    let is_grammar = |h: &TopicHit| by_id(&h.id).is_some_and(|t| t.category == Category::Grammar);
    let best = |g: bool| hits.iter().filter(|h| !h.from_name && is_grammar(h) == g).map(|h| h.score).fold(0.0, f64::max);
    let (best_grammar, best_other) = (best(true), best(false));
    hits.retain(|h| h.from_name || h.score >= 0.35 * if is_grammar(h) { best_grammar } else { best_other });
    let rank = |h: &TopicHit| if is_grammar(h) { h.score } else { h.score * 1.2 };
    hits.sort_by(|a, b| b.from_name.cmp(&a.from_name).then(rank(b).total_cmp(&rank(a))));
    hits.truncate(MAX_TOPICS);
    hits
}

/// The match is in a heading or a label: a short line that does not end like a sentence.
fn in_heading(body: &str, at: usize) -> bool {
    let start = body[..at].rfind('\n').map_or(0, |i| i + 1);
    let end = body[at..].find('\n').map_or(body.len(), |i| at + i);
    let line = body[start..end].trim();
    line.chars().count() <= 60 && !line.ends_with(['.', '!', '?', ',', ';', '"', '”'])
}

/// How many different lines the matches fall on; sentences when the text is one long paragraph.
fn spread(body: &str, matches: &[(usize, &str)]) -> usize {
    let line_of = |at: usize| body[..at].bytes().filter(|b| *b == b'\n').count();
    let lines: BTreeSet<usize> = matches.iter().map(|m| line_of(m.0)).collect();
    if lines.len() < 3 && body.split('\n').count() <= 3 {
        return matches.iter().map(|m| body[..m.0].bytes().filter(|b| b".?!".contains(b)).count()).collect::<BTreeSet<_>>().len();
    }
    lines.len()
}
