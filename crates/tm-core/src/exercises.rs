//! Exercise formats of a document: from its instructions, its layout and its name, and the exam part it is for.

use crate::{is_match, names::Name, rx, text, whole_words};
use fancy_regex::Regex;
use std::sync::LazyLock;

pub struct Format {
    pub id: &'static str,
    pub english: &'static str,
    pub czech: &'static str,
    rubric: regex::Regex,
    name: Option<regex::Regex>,
}

pub static ALL: LazyLock<Vec<Format>> = LazyLock::new(|| {
    include_str!("../data/exercises.txt")
        .lines()
        .map(|line| {
            let (main, names) = line.split_once("||").unwrap_or((line, ""));
            let p: Vec<&str> = main.splitn(4, '|').collect();
            Format { id: p[0], english: p[1], czech: p[2], rubric: whole_words(p[3]), name: (!names.is_empty()).then(|| whole_words(names)) }
        })
        .collect()
});

/// The exercise format a search term names: "krizovka", "gap fill".
pub fn by_query(folded: &str) -> Option<&'static str> {
    ALL.iter()
        .find(|f| {
            [f.english, f.czech].iter().any(|l| text::plain(l) == text::plain(folded))
                || f.name.as_ref().and_then(|re| re.find(folded)).is_some_and(|m| m.len() == folded.len())
        })
        .map(|f| f.id)
}

/// A gap: ____, ……, ........
pub static GAP: LazyLock<Regex> = LazyLock::new(|| rx(r"_{3,}|\.{5,}|…{2,}"));
static OPTION_LINE: LazyLock<Regex> = LazyLock::new(|| rx(r"^\s*(?:\(?[a-d]\)|[a-d][\.\)])\s+\S"));
static TRUE_FALSE_LINE: LazyLock<Regex> = LazyLock::new(|| rx(r"(?:\bt\s*/\s*f\b|\btrue\s*/\s*false\b|\bt\s{2,}f\s*$)"));
static EXAM_PART: LazyLock<Regex> = LazyLock::new(|| {
    rx(concat!(
        r"(reading and use of english|reading and writing|use of english|reading|listening|writing|speaking|cteni|poslech|psani)",
        r"\s*(?:-|–|:)?\s*(?:part|cast|p\.)\s*(\d)(?!\d)"
    ))
});

/// The formats (at most four, strongest first) and the exam part ("Use of English Part 4").
pub fn detect(name: &Name, folded: &str, exams: &[&str]) -> (Vec<String>, Option<String>) {
    let name = name.full.as_str();
    let matchable = text::matchable(folded);
    let mut scores: Vec<(&'static str, f64)> = Vec::new();
    let mut add = |id: &'static str, s: f64| match scores.iter_mut().find(|x| x.0 == id) {
        Some(x) => x.1 += s,
        None => scores.push((id, s)),
    };
    for f in ALL.iter() {
        if f.name.as_ref().is_some_and(|re| re.is_match(name)) {
            add(f.id, 10.0);
        }
        let hits = f.rubric.find_iter(&matchable).count();
        if hits > 0 {
            add(f.id, 4.0 + hits.min(3) as f64);
        }
    }
    let lines = |re: &Regex| folded.split('\n').filter(|l| is_match(re, l)).count();
    let (gaps, options, true_false) = (lines(&GAP), lines(&OPTION_LINE), lines(&TRUE_FALSE_LINE));
    if gaps >= 4 {
        add("gap-fill", 3.0 + (gaps / 4).min(4) as f64);
    }
    if options >= 6 {
        add("multiple-choice", 3.0 + (options / 6).min(4) as f64);
    }
    if true_false >= 3 {
        add("true-false", 5.0);
    }
    let head: String = folded.chars().take(400).collect();
    let part = [name, head.as_str()].iter().find_map(|s| EXAM_PART.captures(s).ok().flatten()).map(|c| (c[1].to_string(), c[2].parse::<u8>().unwrap_or(0)));
    if let Some(id) = part.as_ref().and_then(|(skill, n)| cambridge_part(exams, skill, *n)) {
        add(id, 12.0);
    }
    // More specific formats replace the general ones they are made of.
    let has = |id: &str| scores.iter().any(|x| x.0 == id);
    let specific = ["mc-cloze", "open-cloze", "word-formation", "key-word"].iter().any(|id| has(id));
    let mc_cloze = has("mc-cloze");
    scores.retain(|x| !(specific && x.0 == "gap-fill" || mc_cloze && x.0 == "multiple-choice"));
    scores.sort_by(|a, b| b.1.total_cmp(&a.1).then(a.0.cmp(b.0)));
    let best = scores.first().map_or(0.0, |x| x.1);
    let formats = scores.into_iter().filter(|x| x.1 >= 4.0 && x.1 >= best * 0.4).take(4).map(|x| x.0.to_string()).collect();
    (formats, part.map(|(skill, n)| format!("{} Part {n}", skill_label(&skill))))
}

fn skill_label(skill: &str) -> &'static str {
    match skill {
        "use of english" => "Use of English",
        "reading and use of english" => "Reading and Use of English",
        "reading and writing" => "Reading and Writing",
        "reading" | "cteni" => "Reading",
        "listening" | "poslech" => "Listening",
        "writing" | "psani" => "Writing",
        _ => "Speaking",
    }
}

/// The format of a numbered part of a Cambridge exam (2020+ formats).
fn cambridge_part(exams: &[&str], skill: &str, part: u8) -> Option<&'static str> {
    let reading = skill.contains("use of english") || matches!(skill, "reading" | "reading and writing" | "cteni");
    let writing = matches!(skill, "writing" | "psani");
    let has = |id| exams.contains(&id);
    let cae = has("cambridge-cae");
    if has("cambridge-fce") || cae || has("cambridge-cpe") {
        return match part {
            1 if writing => Some("essay"),
            _ if !reading => None,
            1 => Some("mc-cloze"),
            2 => Some("open-cloze"),
            3 => Some("word-formation"),
            4 => Some("key-word"),
            5 => Some("multiple-choice"),
            6 => Some(if cae { "matching" } else { "gapped-text" }),
            7 => Some(if cae { "gapped-text" } else { "matching" }),
            8 => Some("matching"),
            _ => None,
        };
    }
    if has("cambridge-pet") {
        return match part {
            1 if writing => Some("email"),
            2 if writing => Some("story"),
            _ if !reading => None,
            1 | 3 => Some("multiple-choice"),
            2 => Some("matching"),
            4 => Some("gapped-text"),
            5 => Some("mc-cloze"),
            6 => Some("open-cloze"),
            _ => None,
        };
    }
    if !(has("cambridge-ket") && reading) {
        return None;
    }
    match part {
        1 | 3 => Some("multiple-choice"),
        2 => Some("matching"),
        4 => Some("mc-cloze"),
        5 => Some("open-cloze"),
        6 => Some("email"),
        7 => Some("story"),
        _ => None,
    }
}
