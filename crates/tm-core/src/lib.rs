//! Offline classification of teaching materials: language, CEFR level, type, topics and exercise formats.

pub mod analyzer;
pub mod exercises;
pub mod grammar;
pub mod language;
pub mod lemma;
pub mod level;
pub mod markers;
pub mod model;
pub mod names;
pub mod text;
pub mod topics;
pub mod types;
pub mod wordlist;

pub use analyzer::{Document, analyze};
pub use model::*;

/// Compiles a built-in pattern. The patterns are constants, so a mistake is a bug found by the tests.
pub(crate) fn rx(pattern: &str) -> fancy_regex::Regex {
    fancy_regex::Regex::new(pattern).unwrap_or_else(|e| panic!("bad pattern {pattern}: {e}"))
}

/// Alternatives matched as whole words. Needs no backtracking, so it runs in linear time on whole books.
/// The text must come from [`text::matchable`], where a gap "____" does not count as part of a word.
pub(crate) fn whole_words(alternatives: &str) -> regex::Regex {
    let alternatives = alternatives.replace('_', text::GAP_MARK);
    regex::Regex::new(&format!(r"\b{{start-half}}(?:{alternatives})\b{{end-half}}")).unwrap_or_else(|e| panic!("bad pattern {alternatives}: {e}"))
}

pub(crate) fn is_match(re: &fancy_regex::Regex, text: &str) -> bool {
    re.is_match(text).unwrap_or(false)
}
