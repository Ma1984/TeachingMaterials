//! The materials whose level is worth a look, the most doubtful first.

use crate::model::{Entry, Library, Origin, Status};
use serde::Serialize;
use tm_core::MaterialType;

#[derive(Clone, Copy, Debug, PartialEq, Eq, PartialOrd, Ord, Serialize)]
pub enum Doubt {
    /// The name says one level, the text looks two or more levels away.
    Conflict,
    /// Too little text for a good estimate.
    Unsure,
    /// Nothing to go by.
    Unknown,
}

/// Known words an estimate needs to be left alone. On texts cut to 80 words it is right (or its range is) in 65 % of cases,
/// on whole texts in 82 %.
pub const ENOUGH_WORDS: usize = 80;

pub fn doubt(e: &Entry) -> Option<Doubt> {
    if e.status == Status::Missing || e.kind.is_media() || e.types().contains(&MaterialType::AnswerKey) {
        return None;
    }
    let english = e.analysis.language.as_deref().is_none_or(|l| l == "en");
    match e.now.origin {
        Origin::Estimate if e.analysis.known_words < ENOUGH_WORDS => Some(Doubt::Unsure),
        Origin::Unknown if english => Some(Doubt::Unknown),
        // A short text says little against the name.
        Origin::Name if e.analysis.known_words >= 120 && !e.approximate => {
            let (low, max) = e.now.estimate?;
            let (a, b) = (e.now.level?.index(), e.now.level_max.or(e.now.level)?.index());
            let (c, d) = (low.index(), max.unwrap_or(low).index());
            (c >= b + 2 || a >= d + 2).then_some(Doubt::Conflict)
        }
        _ => None,
    }
}

pub fn queue(library: &Library) -> Vec<(&Entry, Doubt)> {
    let mut list: Vec<_> = library.entries.iter().filter_map(|e| Some((e, doubt(e)?))).collect();
    list.sort_by(|a, b| a.1.cmp(&b.1).then(a.0.analysis.known_words.cmp(&b.0.analysis.known_words)));
    list
}
