//! English words with their CEFR level: CEFR-J Vocabulary Profile 1.5 (A1–B2) and Octanove Vocabulary Profile 1.0 (C1–C2).

use crate::{lemma, model::Cefr};
use std::collections::HashMap;
use std::sync::LazyLock;

static LEVELS: LazyLock<HashMap<String, Cefr>> = LazyLock::new(|| {
    let mut levels: HashMap<String, Cefr> = HashMap::new();
    for data in [include_str!("../data/cefrj-vocabulary-profile-1.5.csv"), include_str!("../data/octanove-vocabulary-profile-c1c2-1.0.csv")] {
        for line in data.lines().skip(1) {
            let fields = split_csv(line);
            let Some(level) = fields.get(2).and_then(|f| Cefr::parse(f)) else {
                continue;
            };
            // "colour/color": every variant counts. Phrases are skipped. The lowest level of a word wins.
            for word in fields[0].split('/').map(|v| v.trim().to_lowercase()).filter(|w| !w.is_empty() && !w.contains(' ')) {
                levels.entry(word).and_modify(|l| *l = (*l).min(level)).or_insert(level);
            }
        }
    }
    levels
});

pub fn len() -> usize {
    LEVELS.len()
}

/// The lowest level of a lower-case word form and its base forms ("running" is an A2 noun, "run" is A1).
pub fn level_of(word: &str) -> Option<Cefr> {
    let own = LEVELS.get(word).copied();
    if own == Some(Cefr::A1) {
        return own;
    }
    lemma::candidates(word).iter().filter_map(|c| LEVELS.get(c).copied()).chain(own).min()
}

fn split_csv(line: &str) -> Vec<String> {
    let mut fields = vec![String::new()];
    let mut quoted = false;
    let mut chars = line.chars().peekable();
    while let Some(c) = chars.next() {
        match c {
            '"' if quoted && chars.peek() == Some(&'"') => {
                chars.next();
                fields.last_mut().unwrap().push('"');
            }
            '"' => quoted = !quoted,
            ',' if !quoted => fields.push(String::new()),
            _ => fields.last_mut().unwrap().push(c),
        }
    }
    fields
}
