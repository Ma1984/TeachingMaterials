//! The settings, in "app.json" next to the libraries. The folder and language of the C# version are taken over once.

use serde::{Deserialize, Serialize};
use std::fs;
use std::path::{Path, PathBuf};
use tm_core::{Cefr, FileKind, MaterialType};
use tm_library::search::{Filters, Sort};

#[derive(Clone, Debug, Serialize, Deserialize)]
#[serde(default)]
pub struct Settings {
    /// "cs", "en" or "" for the language of the system.
    pub language: String,
    pub root: Option<PathBuf>,
    /// Also list pictures, audio and video.
    pub media: bool,
    /// Follow changes in the folder while the app is open.
    pub auto_check: bool,
    /// Folders used before, the latest first.
    pub recent: Vec<PathBuf>,
    /// "light", "dark", "grey" or "" for the look of the system.
    pub theme: String,
    pub sort: Sort,
    /// The panel of filters is shown.
    pub filters_open: bool,
    pub saved: Vec<SavedSearch>,
}

/// A search kept under a name.
#[derive(Clone, Debug, Default, PartialEq, Serialize, Deserialize)]
#[serde(default)]
pub struct SavedSearch {
    pub name: String,
    pub query: String,
    pub filters: Filters,
}

impl Default for Settings {
    fn default() -> Self {
        Settings {
            language: String::new(),
            root: None,
            media: true,
            auto_check: true,
            recent: Vec::new(),
            theme: String::new(),
            sort: Sort::Best,
            filters_open: true,
            saved: Vec::new(),
        }
    }
}

#[derive(Default, Deserialize)]
#[serde(rename_all = "PascalCase", default)]
struct Old {
    language: String,
    catalog_root: Option<PathBuf>,
    include_media: Option<bool>,
    auto_check: Option<bool>,
    recent_roots: Vec<PathBuf>,
    theme: String,
    saved_searches: Vec<OldSearch>,
}

#[derive(Default, Deserialize)]
#[serde(rename_all = "PascalCase", default)]
struct OldSearch {
    name: String,
    text: String,
    levels: Vec<String>,
    unknown_level: bool,
    types: Vec<String>,
    topics: Vec<String>,
    languages: Vec<String>,
    kinds: Vec<String>,
    tags: Vec<String>,
    exercises: Vec<String>,
    favorites_only: bool,
}

impl OldSearch {
    fn convert(self) -> SavedSearch {
        let kind = |k: &String| serde_json::from_value::<FileKind>(k.clone().into()).ok();
        SavedSearch {
            name: self.name,
            query: self.text,
            filters: Filters {
                levels: self.levels.iter().filter_map(|l| Cefr::parse(l)).collect(),
                no_level: self.unknown_level,
                types: self.types.iter().filter_map(|t| MaterialType::parse(t)).collect(),
                topics: self.topics,
                languages: self.languages,
                kinds: self.kinds.iter().filter_map(kind).collect(),
                tags: self.tags,
                exercises: self.exercises,
                favorite: self.favorites_only,
                ..Default::default()
            },
        }
    }
}

impl Settings {
    pub fn load(dir: &Path) -> Settings {
        if let Some(s) = read(&dir.join("app.json")) {
            return s;
        }
        let old: Old = read(&dir.join("settings.json")).unwrap_or_default();
        let language = match old.language.as_str() {
            "Czech" => "cs",
            "English" => "en",
            _ => "",
        };
        Settings {
            language: language.into(),
            root: old.catalog_root,
            media: old.include_media.unwrap_or(true),
            auto_check: old.auto_check.unwrap_or(true),
            recent: old.recent_roots,
            theme: match old.theme.as_str() {
                "Light" => "light",
                "Dark" => "dark",
                "Grey" => "grey",
                _ => "",
            }
            .into(),
            saved: old.saved_searches.into_iter().map(OldSearch::convert).collect(),
            ..Default::default()
        }
    }

    pub fn save(&self, dir: &Path) -> std::io::Result<()> {
        fs::create_dir_all(dir)?;
        let temp = dir.join("app.json.tmp");
        fs::write(&temp, serde_json::to_vec_pretty(self)?)?;
        fs::rename(temp, dir.join("app.json"))
    }
}

fn read<T: for<'de> Deserialize<'de>>(path: &Path) -> Option<T> {
    serde_json::from_slice(&fs::read(path).ok()?).ok()
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn the_settings_of_the_old_version_are_taken_over() {
        let dir = std::env::temp_dir().join(format!("tm-settings-{}", std::process::id()));
        fs::create_dir_all(&dir).unwrap();
        let old = r#"{"Language":"Czech","Theme":"Grey","CatalogRoot":"/x","IncludeMedia":false,"AutoCheck":true,"RecentRoots":["/x","/y"],
            "SavedSearches":[{"Name":"B1 games","Text":"food","Levels":["B1"],"Types":["Game"],"Kinds":["Pdf"],"FavoritesOnly":true}]}"#;
        fs::write(dir.join("settings.json"), old).unwrap();
        let s = Settings::load(&dir);
        assert_eq!((s.language.as_str(), s.theme.as_str(), s.media, s.recent.len()), ("cs", "grey", false, 2));
        let f = &s.saved[0].filters;
        assert_eq!(
            (s.saved[0].query.as_str(), &f.levels[..], &f.types[..], &f.kinds[..], f.favorite),
            ("food", &[Cefr::B1][..], &[MaterialType::Game][..], &[FileKind::Pdf][..], true)
        );
        s.save(&dir).unwrap();
        assert_eq!(Settings::load(&dir).saved, s.saved);
        fs::remove_dir_all(dir).unwrap();
    }
}
