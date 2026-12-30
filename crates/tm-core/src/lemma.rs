//! Possible base forms of an English word form ("studied" → "study"). Generous: callers look the candidates up in a
//! word list, so wrong candidates do no harm.

use std::collections::HashMap;
use std::sync::LazyLock;

static IRREGULAR: LazyLock<HashMap<&'static str, &'static str>> = LazyLock::new(|| {
    let mut map = HashMap::new();
    for line in include_str!("../data/irregular.txt").lines() {
        if let Some((base, forms)) = line.split_once(':') {
            for form in forms.split_whitespace() {
                map.entry(form).or_insert(base);
            }
        }
    }
    map
});

pub fn candidates(word: &str) -> Vec<String> {
    let mut out: Vec<String> = Vec::new();
    if let Some(base) = IRREGULAR.get(word) {
        out.push((*base).into());
    }
    if let Some(stem) = word.strip_suffix("'s") {
        out.push(stem.into());
    }
    if word.chars().count() <= 3 {
        return out;
    }
    // Plurals and 3rd person: cities → city, boxes → box, cats → cat.
    if let Some(stem) = word.strip_suffix("ies") {
        out.push(format!("{stem}y"));
    }
    if let Some(stem) = word.strip_suffix("es") {
        out.push(stem.into());
    }
    if word.ends_with('s') && !word.ends_with("ss") {
        out.push(word[..word.len() - 1].into());
    }
    // Past: studied → study, liked → like, stopped → stop.
    if let Some(stem) = word.strip_suffix("ied") {
        out.push(format!("{stem}y"));
    }
    if let Some(stem) = word.strip_suffix("ed") {
        push_stem(&mut out, stem);
    }
    // -ing: running → run, making → make, lying → lie.
    if let Some(stem) = word.strip_suffix("ing").filter(|s| s.chars().count() > 1) {
        push_stem(&mut out, stem);
        if let Some(short) = stem.strip_suffix('y') {
            out.push(format!("{short}ie"));
        }
    }
    // Comparatives: bigger → big, nicer → nice, happier → happy.
    for suffix in ["er", "est"] {
        if let Some(stem) = word.strip_suffix(suffix) {
            if let Some(short) = stem.strip_suffix('i') {
                out.push(format!("{short}y"));
            }
            push_stem(&mut out, stem);
        }
    }
    // Adverbs: quickly → quick, happily → happy, gently → gentle.
    if let Some(stem) = word.strip_suffix("ily") {
        out.push(format!("{stem}y"));
    }
    if let Some(stem) = word.strip_suffix("ly") {
        out.push(stem.into());
        out.push(format!("{stem}le"));
    }
    for suffix in ["ness", "ment", "ful", "less"] {
        if let Some(stem) = word.strip_suffix(suffix).filter(|s| s.chars().count() > 2) {
            out.push(stem.into());
        }
    }
    out
}

fn push_stem(out: &mut Vec<String>, stem: &str) {
    out.push(stem.into());
    out.push(format!("{stem}e"));
    let b = stem.as_bytes();
    if b.len() >= 3 && b[b.len() - 1] == b[b.len() - 2] && b"bdgklmnprtz".contains(&b[b.len() - 1]) {
        out.push(stem[..stem.len() - 1].into());
    }
}
