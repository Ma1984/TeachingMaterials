use std::collections::BTreeSet;
use std::fs;
use std::io::Write;
use std::path::Path;
use tm_core::{Cefr::*, MaterialType};
use tm_library::relations::Relations;
use tm_library::scan::Summary;
use tm_library::search::{Filters, Index, Meaning, Sort, parse};
use tm_library::{Library, Origin, Status, lesson, model, review, scan, store::Store};

const A2_STORY: &str = include_str!("../../tm-core/tests/samples/a2story.txt");
const C1_TEXT: &str = include_str!("../../tm-core/tests/samples/c1.txt");

fn put(root: &Path, path: &str, text: &str) {
    let full = root.join(path);
    fs::create_dir_all(full.parent().unwrap()).unwrap();
    if path.ends_with(".docx") {
        let mut zip = zip::ZipWriter::new(fs::File::create(full).unwrap());
        zip.start_file("word/document.xml", zip::write::SimpleFileOptions::default()).unwrap();
        let body: String = text.lines().map(|l| format!("<w:p><w:r><w:t>{}</w:t></w:r></w:p>", l.replace('&', "&amp;"))).collect();
        write!(zip, "<w:document xmlns:w=\"w\"><w:body>{body}</w:body></w:document>").unwrap();
        zip.finish().unwrap();
    } else {
        fs::write(full, text).unwrap();
    }
}

fn library(files: &[(&str, &str)]) -> (tempfile::TempDir, Library) {
    let dir = tempfile::tempdir().unwrap();
    for (path, text) in files {
        put(dir.path(), path, text);
    }
    let mut library = Library::new(dir.path());
    library.check(true).unwrap();
    (dir, library)
}

fn id(library: &Library, path: &str) -> String {
    library.entries.iter().find(|e| e.path == path).unwrap_or_else(|| panic!("no {path}")).id.clone()
}

fn names(library: &Library, query: &str) -> Vec<String> {
    filtered(library, query, &Filters::default(), Sort::Best)
}

fn filtered(library: &Library, query: &str, filters: &Filters, sort: Sort) -> Vec<String> {
    let relations = Relations::build(library);
    Index::default().search(library, &relations, query, filters, sort).ids.iter().map(|i| library.entry(i).unwrap().file_name().to_string()).collect()
}

#[test]
fn a_folder_is_followed() {
    let (dir, mut library) =
        library(&[("English/B1/Past simple test.docx", A2_STORY), ("notes.txt", C1_TEXT), ("photo.jpg", "x"), ("~$lock.docx", "x"), (".git/a.txt", "x")]);
    assert_eq!(library.entries.len(), 3);
    let test = id(&library, "English/B1/Past simple test.docx");
    assert_eq!((library.entry(&test).unwrap().now.level, library.entry(&test).unwrap().now.origin), (Some(B1), Origin::Name));
    assert_eq!(library.check(true).unwrap(), Summary::default());

    // A renamed file keeps its edits; its new folder counts.
    library.entry_mut(&test).unwrap().edits.favorite = true;
    fs::create_dir_all(dir.path().join("A2")).unwrap();
    fs::rename(dir.path().join("English/B1/Past simple test.docx"), dir.path().join("A2/renamed.docx")).unwrap();
    assert_eq!(library.check(true).unwrap(), Summary { moved: 1, ..Default::default() });
    let e = library.entry(&test).unwrap();
    assert_eq!((e.path.as_str(), e.now.level, e.edits.favorite), ("A2/renamed.docx", Some(A2), true));

    put(dir.path(), "notes.txt", "Something else entirely.");
    fs::remove_file(dir.path().join("photo.jpg")).unwrap();
    assert_eq!(library.check(true).unwrap(), Summary { changed: 1, missing: 1, ..Default::default() });
    assert_eq!(library.entry(&id(&library, "photo.jpg")).unwrap().status, Status::Missing);
    put(dir.path(), "photo.jpg", "x");
    assert_eq!(library.check(true).unwrap(), Summary { restored: 1, ..Default::default() });

    put(dir.path(), "damaged.docx.pdf", "this is no pdf");
    assert_eq!(library.check(true).unwrap().errors, 1);
    assert_eq!(library.entry(&id(&library, "damaged.docx.pdf")).unwrap().status, Status::Error);
}

#[test]
fn a_missing_drive_changes_nothing() {
    let (dir, mut library) = library(&[("a.txt", A2_STORY)]);
    dir.close().unwrap();
    assert!(library.check(true).is_none());
    assert_eq!(library.entries[0].status, Status::Ok);
}

#[test]
fn saved_and_loaded() {
    let (_dir, mut library) = library(&[("x/a.txt", A2_STORY), ("x/b.txt", C1_TEXT)]);
    let data = tempfile::tempdir().unwrap();
    let store = Store::new(data.path());
    let a = id(&library, "x/a.txt");
    library.basket.push(a.clone());
    library.set_rule("x", Some((B2, None)));
    store.save(&library).unwrap();
    store.save(&library).unwrap();
    let loaded = store.load(&library.root);
    assert_eq!((loaded.basket, loaded.rules), (library.basket.clone(), library.rules.clone()));
    assert_eq!(loaded.entries[0].now.origin, Origin::FolderRule);
    // A damaged file: the backup is used.
    let file = fs::read_dir(data.path().join("Catalogs")).unwrap().map(|f| f.unwrap().path()).find(|p| p.extension().unwrap() == "gz").unwrap();
    fs::write(file, "damaged").unwrap();
    assert_eq!(store.load(&library.root).entries.len(), 2);
}

/// Catalogs of the C# versions 0.1 and 0.2 had no ids; the materials taken over from them must still be told apart.
#[test]
fn materials_without_ids_get_their_own() {
    let (_dir, mut library) = library(&[("a.txt", A2_STORY), ("b.txt", C1_TEXT), ("c.txt", A2_STORY)]);
    library.entries[0].id.clear();
    library.entries[1].id.clear();
    let twin = library.entries[0].id.clone();
    library.entries[2].id = twin;
    library.basket = vec![String::new()];
    let data = tempfile::tempdir().unwrap();
    let store = Store::new(data.path());
    store.save(&library).unwrap();
    let loaded = store.load(&library.root);
    let ids: BTreeSet<&str> = loaded.entries.iter().map(|e| e.id.as_str()).collect();
    assert_eq!(ids.len(), 3);
    assert!(!ids.contains(""));
    assert!(loaded.basket.is_empty());
    for e in &loaded.entries {
        assert_eq!(loaded.entry(&e.id).unwrap().path, e.path);
    }
}

#[test]
fn the_catalog_of_the_old_version_is_taken_over() {
    use sha2::{Digest, Sha256};
    let (dir, fresh) = library(&[("Unit 1/a.txt", A2_STORY)]);
    let e = &fresh.entries[0];
    let time = chrono::DateTime::from_timestamp_millis(e.modified).unwrap().format("%Y-%m-%dT%H:%M:%S%.3f4567Z");
    let old = format!(
        r#"{{"Format":1,"RootPath":"x","Entries":[{{"Id":"abc","RelativePath":"Unit 1/a.txt","Kind":"Text","Size":{},"LastWriteUtc":"{time}","Hash":"{}","Status":"Ok",
        "AddedUtc":"2026-09-01T10:00:00Z","Text":"stored text","Analysis":{{"AnalyzerVersion":3,"PageCount":2,"Level":"A1","Types":["Reading"]}},
        "Edits":{{"Level":"B1","LevelMax":"B2","Tags":["7.A"],"Note":"good","Favorite":true,"Rating":4}}}}],
        "FolderRules":[{{"Folder":"Unit 1","Level":"A2"}}],"Basket":["abc"],"LessonSets":[{{"Name":"Thursday","CreatedUtc":"2026-09-01T10:00:00Z","EntryIds":["abc"]}}]}}"#,
        e.size,
        e.hash.as_ref().unwrap()
    );
    let data = tempfile::tempdir().unwrap();
    fs::create_dir_all(data.path().join("Catalogs")).unwrap();
    let mut key = dir.path().to_string_lossy().into_owned();
    if cfg!(windows) {
        key = key.to_uppercase();
    }
    let hash: String = Sha256::digest(key.as_bytes()).iter().map(|b| format!("{b:02x}")).collect();
    let file = data.path().join("Catalogs").join(format!("{}.catalog.json.gz", &hash[..16]));
    let mut gz = flate2::write::GzEncoder::new(fs::File::create(&file).unwrap(), flate2::Compression::fast());
    gz.write_all(old.as_bytes()).unwrap();
    gz.finish().unwrap();
    let before = fs::read(&file).unwrap();

    let mut library = Store::new(data.path()).load(dir.path());
    assert_eq!(library.check(true).unwrap(), Summary::default());
    let e = library.entry("abc").unwrap();
    // Not read again: the stored text is still there.
    assert_eq!((e.text.as_str(), e.pages, e.now.level, e.now.level_max, e.now.origin), ("stored text", Some(2), Some(B1), Some(B2), Origin::Manual));
    assert_eq!((e.edits.tags.as_slice(), e.edits.note.as_str(), e.edits.favorite, e.edits.rating), (&["7.A".to_string()][..], "good", true, 4));
    assert_eq!((library.basket.len(), library.lessons[0].name.as_str(), library.rules[0].level), (1, "Thursday", A2));
    assert_eq!(fs::read(&file).unwrap(), before);
}

#[test]
fn queries_are_understood() {
    let meanings = |q: &str| parse(q).into_iter().map(|p| p.meaning).collect::<Vec<_>>();
    let topic = |id: &str| Meaning::Topic(id.into());
    assert_eq!(meanings("B1 hra jídlo"), [Meaning::Level(B1, None), Meaning::Type(MaterialType::Game), topic("food")]);
    assert_eq!(meanings("6. třída písemka minulý čas"), [Meaning::Level(A1, Some(A2)), Meaning::Type(MaterialType::Test), topic("past-simple")]);
    assert_eq!(meanings("a2-b1 past simple worksheet"), [Meaning::Level(A2, Some(B1)), topic("past-simple"), Meaning::Type(MaterialType::Worksheet)]);
    assert_eq!(meanings("předpřítomný čas"), [topic("present-perfect")]);
    assert_eq!(meanings("PET"), [topic("cambridge-pet")]);
    assert_eq!(meanings("my pet"), [Meaning::Words("my".into()), Meaning::Words("pet".into())]);
    assert_eq!(meanings("křížovka vánoce"), [Meaning::Exercise("crossword".into()), topic("christmas")]);
    assert_eq!(meanings("apple"), [Meaning::Words("apple".into())]);
    assert_eq!(
        meanings(r#""past simple" -key folder:"Unit 3" ext:pdf oblíbené"#),
        [
            Meaning::Phrase("past simple".into()),
            Meaning::Without("key".into()),
            Meaning::Folder("Unit 3".into()),
            Meaning::Extension("pdf".into()),
            Meaning::Favorite
        ]
    );
}

#[test]
fn search_finds_and_ranks() {
    let (_dir, mut library) = library(&[
        ("English/B1/Food taboo game.txt", "Play in teams."),
        ("English/B1/Present perfect test.txt", ""),
        ("English/A2/Pexeso jídlo.txt", ""),
        ("Reading/Hotel.txt", A2_STORY),
        ("Czech/pravopis.txt", "Doplňte správná písmena."),
    ]);
    assert_eq!(names(&library, "hra jídlo"), ["Food taboo game.txt", "Pexeso jídlo.txt"]);
    assert_eq!(names(&library, "B1 hra jidlo"), ["Food taboo game.txt"]);
    assert_eq!(names(&library, "B1").len(), 2);
    assert_eq!(names(&library, "hra test").len(), 3);
    assert_eq!(names(&library, "dinosaur"), ["Hotel.txt"]);
    assert_eq!(names(&library, "B1 -taboo"), ["Present perfect test.txt"]);
    assert_eq!(names(&library, "folder:czech"), ["pravopis.txt"]);
    assert!(names(&library, "nonsenseword").is_empty());
    // What the user set wins over the words in the name.
    let taboo = id(&library, "English/B1/Food taboo game.txt");
    library.entry_mut(&taboo).unwrap().edits.types = Some(vec![MaterialType::Speaking]);
    assert_eq!(names(&library, "hra jídlo"), ["Pexeso jídlo.txt"]);
    library.entry_mut(&taboo).unwrap().edits.tags = vec!["Páteční".into()];
    assert_eq!(names(&library, "patecni"), ["Food taboo game.txt"]);
}

#[test]
fn files_that_belong_together() {
    let (_dir, library) = library(&[
        ("T/Unit 3 test.txt", "one"),
        ("T/Unit 3 test v2.txt", "two"),
        ("T/Keys/Unit 3 test - klíč.txt", "three"),
        ("Old/Unit 3 test.txt", "one"),
        ("T/Key words food.txt", "four"),
        ("T/Past simple board game A2.txt", ""),
        ("T/Past simple test A2.txt", ""),
    ]);
    let r = Relations::build(&library);
    let test = id(&library, "T/Unit 3 test.txt");
    let list = |ids: &[String]| ids.iter().map(|i| library.entry(i).unwrap().path.clone()).collect::<BTreeSet<_>>();
    assert_eq!(list(r.copies(&test)), ["Old/Unit 3 test.txt".to_string()].into());
    assert_eq!(list(r.versions(&test)), ["T/Unit 3 test v2.txt".to_string()].into());
    assert_eq!(r.key(&test), Some(&id(&library, "T/Keys/Unit 3 test - klíč.txt")));
    assert!(!tm_library::relations::is_key(library.entry(&id(&library, "T/Key words food.txt")).unwrap()));
    // The level of a copy is known from the original.
    let (_dir2, copies) = self::library(&[("B1/a.txt", "one"), ("New/a.txt", "one")]);
    let copy = &copies.entry(&id(&copies, "New/a.txt")).unwrap().now;
    assert_eq!((copy.level, copy.origin), (Some(B1), Origin::Copy));
    let past = library.entry(&id(&library, "T/Past simple test A2.txt")).unwrap();
    let similar = r.similar(&library, past, 5);
    assert_eq!(similar.iter().map(|s| s.entry.path.as_str()).collect::<Vec<_>>(), ["T/Past simple board game A2.txt"]);
    assert!(similar[0].same_level && similar[0].topics.len() == 1);
}

/// Only what is clearly about the same thing: one shared topic is not enough at another level.
#[test]
fn similar_only_when_sure() {
    let (_dir, library) = library(&[
        ("Past simple test A2.txt", ""),
        ("Past simple game A2.txt", ""),
        ("Past simple quiz B1.txt", ""),
        ("Past simple essay C1.txt", ""),
        ("Food game A2.txt", ""),
    ]);
    let r = Relations::build(&library);
    let test = library.entry(&id(&library, "Past simple test A2.txt")).unwrap();
    let found: Vec<&str> = r.similar(&library, test, 5).iter().map(|s| s.entry.path.as_str()).collect();
    assert_eq!(found, ["Past simple game A2.txt"]);
}

#[test]
fn the_estimate_learns_from_the_library() {
    // This teacher calls "B2" what the model takes for a lower level.
    let mut files: Vec<(String, String)> = (0..40).map(|i| (format!("B2/{i}.txt"), format!("{A2_STORY}\nText number {i}."))).collect();
    files.push(("unsorted/new.txt".into(), A2_STORY.into()));
    let refs: Vec<(&str, &str)> = files.iter().map(|f| (f.0.as_str(), f.1.as_str())).collect();
    let (_dir, library) = library(&refs);
    assert_eq!(library.agreement.files, 40);
    assert!(library.agreement.shift > 0.5);
    let new = library.entry(&id(&library, "unsorted/new.txt")).unwrap();
    assert_eq!(new.now.origin, Origin::Estimate);
    assert!(tm_core::level::CURRENT.level_of(new.analysis.content_score.unwrap()).0 < new.now.level.unwrap());
}

#[test]
fn doubtful_levels_come_first() {
    let long = C1_TEXT.repeat(2);
    let (_dir, mut library) = library(&[("A1/essay.txt", &long), ("empty.txt", "Hello."), ("B1/fine.txt", ""), ("photo.jpg", "x")]);
    let queue = |l: &Library| review::queue(l).iter().map(|q| (q.0.path.clone(), q.1)).collect::<Vec<_>>();
    assert_eq!(queue(&library), [("A1/essay.txt".to_string(), review::Doubt::Conflict), ("empty.txt".to_string(), review::Doubt::Unknown)]);
    let essay = id(&library, "A1/essay.txt");
    library.entry_mut(&essay).unwrap().edits.level = Some(C1);
    library.refresh();
    assert_eq!(queue(&library).len(), 1);
}

#[test]
fn a_lesson_is_copied_without_overwriting() {
    let (_dir, library) = library(&[("a/test.txt", "1"), ("b/test.txt", "2")]);
    let target = tempfile::tempdir().unwrap();
    let ids = [id(&library, "a/test.txt"), id(&library, "b/test.txt")];
    assert_eq!(lesson::copy_to(&library, &ids, target.path()).unwrap().copied, 2);
    assert!(target.path().join("test.txt").exists() && target.path().join("test (2).txt").exists());
}

#[test]
fn folders() {
    assert!(model::inside("", "a/b") && model::inside("A", "a/b") && !model::inside("a", "ab"));
    assert!(scan::list(Path::new("/no/such/folder"), true).is_none());
}

#[test]
fn every_label_finds_what_it_names() {
    use tm_core::{exercises, topics};
    let one = |label: &str| parse(label).into_iter().map(|p| p.meaning).collect::<Vec<_>>();
    let mut wrong = Vec::new();
    let mut check = |label: &str, wanted: Meaning| {
        if one(label) != [wanted] {
            wrong.push(format!("{label}: {:?}", one(label)));
        }
    };
    for t in MaterialType::ALL {
        check(t.labels().0, Meaning::Type(t));
        check(t.labels().1, Meaning::Type(t));
    }
    for t in topics::ALL.iter() {
        check(t.english, Meaning::Topic(t.id.into()));
        check(t.czech, Meaning::Topic(t.id.into()));
    }
    // "Word order" is a grammar topic and an exercise; the topic wins.
    for f in exercises::ALL.iter().filter(|f| f.id != "word-order") {
        check(f.english, Meaning::Exercise(f.id.into()));
        check(f.czech, Meaning::Exercise(f.id.into()));
    }
    assert!(wrong.is_empty(), "{wrong:#?}");
}

#[test]
fn browsing_with_filters_only() {
    let (_dir, mut library) = library(&[
        ("English/B1/Food taboo game.txt", ""),
        ("English/B1/Past simple food test.txt", ""),
        ("English/A2/Past simple test.txt", ""),
        ("Czech/pravopis.txt", "Doplňte do vět správná písmena a pak je přečtěte. Které slovo je podle vás nejtěžší a proč?"),
        ("notes.txt", ""),
    ]);
    let run = |l: &Library, f: &Filters| filtered(l, "", f, Sort::Name);
    // Alternatives inside one filter, all filters together.
    let levels = Filters { levels: vec![A2, B1], ..Default::default() };
    assert_eq!(run(&library, &levels).len(), 3);
    assert_eq!(run(&library, &Filters { types: vec![MaterialType::Test], ..levels.clone() }).len(), 2);
    let both = Filters { topics: vec!["past-simple".into(), "food".into()], ..Default::default() };
    assert_eq!(run(&library, &both), ["Past simple food test.txt"]);
    assert_eq!(names(&library, "minulý čas jídlo"), ["Past simple food test.txt"]);
    // Typed words and ticked filters work together.
    assert_eq!(filtered(&library, "test", &Filters { levels: vec![A2], ..Default::default() }, Sort::Best), ["Past simple test.txt"]);
    assert_eq!(run(&library, &Filters { languages: vec!["cs".into()], ..Default::default() }), ["pravopis.txt"]);
    assert_eq!(run(&library, &Filters { folder: Some("English/B1".into()), ..Default::default() }).len(), 2);

    // The counts say what one more tick would give: a filter does not hide its own other values.
    let relations = Relations::build(&library);
    let found = Index::default().search(&library, &relations, "", &Filters { levels: vec![A2], ..Default::default() }, Sort::Best);
    assert_eq!(found.levels[1..3], [(A2, 1), (B1, 2)]);
    assert_eq!((found.no_level, found.ids.len()), (2, 1));
    let found = Index::default().search(&library, &relations, "", &Filters { folder: Some("English".into()), ..Default::default() }, Sort::Best);
    assert_eq!(found.folders, [("English/A2".to_string(), 1), ("English/B1".to_string(), 2)]);

    let taboo = id(&library, "English/B1/Food taboo game.txt");
    library.entry_mut(&taboo).unwrap().edits.rating = 5;
    assert_eq!(run(&library, &Filters { rating: 4, ..Default::default() }), ["Food taboo game.txt"]);
    assert_eq!(filtered(&library, "", &Filters::default(), Sort::Rating)[0], "Food taboo game.txt");
    assert_eq!(filtered(&library, "", &Filters::default(), Sort::Level)[0], "Past simple test.txt");
    assert_eq!(parse("type:game level:b1")[0].meaning, Meaning::Type(MaterialType::Game));
}
