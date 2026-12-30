//! File and folder names prepared for the rules. Teachers name files well, but in their own way: "PresentPerfectTest",
//! "past_simple", "PET reading", "Key words".

use crate::{rx, text, whole_words};
use regex::Regex;
use std::borrow::Cow;
use std::sync::LazyLock;

/// Phrases that look like a type or topic in a name but are not ("key words" is no answer key).
static EXCLUDED: LazyLock<Vec<(&'static str, Regex)>> =
    LazyLock::new(|| include_str!("../data/names-exclude.txt").lines().filter_map(|l| l.split_once('|')).map(|(id, p)| (id, whole_words(p))).collect());

static PET: LazyLock<fancy_regex::Regex> = LazyLock::new(|| rx(r"(?<![\p{L}\d])PET(?![\p{L}\d])"));

pub struct Name {
    /// Every folder, the file name and the title.
    pub full: String,
    /// The nearest folder, the file name and the title.
    pub near: String,
}

impl Name {
    /// `segments`: folders and the file name without its extension.
    pub fn new(segments: &[String], title: &str) -> Name {
        let join = |s: &[String]| {
            let raw = format!("{} / {title}", s.join(" / "));
            // "PET" in capitals is the exam, "pet" an animal.
            let raw = PET.replace_all(&raw, "b1 preliminary").into_owned();
            text::fold(&split_camel_case(&raw)).replace('_', " ")
        };
        Name { full: join(segments), near: join(&segments[segments.len().saturating_sub(2)..]) }
    }

    /// The full name without the phrases that would be mistaken for a type or topic.
    pub fn without(&self, id: &str) -> Cow<'_, str> {
        match EXCLUDED.iter().find(|e| e.0 == id) {
            Some((_, re)) => re.replace_all(&self.full, " "),
            None => Cow::Borrowed(&self.full),
        }
    }
}

/// "PresentPerfectTest" → "Present Perfect Test".
pub fn split_camel_case(name: &str) -> String {
    let mut out = String::with_capacity(name.len() + 8);
    let mut previous_lower = false;
    for c in name.chars() {
        if previous_lower && c.is_uppercase() {
            out.push(' ');
        }
        previous_lower = c.is_lowercase();
        out.push(c);
    }
    out
}
