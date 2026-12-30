//! What kind of material a document is. Names and folders count more than the text.

use crate::model::{FileKind, MaterialType};
use crate::{names::Name, topics, whole_words};
use regex::Regex;
use std::sync::LazyLock;

type Rules = Vec<(MaterialType, Regex)>;

static RULES: LazyLock<(Rules, Rules)> = LazyLock::new(|| {
    let (mut name, mut text) = (Vec::new(), Vec::new());
    for line in include_str!("../data/types.txt").lines() {
        let mut parts = line.splitn(3, '\t');
        let (Some(source), Some(kind), Some(pattern)) = (parts.next(), parts.next(), parts.next()) else { panic!("bad rule {line}") };
        let rule = (MaterialType::parse(kind).unwrap_or_else(|| panic!("unknown type {kind}")), whole_words(pattern));
        if source == "name" { name.push(rule) } else { text.push(rule) }
    }
    (name, text)
});

const TEXT_THRESHOLD: f64 = 3.0;

/// `text`: from [`crate::text::matchable`].
pub fn detect(kind: FileKind, name: &Name, text: &str, word_count: usize) -> Vec<MaterialType> {
    let mut scores: Vec<(MaterialType, f64)> = Vec::new();
    let mut add = |t: MaterialType, s: f64| match scores.iter_mut().find(|x| x.0 == t) {
        Some(x) => x.1 += s,
        None => scores.push((t, s)),
    };
    for (t, re) in &RULES.0 {
        if re.is_match(&name.without(&format!("{t:?}"))) {
            add(*t, 10.0);
        }
    }
    let threshold = TEXT_THRESHOLD.max(word_count.max(1) as f64 / 500.0);
    for (t, re) in &RULES.1 {
        let hits = re.find_iter(text).count() as f64;
        if hits >= threshold {
            add(*t, hits.min(9.0));
        }
    }
    let has = |scores: &[(MaterialType, f64)], t| scores.iter().any(|x| x.0 == t);
    if matches!(kind, FileKind::Presentation | FileKind::GoogleSlides) {
        scores.retain(|x| x.0 != MaterialType::Presentation);
        scores.push((MaterialType::Presentation, 10.0));
    }
    if kind == FileKind::Audio && !has(&scores, MaterialType::Song) {
        match scores.iter_mut().find(|x| x.0 == MaterialType::Listening) {
            Some(x) => x.1 += 10.0,
            None => scores.push((MaterialType::Listening, 10.0)),
        }
    }
    // A worksheet named after a grammar point is grammar even if the word never appears.
    if !has(&scores, MaterialType::Grammar) && topics::ALL.iter().any(|t| t.category == topics::Category::Grammar && t.in_name(name)) {
        scores.push((MaterialType::Grammar, 10.0));
    }
    scores.sort_by(|a, b| b.1.total_cmp(&a.1).then(a.0.cmp(&b.0)));
    let best = scores.first().map_or(0.0, |x| x.1);
    scores.into_iter().filter(|x| x.1 >= best.min(10.0) * 0.4).take(4).map(|x| x.0).collect()
}
