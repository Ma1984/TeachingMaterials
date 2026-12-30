//! Language from the most frequent function words.

use crate::text::Token;
use std::collections::HashSet;
use std::sync::LazyLock;

static STOP_WORDS: LazyLock<Vec<(&'static str, HashSet<&'static str>)>> = LazyLock::new(|| {
    include_str!("../data/stopwords.txt").lines().filter_map(|l| l.split_once(':')).map(|(id, words)| (id, words.split_whitespace().collect())).collect()
});

/// Languages with at least 10 % of the recognized words, best first.
pub fn detect(tokens: &[Token]) -> Vec<(&'static str, f64)> {
    let mut counts: Vec<(&str, usize)> =
        STOP_WORDS.iter().map(|(id, words)| (*id, tokens.iter().filter(|t| words.contains(t.lower.as_str())).count())).collect();
    let total: usize = counts.iter().map(|c| c.1).sum();
    if total < 5 {
        return Vec::new();
    }
    counts.sort_by_key(|c| std::cmp::Reverse(c.1));
    counts.into_iter().filter(|c| c.1 >= 3 && c.1 as f64 >= total as f64 * 0.10).map(|(id, n)| (id, n as f64 / total as f64)).collect()
}
