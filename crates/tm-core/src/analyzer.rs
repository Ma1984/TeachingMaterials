//! The analysis of one document. The file name and folders count as much as the text, because teachers name files well.

use crate::model::{Analysis, Cefr, FileKind, LevelSource, MaterialType};
use crate::{exercises, language, level, markers, names::Name, text, topics, types, wordlist};
use std::collections::HashMap;

/// Raise when the rules change: libraries then re-analyze their stored texts at the next check.
pub const VERSION: u32 = 6;

/// What is known about a file: its path relative to the catalog folder and the text read from it.
#[derive(Clone, Debug, Default)]
pub struct Document<'a> {
    pub path: &'a str,
    pub kind: FileKind,
    pub title: Option<&'a str>,
    pub text: &'a str,
}

pub fn analyze(doc: &Document) -> Analysis {
    let tokens = text::words(doc.text);
    let mut a = Analysis { word_count: tokens.len(), sentence_length: (text::average_sentence_length(doc.text) * 10.0).round() / 10.0, ..Default::default() };
    let languages = language::detect(&tokens);
    if let Some((first, rest)) = languages.split_first() {
        a.language = Some(first.0.into());
        a.other_languages = rest.iter().filter(|l| l.1 >= 0.15).map(|l| l.0.into()).collect();
    }
    let mut segments: Vec<String> = doc.path.split('/').filter(|s| !s.is_empty()).map(String::from).collect();
    if let Some(name) = segments.last_mut() {
        // Only the file has an extension; a folder "Unit 3. Food" keeps its whole name.
        if let Some((stem, _)) = name.rsplit_once('.') {
            *name = stem.into();
        }
    }
    let title = doc.title.unwrap_or("");
    let name = Name::new(&segments, title);
    let folded = text::fold(doc.text);
    a.types = types::detect(doc.kind, &name, &text::matchable(&folded), a.word_count);
    a.topics = topics::detect(&name, &folded, a.word_count);
    let exams: Vec<&str> = a.topics.iter().filter_map(|h| topics::by_id(&h.id)).filter(|t| t.category == topics::Category::Exam).map(|t| t.id).collect();
    let has_exam = !exams.is_empty();
    (a.exercises, a.exam_part) = exercises::detect(&name, &folded, &exams);
    // An exercise on a grammar point is grammar practice even when it never says "grammar".
    if a.topics.iter().any(|h| h.from_exercises) {
        add_type(&mut a.types, MaterialType::Grammar);
    }
    if a.exam_part.is_some() && has_exam {
        add_type(&mut a.types, MaterialType::ExamPrep);
    }
    if a.types.is_empty() && !a.exercises.is_empty() {
        a.types.push(MaterialType::Worksheet);
    }
    // Last, because an exercise is as hard as the grammar it practises.
    determine_level(&mut a, &segments, doc.text, &tokens);
    if english(&a) {
        a.keywords = keywords(&tokens);
    }
    a
}

fn english(a: &Analysis) -> bool {
    a.language.as_deref().is_none_or(|l| l == "en")
}

/// The content words used most, harder words first.
fn keywords(tokens: &[text::Token]) -> Vec<String> {
    let mut scores: HashMap<&str, f64> = HashMap::new();
    for t in tokens.iter().filter(|t| !t.capitalized_mid_sentence && t.lower.len() >= 4 && !level::FUNCTION_WORDS.contains(t.lower.as_str())) {
        let Some(l) = wordlist::level_of(&t.lower) else { continue };
        *scores.entry(&t.lower).or_default() += match l {
            Cefr::A1 => 0.6,
            Cefr::A2 => 0.9,
            _ => 1.2,
        };
    }
    let mut words: Vec<_> = scores.into_iter().filter(|w| w.1 >= 1.8).collect();
    words.sort_by(|a, b| b.1.total_cmp(&a.1).then(a.0.cmp(b.0)));
    words.into_iter().take(10).map(|w| w.0.to_string()).collect()
}

fn add_type(types: &mut Vec<MaterialType>, t: MaterialType) {
    if types.len() < 4 && !types.contains(&t) {
        types.push(t);
    }
}

fn determine_level(a: &mut Analysis, segments: &[String], body: &str, tokens: &[text::Token]) {
    let model = &level::CURRENT;
    if let Some(e) = english(a).then(|| level::features(tokens, a.sentence_length)).flatten().map(|f| model.estimate(f)) {
        a.content_level = Some(e.level);
        a.content_score = Some(e.score);
        a.known_words = e.features.known_words;
        a.profile = Some(e.features.profile);
    }
    a.score = match (a.content_score, practised(a).map(|l| model.typical_score(l))) {
        // "I ____ (live) here since 2010": easy words, but the present perfect is not for beginners.
        (Some(content), Some(grammar)) => {
            let weight = if a.known_words < 150 { 0.65 } else { 0.35 };
            Some(content * (1.0 - weight) + grammar * weight)
        }
        (content, grammar) => content.or(grammar),
    };
    // The name first (the file, then the nearest folder up), then what the text says, then the estimate.
    let named = segments.iter().rev().find_map(|s| markers::in_name(&crate::names::split_camel_case(s))).map(|m| (m, LevelSource::Path, 0.95));
    if let Some((m, source, confidence)) = named.or_else(|| markers::in_text(body).map(|m| (m, LevelSource::Text, 0.85))) {
        (a.level, a.level_max, a.level_source, a.level_confidence) = (Some(m.level), m.max, source, confidence);
        a.level_marker = Some(m.evidence);
    } else if let Some(score) = a.score {
        let (level, range) = model.level_of(score);
        (a.level, a.level_max) = range.map_or((Some(level), None), |(l, h)| (Some(l), Some(h)));
        (a.level_source, a.level_confidence) = (LevelSource::Content, confidence(a, score));
    }
}

/// How sure the estimated level is, 0–1.
pub fn confidence(a: &Analysis, score: f64) -> f64 {
    let c = level::CURRENT.confidence(score, a.known_words);
    if a.content_score.is_none() { c.min(0.45) } else { c }
}

/// The level of the hardest grammar point or exam a set of exercises is for. A text to read may well contain a passive.
fn practised(a: &Analysis) -> Option<Cefr> {
    use MaterialType::{ExamPrep, Grammar, Test, Worksheet};
    let exercises = !a.exercises.is_empty() || a.types.iter().any(|t| matches!(t, Grammar | Test | Worksheet | ExamPrep));
    a.topics.iter().filter(|_| exercises).filter_map(|t| topics::taught_at(&t.id)).max()
}
