//! Estimates the CEFR level of an English text from its words and sentences.

use crate::{model::Cefr, text, text::Token, wordlist};
use std::collections::{HashMap, HashSet};
use std::sync::LazyLock;

/// Fewer listed words than this give no estimate.
pub const MIN_KNOWN_WORDS: usize = 20;

/// Very common words that say nothing about the level.
pub static FUNCTION_WORDS: LazyLock<HashSet<&'static str>> = LazyLock::new(|| {
    "the and of to in is you that it for are on with as was this be have at or not your what can they from but we an there do which their if will my all \
     one has about when how who would his her so him she he me our them its were been had did does yes no these those than then also just very"
        .split_whitespace()
        .collect()
});

#[derive(Clone, Debug)]
pub struct Features {
    /// Share of the weighted content words per level A1…C2; the seventh is the share of unlisted words.
    pub profile: [f64; 7],
    pub mean_level: f64,
    /// Level under which 90 % of the listed content words are.
    pub level90: f64,
    pub sentence_length: f64,
    pub word_length: f64,
    pub long_words: f64,
    pub known_words: usize,
}

impl Features {
    pub fn vector(&self) -> Vec<f64> {
        let p = &self.profile;
        let s = self.sentence_length.min(40.0);
        let (a1, a2) = (p[0], p[0] + p[1]);
        let (b1, b2) = (a2 + p[2], a2 + p[2] + p[3]);
        vec![1.0, a1, a2, b1, b2, p[6], self.mean_level, self.level90, s, (1.0 + s).ln(), self.word_length, self.long_words]
    }
}

pub fn features(tokens: &[Token], sentence_length: f64) -> Option<Features> {
    let mut counts: HashMap<&str, (usize, Option<Cefr>)> = HashMap::new();
    for token in tokens {
        let w = token.lower.as_str();
        if w.chars().count() <= 2 || FUNCTION_WORDS.contains(w) {
            continue;
        }
        if let Some(seen) = counts.get_mut(w) {
            seen.0 += 1;
            continue;
        }
        let level = wordlist::level_of(w);
        // Names, and words with letters English does not use (Czech instructions), are not vocabulary.
        if level.is_none() && (token.capitalized_mid_sentence || !w.chars().all(|c| c.is_ascii_lowercase() || c == '\'')) {
            continue;
        }
        counts.insert(w, (1, level));
    }
    let known: usize = counts.values().filter(|v| v.1.is_some()).map(|v| v.0).sum();
    if known < MIN_KNOWN_WORDS {
        return None;
    }
    let mut profile = [0.0; 7];
    let (mut letters, mut long, mut total, mut level_sum, mut known_weight) = (0.0, 0.0, 0.0, 0.0, 0.0);
    // Sorted, so that the sums do not depend on the hash order.
    let mut counts: Vec<_> = counts.into_iter().collect();
    counts.sort_unstable_by_key(|c| c.0);
    for (word, (count, level)) in counts {
        let weight = (count as f64).sqrt();
        let length = word.chars().count();
        profile[level.map_or(6, Cefr::index)] += weight;
        total += weight;
        letters += length as f64 * weight;
        if length >= 9 {
            long += weight;
        }
        if let Some(l) = level {
            level_sum += l.index() as f64 * weight;
            known_weight += weight;
        }
    }
    profile.iter_mut().for_each(|p| *p /= total);
    let known_share = 1.0 - profile[6];
    let (mut cumulative, mut level90) = (0.0, 5.0);
    for (i, p) in profile[..6].iter().enumerate() {
        let share = p / known_share;
        if cumulative + share >= 0.9 {
            level90 = i as f64 + (0.9 - cumulative) / share.max(1e-9);
            break;
        }
        cumulative += share;
    }
    Some(Features {
        profile,
        mean_level: level_sum / known_weight,
        level90,
        sentence_length,
        word_length: letters / total,
        long_words: long / total,
        known_words: known,
    })
}

/// A linear model: a score from the features, and the cut points between the levels.
pub struct Model {
    pub weights: &'static [f64],
    pub cuts: [f64; 5],
}

/// The model of the C# version 0.3.0, fitted on shuffled single sentences (CEFR-SP).
pub static V3: Model = Model {
    weights: &[-13.1597, 2.0145, 1.9553, 2.2142, -2.8280, 3.9671, 1.3995, 0.2012, -0.0389, 2.4691, 0.9965, -1.3299],
    cuts: [0.5003, 1.3818, 2.5857, 3.5584, 4.4151],
};

/// Fitted on whole texts with a known level and on their first 160 words (`scripts/fit-level.py`). In 10-fold
/// cross-validation: 67 % exact, 98 % within one level; V3 has 49 % and 96 % on the same texts.
pub static CURRENT: Model = Model {
    weights: &[2.3739, -1.2869, -2.0752, -2.2011, -0.6469, -4.3502, 0.9322, -0.2945, 0.0377, 1.1162, 0.2793, 0.7700],
    cuts: [0.6625, 1.7566, 2.8596, 3.4208, 4.1012],
};

/// A score this close to a cut point is shown as a range of the two levels.
pub const RANGE_MARGIN: f64 = 0.2;

#[derive(Clone, Debug)]
pub struct Estimate {
    pub level: Cefr,
    pub score: f64,
    pub confidence: f64,
    pub range: Option<(Cefr, Cefr)>,
    pub features: Features,
}

impl Model {
    /// The level of a score, and the two levels when it is close to the cut between them.
    pub fn level_of(&self, score: f64) -> (Cefr, Option<(Cefr, Cefr)>) {
        let level = Cefr::from_index(self.cuts.iter().take_while(|c| score >= **c).count());
        let near = self.cuts.iter().position(|c| (score - c).abs() < RANGE_MARGIN);
        (level, near.map(|i| (Cefr::from_index(i), Cefr::from_index(i + 1))))
    }

    /// A typical score of a level: the middle between its cuts.
    pub fn typical_score(&self, level: Cefr) -> f64 {
        match level.index() {
            0 => self.cuts[0] - 0.4,
            5 => self.cuts[4] + 0.4,
            i => (self.cuts[i - 1] + self.cuts[i]) / 2.0,
        }
    }

    /// 0–1: more words and a score far from a cut make the estimate surer.
    pub fn confidence(&self, score: f64, known_words: usize) -> f64 {
        let distance = self.cuts.iter().map(|c| (score - c).abs()).fold(f64::MAX, f64::min);
        let amount = (known_words as f64 / 250.0).min(1.0);
        (0.3 + 0.3 * amount + 0.3 * (distance / 0.5).min(1.0)).clamp(0.2, 0.85)
    }

    pub fn estimate(&self, f: Features) -> Estimate {
        let score: f64 = f.vector().iter().zip(self.weights).map(|(x, w)| x * w).sum();
        let (level, range) = self.level_of(score);
        Estimate { level, score, confidence: self.confidence(score, f.known_words), range, features: f }
    }
}

pub fn estimate_text(model: &Model, body: &str) -> Option<Estimate> {
    // The C# version rounds the sentence length to one decimal place before using it.
    let sentence = (text::average_sentence_length(body) * 10.0).round() / 10.0;
    features(&text::words(body), sentence).map(|f| model.estimate(f))
}
