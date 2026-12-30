//! Copies the materials in the basket to a folder: a USB stick, a folder to print from…

use crate::model::Library;
use serde::Serialize;
use std::path::{Path, PathBuf};

#[derive(Debug, Default, PartialEq, Eq, Serialize)]
pub struct Copied {
    pub copied: usize,
    pub missing: usize,
    pub errors: Vec<String>,
    /// Where they went, to name it to the user.
    pub folder: String,
}

/// Nothing is overwritten: a file of the same name gets " (2)", " (3)"…
pub fn copy_to(library: &Library, ids: &[String], target: &Path) -> std::io::Result<Copied> {
    std::fs::create_dir_all(target)?;
    let mut result = Copied { folder: target.to_string_lossy().into_owned(), ..Copied::default() };
    for e in ids.iter().filter_map(|id| library.entry(id)) {
        let source = library.full_path(e);
        if !source.is_file() {
            result.missing += 1;
            continue;
        }
        match std::fs::copy(&source, free_name(target, e.file_name())) {
            Ok(_) => result.copied += 1,
            Err(error) => result.errors.push(format!("{}: {error}", e.file_name())),
        }
    }
    Ok(result)
}

fn free_name(folder: &Path, name: &str) -> PathBuf {
    let (stem, extension) = name.rsplit_once('.').unwrap_or((name, ""));
    let mut path = folder.join(name);
    let mut n = 2;
    while path.exists() {
        path = folder.join(format!("{stem} ({n}).{extension}"));
        n += 1;
    }
    path
}
