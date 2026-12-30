//! Splits text into words and sentences, and folds it for matching.

use unicode_normalization::{UnicodeNormalization, char::is_combining_mark};

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Token {
    pub lower: String,
    /// Started with a capital letter in the middle of a sentence: most likely a name.
    pub capitalized_mid_sentence: bool,
}

fn is_apostrophe(c: char) -> bool {
    matches!(c, '\'' | '’')
}

/// Words (letters and inner apostrophes), lower-cased, with contractions cut to their first part ("don't" → "do").
pub fn words(text: &str) -> Vec<Token> {
    let mut tokens = Vec::with_capacity(text.len() / 6);
    let mut current = String::new();
    let (mut sentence_start, mut starts_upper) = (true, false);
    let mut chars = text.chars().chain(std::iter::once(' ')).peekable();
    while let Some(c) = chars.next() {
        let inner_apostrophe = is_apostrophe(c) && !current.is_empty() && chars.peek().is_some_and(|n| n.is_alphabetic());
        if c.is_alphabetic() || inner_apostrophe {
            if current.is_empty() {
                starts_upper = c.is_uppercase();
            }
            current.push(if c == '’' { '\'' } else { c });
            continue;
        }
        if !current.is_empty() {
            tokens.push(Token { lower: cut_contraction(current.to_lowercase()), capitalized_mid_sentence: starts_upper && !sentence_start });
            current.clear();
            sentence_start = false;
        }
        // "1. Read the text": a numbered line starts a sentence too.
        if matches!(c, '.' | '!' | '?' | '\n' | ':' | '•' | '\t') || c.is_ascii_digit() {
            sentence_start = true;
        }
    }
    tokens
}

fn cut_contraction(word: String) -> String {
    let Some(at) = word.find('\'').filter(|&at| at > 0) else {
        return word;
    };
    let (stem, tail) = word.split_at(at);
    match tail {
        "'t" if stem == "can" => "can".into(),
        "'t" if stem == "won" => "will".into(),
        "'t" if stem.ends_with('n') => stem[..stem.len() - 1].into(),
        "'s" | "'re" | "'m" | "'ll" | "'ve" | "'d" | "'t" => stem.into(),
        _ => word,
    }
}

/// Average words per sentence. Sentences end at . ! ? and at the end of short lines (headings, list items); a long line
/// without punctuation is a wrapped line (PDF) and the sentence goes on. Only sentences of 3+ words count.
pub fn average_sentence_length(text: &str) -> f64 {
    let lengths = sentence_lengths(text);
    if lengths.is_empty() { 0.0 } else { lengths.iter().sum::<usize>() as f64 / lengths.len() as f64 }
}

pub fn sentence_lengths(text: &str) -> Vec<usize> {
    let mut lengths = Vec::new();
    let (mut in_sentence, mut in_word, mut line_length) = (0usize, false, 0usize);
    let mut end = |n: &mut usize| {
        if *n >= 3 {
            lengths.push(*n);
        }
        *n = 0;
    };
    for c in text.chars() {
        if c == '\n' {
            in_word = false;
            if line_length < 50 {
                end(&mut in_sentence);
            }
            line_length = 0;
            continue;
        }
        line_length += 1;
        if c.is_alphabetic() {
            if !in_word {
                in_sentence += 1;
                in_word = true;
            }
            continue;
        }
        in_word = is_apostrophe(c) && in_word;
        if matches!(c, '.' | '!' | '?') {
            end(&mut in_sentence);
        }
    }
    end(&mut in_sentence);
    lengths
}

/// Lower case without diacritics ("Písemka" → "pisemka").
pub fn fold(text: &str) -> String {
    text.to_lowercase().nfd().filter(|c| !is_combining_mark(*c)).nfc().collect()
}

/// Stands for "_" in the texts and patterns of the whole-word rules (a regex counts "_" as a letter).
pub const GAP_MARK: &str = "▁";

/// Folded text for the whole-word rules.
pub fn matchable(folded: &str) -> String {
    folded.replace('_', GAP_MARK)
}

/// Folded words with single spaces, for comparing labels: "Čas, dny a data" → "cas dny a data".
pub fn plain(text: &str) -> String {
    fold(text).split(|c: char| !c.is_alphanumeric()).filter(|w| !w.is_empty()).collect::<Vec<_>>().join(" ")
}
