//! The behaviour tests of the C# version 0.3.0, carried over.

use tm_core::Cefr::*;
use tm_core::{Analysis, Document, LevelSource, MaterialType, analyze, lemma, markers, wordlist};

const A1_TEXT: &str = include_str!("samples/a1.txt");
const A2_STORY: &str = include_str!("samples/a2story.txt");
const B1_ARTICLE: &str = include_str!("samples/b1article.txt");
const B2_ARTICLE: &str = include_str!("samples/b2article.txt");
const B2_TEXT: &str = include_str!("samples/b2.txt");
const C1_TEXT: &str = include_str!("samples/c1.txt");

fn run(path: &str, text: &str) -> Analysis {
    analyze(&Document { path, text, ..Default::default() })
}

#[test]
fn word_list_is_loaded_with_levels() {
    assert!(wordlist::len() > 8000);
    for (word, level) in [("dog", Some(A1)), ("dogs", Some(A1)), ("went", Some(A1)), ("running", Some(A1)), ("proliferation", Some(C2)), ("qwertyuiop", None)] {
        assert_eq!(wordlist::level_of(word), level, "{word}");
    }
}

#[test]
fn level_is_estimated_from_content() {
    for (text, min, max) in [(A1_TEXT, A1, A2), (A2_STORY, A1, A2), (B1_ARTICLE, B1, B2), (B2_ARTICLE, B1, C1), (B2_TEXT, B1, C2), (C1_TEXT, B2, C2)] {
        let a = run("texts/sample.docx", text);
        assert_eq!(a.level_source, LevelSource::Content);
        let level = a.level.unwrap();
        assert!((min..=max).contains(&level), "{level:?} is not in {min:?}..{max:?}: {}", &text[..30]);
    }
}

#[test]
fn level_comes_from_the_path() {
    for (path, level, max) in [
        ("English/B1/Grammar/past simple.docx", B1, None),
        ("English/Pre-intermediate/test.docx", A2, Some(B1)),
        ("Materials/A2-B1 speaking cards.pdf", A2, Some(B1)),
        ("Exams/PET reading part 1.pdf", B1, None),
        ("Upper intermediate/Unit 3.docx", B2, None),
        ("Začátečníci/barvy.docx", A1, None),
        ("English/B1plus revision.docx", B1, None),
        ("Speaking/A2 B1 cards.docx", A2, Some(B1)),
        ("Angličtina/8. třída/test.docx", A2, None),
        ("Project 3/Unit 2 test.docx", A2, None),
        ("Kids/Kid's Box/colours.docx", A1, None),
        ("B1/extra A2 quiz.docx", A2, None),
    ] {
        let a = run(path, C1_TEXT);
        assert_eq!((a.level_source, a.level, a.level_max), (LevelSource::Path, Some(level), max), "{path}");
    }
    assert_eq!(markers::in_name("my pet"), None);
    assert_eq!(markers::in_name("Unit 12 exercise"), None);
}

#[test]
fn level_stated_in_the_text() {
    for start in ["Food vocabulary\nLevel: A2\n", "English A2 – Unit 3\nName: ________\n"] {
        let a = run("worksheets/unit3.docx", &format!("{start}{C1_TEXT}"));
        assert_eq!((a.level_source, a.level), (LevelSource::Text, Some(A2)));
    }
    let labels = run("worksheets/unit3.docx", &format!("Exercise A1\nMatch the words.\nExercise B2\nFill in the gaps.\n{A1_TEXT}"));
    assert_ne!(labels.level_source, LevelSource::Text);
}

#[test]
fn types_from_name_and_text() {
    let test = run(
        "Tests/Present perfect test.docx",
        "Name: ______ Class: ____\n1. Complete the sentences. (5 points)\n2. Choose the correct form. (5 points)\nTotal: __/20",
    );
    assert!(test.types.contains(&MaterialType::Test) && test.types.contains(&MaterialType::Grammar) && test.has_topic("present-perfect"));
    assert!(run("Fun/Animals bingo.pdf", "Bingo! Play in groups.").types.contains(&MaterialType::Game));
    assert!(run("Písemky/opakování 6. třída.docx", "").types.contains(&MaterialType::Test));
}

#[test]
fn topics() {
    let food =
        "We had breakfast: bread, cheese and milk. For lunch I like soup and rice. Dinner is pizza or pasta with vegetables. Drinks: juice, tea, coffee.";
    assert!(run("unit5.docx", food).has_topic("food"));
    assert!(!run("unit5.docx", B2_TEXT).has_topic("food"));
    let bus = format!("{B1_ARTICLE}\nYesterday I went to school by bus, then I took a taxi and a tram home.");
    assert!(!run("reading/phones.docx", &bus).has_topic("transport"));
    let far = run("Transport/Year 7/Grammar/past simple.docx", A2_STORY);
    assert!(!far.has_topic("transport") && far.has_topic("past-simple"));
    let animals =
        "Animals: a dog, a cat, a horse, a cow, a lion, an elephant, a tiger and a monkey live here.\n".repeat(6) + "We ate bread, cheese, apples and soup.";
    assert_eq!(run("worksheet.docx", &animals).topics[0].id, "animals");
}

#[test]
fn czech_text_is_not_estimated() {
    let a = run(
        "cz.docx",
        "Toto je pracovní list pro žáky. Přečtěte si text a odpovězte na otázky, které jsou pod ním. Je to jednoduché a když nevíte, zeptejte se učitele.",
    );
    assert_eq!((a.language.as_deref(), a.level), (Some("cs"), None));
}

#[test]
fn lemmatizer() {
    for (form, lemma) in [("studied", "study"), ("stopped", "stop"), ("making", "make"), ("children", "child"), ("happier", "happy"), ("gently", "gentle")] {
        assert!(lemma::candidates(form).iter().any(|c| c == lemma), "{form}");
    }
}

#[test]
fn grammar_from_exercises() {
    let past = "Put the verbs in brackets in the correct form.\n1. I ________ (visit) my grandma yesterday.\n2. We ________ (go) to the cinema last weekend.\n\
                3. She ________ (not watch) TV last night.\n4. They ________ (buy) a new car two years ago.\n5. He ________ (play) football last Saturday.";
    let a = run("worksheets/unit 4.docx", past);
    assert!(a.topics.iter().any(|t| t.id == "past-simple" && t.from_exercises));
    assert!(a.types.contains(&MaterialType::Grammar) && a.exercises.contains(&"gap-fill".to_string()));
    let articles = "Choose the correct word.\n1. I've got (a / an / the) apple.\n2. Is there (a / an / the) university?\n3. (A / An / The) sun is hot.\n\
                    4. She is (a / an / the) engineer.\n5. There isn't (much / many) milk.";
    let a = run("ws.docx", articles);
    assert!(a.has_topic("articles") && !a.has_topic("countable"));
    let mixed = "1. I ____ (live) here since 2010.\n2. Have you ____ (be) to London yet?\n3. She ____ (already / finish) her homework.\n\
                 4. We ____ (see) that film last week.\n5. He ____ (lose) his keys yesterday.\n6. They ____ (move) to Brno two years ago.\n7. I ____ (never / eat) sushi so far.";
    let a = run("ws.docx", mixed);
    assert!(a.has_topic("present-perfect") && a.has_topic("past-simple"));
}

#[test]
fn exercise_formats() {
    for (rubric, format) in [
        ("Use the word given in capitals at the end of some of the lines to form a word that fits in the gap.", "word-formation"),
        ("Complete the second sentence so that it has a similar meaning to the first sentence, using the word given.", "key-word"),
        ("For questions 1-8, read the text below and decide which answer (A, B, C or D) best fits each gap.", "mc-cloze"),
        ("Think of the word which best fits each gap. Use only one word in each gap.", "open-cloze"),
        ("Six sentences have been removed from the article. Choose from the sentences A-G.", "gapped-text"),
        ("Read the sentences. Are they true or false?", "true-false"),
        ("Put the words in the correct order to make questions.", "word-order"),
    ] {
        assert!(run("ws.docx", &format!("{rubric}\nSome text follows here.")).exercises.iter().any(|e| e == format), "{format}");
    }
    let fce = run("Exams/FCE/Use of English part 4.pdf", "Some sentences.");
    assert_eq!(fce.exam_part.as_deref(), Some("Use of English Part 4"));
    assert!(fce.exercises.contains(&"key-word".to_string()) && fce.has_topic("cambridge-fce") && fce.types.contains(&MaterialType::ExamPrep));
    assert!(run("KET/Reading part 5.docx", "").exercises.contains(&"open-cloze".to_string()));
    let story = run("reading.docx", &format!("{A2_STORY}\nThis story is about my email and a letter from my friend."));
    assert!(!story.exercises.iter().any(|e| e == "story" || e == "email"));
}
