//! Checks a folder of materials without the app and prints what was found, and how well the estimated levels agree with
//! the levels in the names. Changes nothing on the disk.
//!
//!     cargo run --release -p tm-eval --bin check-folder -- "G:\My Drive\English"

use tm_library::{Library, Status, review, store};

fn main() {
    let args: Vec<String> = std::env::args().skip(1).collect();
    let Some(root) = args.first() else {
        eprintln!("usage: check-folder <folder> [--list]");
        std::process::exit(2);
    };
    let start = std::time::Instant::now();
    let mut library = Library::new(&store::normalize(root.as_ref()));
    if library.check(true).is_none() {
        eprintln!("The folder is not available: {root}");
        std::process::exit(1);
    }
    for e in library.entries.iter().filter(|e| e.status == Status::Error || args.iter().any(|a| a == "--list")) {
        let range = |l: Option<tm_core::Cefr>, m: Option<tm_core::Cefr>| {
            format!("{}{}", l.map_or("?".into(), |l| format!("{l:?}")), m.map_or(String::new(), |m| format!("-{m:?}")))
        };
        println!(
            "{}\t{} ({:?})\ttext {}\t{:?}\t{}\t{} words\t{}",
            e.path,
            range(e.now.level, e.now.level_max),
            e.now.origin,
            e.now.estimate.map_or("?".into(), |x| range(Some(x.0), x.1)),
            e.types(),
            e.topics().join(" "),
            e.analysis.word_count,
            e.error.as_deref().unwrap_or("")
        );
    }
    let a = library.agreement;
    let percent = |n: usize| 100.0 * n as f64 / a.files.max(1) as f64;
    println!("{} files in {:.1} s, {} to review", library.entries.len(), start.elapsed().as_secs_f64(), review::queue(&library).len());
    println!("Estimate against {} stated levels: {:.0} % agree, {:.0} % within one level (shift {:+.2})", a.files, percent(a.exact), percent(a.near), a.shift);
}
