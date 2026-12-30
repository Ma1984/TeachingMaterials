//! Typical file names of a Czech teacher of English, with what must ("Test") and must not ("!AnswerKey") be found.

use tm_core::{Document, analyze};

#[test]
fn file_names() {
    let mut failures = Vec::new();
    for line in include_str!("names.tsv").lines() {
        let (path, expected) = line.split_once('\t').expect("path<TAB>expected");
        let a = analyze(&Document { path, ..Default::default() });
        let found: Vec<String> =
            a.types.iter().map(|t| format!("{t:?}")).chain(a.topics.iter().map(|t| t.id.clone())).chain(a.exercises.iter().cloned()).collect();
        for e in expected.split_whitespace() {
            let (wanted, id) = e.strip_prefix('!').map_or((true, e), |id| (false, id));
            if found.iter().any(|f| f == id) != wanted {
                failures.push(format!("{path}: {e} (found {found:?})"));
            }
        }
    }
    assert!(failures.is_empty(), "\n{}", failures.join("\n"));
}

#[test]
fn everyday_phrases_are_no_grammar_topic() {
    let text = "My grandfather used to live in a village. He used to have a lot of animals and a lot of time.\nNow he has got a flat in the town. I wish I could visit him more.";
    let a = analyze(&Document { path: "story.docx", text, ..Default::default() });
    assert!(!["used-to", "countable", "have-got", "wishes"].iter().any(|id| a.has_topic(id)));
    let heading = analyze(&Document { path: "unit 4.docx", text: "Used to\nComplete the sentences.", ..Default::default() });
    assert!(heading.has_topic("used-to"));
}

#[test]
fn an_exercise_is_as_hard_as_its_grammar() {
    let sentence =
        |i: usize| format!("{i}. I ________ (live) in this house since {}.\n{i}. She ________ (already / finish) her homework and her tea.\n", 2000 + i);
    let text = format!("Complete the sentences.\n{}", (1..8).map(sentence).collect::<String>());
    let a = analyze(&Document { path: "ws.docx", text: &text, ..Default::default() });
    assert!(a.has_topic("present-perfect"));
    assert_eq!(a.content_level, Some(tm_core::Cefr::A1));
    assert!(a.level_max.or(a.level) >= Some(tm_core::Cefr::A2), "{:?} {:?}", a.level, a.level_max);
}
