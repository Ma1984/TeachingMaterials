//! Finds the grammar point of an exercise that never names it: from the lines with gaps, what is offered in brackets
//! ("(a / an / the)", "(go)") and the time words around them ("yesterday", "since").

use crate::{exercises, is_match, rx};
use fancy_regex::Regex;
use std::collections::BTreeSet;
use std::sync::LazyLock;

/// Lines with a cue a grammar point needs before it counts.
const MIN_LINES: usize = 3;

static CUES: LazyLock<Vec<(&'static str, Regex)>> =
    LazyLock::new(|| include_str!("../data/grammar-cues.txt").lines().filter_map(|l| l.split_once('\t')).map(|(id, p)| (id, rx(p))).collect());

static OPTION_SETS: LazyLock<Vec<(&'static str, usize, Vec<&'static str>)>> = LazyLock::new(|| {
    include_str!("../data/grammar-options.txt")
        .lines()
        .map(|l| {
            let p: Vec<&str> = l.split('\t').collect();
            (p[0], p[1].parse().expect("a number"), p[2].split('|').collect())
        })
        .collect()
});

static OPTIONS: LazyLock<Regex> = LazyLock::new(|| rx(r"\(([^()/\n]{1,20}(?:/[^()/\n]{1,20}){1,4})\)"));

static VERB_IN_BRACKETS: LazyLock<Regex> = LazyLock::new(|| {
    let gap = r"(?:_{3,}|\.{5,}|…{2,})";
    let verb = r"\((?:not\s)?[a-z']+(?:\s?/\s?[a-z']+|\s[a-z']+)?\)";
    rx(&format!(r"{gap}\s*{verb}|{verb}\s*{gap}"))
});

/// Grammar topics with the number of exercise lines that point to them, strongest first.
pub fn detect(folded: &str) -> Vec<(&'static str, usize)> {
    let mut counts: Vec<(&'static str, usize)> = Vec::new();
    for line in folded.split('\n') {
        let has_gap = is_match(&exercises::GAP, line);
        if !has_gap && !is_match(&OPTIONS, line) {
            continue;
        }
        let mut found = BTreeSet::new();
        for c in OPTIONS.captures_iter(line).filter_map(Result::ok) {
            offered(&c[1].replace('’', "'"), &mut found);
        }
        let verb = is_match(&VERB_IN_BRACKETS, line);
        if verb || has_gap {
            for (id, cue) in CUES.iter() {
                // Without a verb in brackets only the cues that need no verb count.
                if (verb || matches!(*id, "comparatives" | "passive" | "reported-speech")) && is_match(cue, line) {
                    found.insert(*id);
                }
            }
        }
        for id in found {
            match counts.iter_mut().find(|c| c.0 == id) {
                Some(c) => c.1 += 1,
                None => counts.push((id, 1)),
            }
        }
    }
    let best = counts.iter().map(|c| c.1).max().unwrap_or(0) as f64;
    counts.retain(|c| c.1 >= MIN_LINES && c.1 as f64 >= best * 0.3);
    counts.sort_by_key(|c| std::cmp::Reverse(c.1));
    counts
}

/// The grammar points a set of options tests: "a / an / the" → articles.
fn offered(options: &str, found: &mut BTreeSet<&'static str>) {
    let words: Vec<&str> = options.split('/').map(str::trim).filter(|w| !w.is_empty()).collect();
    if words.len() < 2 {
        return;
    }
    for (id, need, set) in OPTION_SETS.iter() {
        let inside = words.iter().filter(|w| set.contains(w)).count();
        if inside >= (*need).min(words.len()) && words.iter().all(|w| set.contains(w) || w.chars().count() > 12) {
            found.insert(id);
        }
    }
    let any = |test: &dyn Fn(&str) -> bool| words.iter().any(|w| test(w));
    let ing = any(&|w| w.ends_with("ing"));
    let more = any(&|w| w.starts_with("more ") || w.starts_with("most "));
    if any(&|w| w.starts_with("have ") || w.starts_with("has ")) {
        found.insert("present-perfect");
    }
    if ing && any(&|w| w.starts_with("to ")) {
        found.insert("gerund-infinitive");
    }
    if more || (any(&|w| w.ends_with("er") && w.len() > 4) && any(&|w| w.starts_with("the "))) {
        found.insert("comparatives");
    }
    if ing && any(&|w| w.starts_with("was ") || w.starts_with("were ")) {
        found.insert("past-continuous");
    }
    if any(&|w| w == "will" || w.starts_with("will ")) && any(&|w| w.contains("going to")) {
        found.insert("future");
    }
}
