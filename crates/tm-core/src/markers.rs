//! Finds a level that a name or text states: "B1", "A2-B1", "Pre-intermediate", "PET", "Level: A2".

use crate::model::{Cefr, Cefr::*, Marker};
use crate::{is_match, rx, text};
use fancy_regex::{Captures, Regex};
use std::sync::LazyLock;

macro_rules! patterns {
    ($($name:ident = $pattern:expr;)*) => { $(static $name: LazyLock<Regex> = LazyLock::new(|| rx($pattern));)* };
}

patterns! {
    CODE_RANGE = r"(?<![\p{L}\d])([abc][12])\+?\s*(?:-|–|/|to|\+|&|\s)\s*([abc][12])(?:\+|plus)?(?![\p{L}\d])";
    CODE = r"(?<![\p{L}\d])([abc][12])(?:\+|\s?plus)?(?![\p{L}\d])";
    CZECH_GRADE = r"(?<![\p{L}\d])([1-9])\s*\.?\s*(?:trida|tr\.|rocnik zs|tř)(?![\p{L}])";
    PROJECT = r"(?<![\p{L}])project\s*([1-5])(?![\d])";
    YOUNG_SERIES = r"(?<![\p{L}])(?:kid'?s box|happy house|happy street|chit chat|super minds|hello kids)(?![\p{L}])";
    HEADING_RANGE = r"(?<![\p{L}\d])([ABC][12])\+?\s*(?:-|–|/)\s*([ABC][12])(?![\p{L}\d])";
    HEADING_CODE = r"(?<![\p{L}\d])([ABC][12])\+?(?![\p{L}\d)\.])";
    EXERCISE_LABEL = r"(?i)\b(?:exercise|ex\.|task|part|question|cviceni|cvičení|úkol|ukol|answer)\b";
    TEXT_RANGE = r"(?:level|cefr|uroven|urovne)\s*:?\s*([abc][12])\s*(?:-|–|/|to)\s*([abc][12])(?![\p{L}\d])";
    LABELED_CODE = r"(?:level|cefr|uroven|urovne)\s*:?\s*\(?([abc][12])(?![\p{L}\d])|(?<![\p{L}\d])\(?([abc][12])\)?\s*level";
    LABELED_WORD = r"(?:level|uroven)\s*:?\s*((?:upper|pre)?[- ]?intermediate|elementary|beginners?|advanced|proficiency|starters?)";
    EXAM = r"(?<![\p{L}\d])(?:KET|PET|FCE|CAE|CPE)(?![\p{L}\d])";
}

/// Level words. The order matters: "upper-intermediate" and "pre-intermediate" come before "intermediate".
static WORDS: LazyLock<Vec<(Regex, Cefr, Option<Cefr>)>> = LazyLock::new(|| {
    vec![
        (rx(r"(?<![\p{L}])upper[- ]?intermediate|(?<![\p{L}])upper[- ]?int(?![\p{L}])|stredne pokrocil"), B2, None),
        (rx(r"(?<![\p{L}])pre[- ]?intermediate|(?<![\p{L}])pre[- ]?int(?![\p{L}])|mirne pokrocil"), A2, Some(B1)),
        (rx(r"(?<![\p{L}])intermediate(?![\p{L}])"), B1, None),
        (rx(r"(?<![\p{L}])elementary(?![\p{L}])"), A2, None),
        (rx(r"(?<![\p{L}])(?:beginners?|starter|zacatecnic\w*)(?![\p{L}])"), A1, None),
        (rx(r"(?<![\p{L}])(?:advanced|pokrocili)(?![\p{L}])"), C1, None),
        (rx(r"(?<![\p{L}])proficiency(?![\p{L}])"), C2, None),
        (rx(r"(?<![\p{L}])flyers(?![\p{L}])"), A2, None),
        (rx(r"(?<![\p{L}])(?:starters|movers)(?![\p{L}])"), A1, None),
    ]
});

/// The level stated in one file or folder name.
pub fn in_name(name: &str) -> Option<Marker> {
    let folded = text::fold(name).replace('_', " ");
    if let Some(m) = range(&CODE_RANGE, &folded).or_else(|| code(&CODE, &folded)).or_else(|| level_word(&folded)) {
        return Some(m);
    }
    if let Some(c) = captures(&CZECH_GRADE, &folded) {
        // Czech basic school (RVP ZV): A1 by the end of grade 5, A2 by the end of grade 9.
        let (level, max) = match group(&c, 1) {
            "1" | "2" | "3" | "4" | "5" => (A1, None),
            "6" | "7" => (A1, Some(A2)),
            _ => (A2, None),
        };
        return Some(Marker { level, max, evidence: group(&c, 0).into() });
    }
    if let Some(c) = captures(&PROJECT, &folded) {
        let (level, max) = match group(&c, 1) {
            "1" => (A1, None),
            "2" => (A1, Some(A2)),
            "3" => (A2, None),
            "4" => (A2, Some(B1)),
            _ => (B1, None),
        };
        return Some(Marker { level, max, evidence: group(&c, 0).into() });
    }
    if let Some(c) = captures(&YOUNG_SERIES, &folded) {
        return Some(Marker { level: A1, max: None, evidence: group(&c, 0).into() });
    }
    // Exam acronyms only in capitals ("PET", not "my pet").
    captures(&EXAM, name).map(|c| {
        let level = match group(&c, 0) {
            "KET" => A2,
            "PET" => B1,
            "FCE" => B2,
            "CAE" => C1,
            _ => C2,
        };
        Marker { level, max: None, evidence: group(&c, 0).into() }
    })
}

/// A level stated near the start of a document ("Level: A2", "CEFR B1", a heading "ELEMENTARY").
pub fn in_text(body: &str) -> Option<Marker> {
    let head = text::fold(&body.chars().take(1500).collect::<String>());
    if let Some(m) = range(&TEXT_RANGE, &head) {
        return Some(m);
    }
    if let Some(c) = captures(&LABELED_CODE, &head)
        && let Some(level) = c.get(1).or(c.get(2)).and_then(|m| Cefr::parse(m.as_str()))
    {
        return Some(Marker { level, max: None, evidence: group(&c, 0).trim().into() });
    }
    if let Some(c) = captures(&LABELED_WORD, &head)
        && let Some(m) = level_word(group(&c, 1))
    {
        return Some(Marker { evidence: group(&c, 0).trim().into(), ..m });
    }
    let start: String = body.chars().take(600).collect();
    start
        .lines()
        .map(str::trim)
        .filter(|l| !l.is_empty())
        .take(4)
        .filter(|l| l.chars().count() <= 80 && !is_match(&EXERCISE_LABEL, l))
        .find_map(|l| range(&HEADING_RANGE, l).or_else(|| code(&HEADING_CODE, l)).or_else(|| level_word(&text::fold(l))))
}

fn level_word(folded: &str) -> Option<Marker> {
    WORDS.iter().find_map(|(re, level, max)| captures(re, folded).map(|c| Marker { level: *level, max: *max, evidence: group(&c, 0).into() }))
}

fn range(re: &Regex, s: &str) -> Option<Marker> {
    let c = captures(re, s)?;
    let (a, b) = (Cefr::parse(group(&c, 1))?, Cefr::parse(group(&c, 2))?);
    Some(Marker { level: a.min(b), max: (a != b).then(|| a.max(b)), evidence: group(&c, 0).trim().into() })
}

fn code(re: &Regex, s: &str) -> Option<Marker> {
    let c = captures(re, s)?;
    Some(Marker { level: Cefr::parse(group(&c, 1))?, max: None, evidence: group(&c, 0).trim().into() })
}

fn captures<'t>(re: &Regex, s: &'t str) -> Option<Captures<'t>> {
    re.captures(s).ok().flatten()
}

fn group<'t>(c: &Captures<'t>, i: usize) -> &'t str {
    c.get(i).map_or("", |m| m.as_str())
}
