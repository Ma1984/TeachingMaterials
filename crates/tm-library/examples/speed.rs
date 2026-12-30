//! Times the usual operations on a folder: cargo run --release -p tm-library --example speed -- <folder>

use std::time::Instant;
use tm_library::{
    Library,
    relations::Relations,
    review,
    search::{Filters, Index, Sort},
    store::Store,
};

fn time<T>(what: &str, f: impl FnOnce() -> T) -> T {
    let start = Instant::now();
    let result = f();
    println!("{what}: {:.0} ms", start.elapsed().as_secs_f64() * 1000.0);
    result
}

fn main() {
    let root = std::env::args().nth(1).expect("a folder");
    let mut library = Library::new(root.as_ref());
    time("first check", || library.check(true));
    println!("{} files", library.entries.len());
    time("next check", || library.check(true));
    let relations = time("relations", || Relations::build(&library));
    let mut index = Index::default();
    time("first search", || index.search(&library, &relations, "B1 travel", &Filters::default(), Sort::Best));
    let found = time("next search", || index.search(&library, &relations, "B1 government hospital", &Filters::default(), Sort::Best));
    println!("{} found", found.ids.len());
    time("levels after an edit", || library.refresh());
    time("review list", || review::queue(&library).len());
    let dir = std::env::temp_dir().join("tm-speed");
    let store = Store::new(&dir);
    time("save", || store.save(&library).unwrap());
    time("load", || store.load(&library.root));
    let _ = std::fs::remove_dir_all(dir);
}
