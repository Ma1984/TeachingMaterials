use serde::{Deserialize, Serialize};

/// Common European Framework of Reference levels, in order of difficulty.
#[derive(Clone, Copy, Debug, PartialEq, Eq, PartialOrd, Ord, Hash, Serialize, Deserialize)]
pub enum Cefr {
    A1,
    A2,
    B1,
    B2,
    C1,
    C2,
}

impl Cefr {
    pub const ALL: [Cefr; 6] = [Cefr::A1, Cefr::A2, Cefr::B1, Cefr::B2, Cefr::C1, Cefr::C2];

    pub fn from_index(index: usize) -> Cefr {
        Self::ALL[index.min(5)]
    }

    pub fn index(self) -> usize {
        self as usize
    }

    pub fn parse(text: &str) -> Option<Cefr> {
        let compact: String = text.chars().filter(|c| c.is_alphanumeric()).collect::<String>().to_uppercase();
        Self::ALL.into_iter().find(|l| format!("{l:?}") == compact)
    }
}

/// What a material is used for in class. A document can have several types.
#[derive(Clone, Copy, Debug, PartialEq, Eq, PartialOrd, Ord, Hash, Serialize, Deserialize)]
pub enum MaterialType {
    Test,
    Game,
    Grammar,
    Vocabulary,
    Reading,
    Listening,
    Writing,
    Speaking,
    Pronunciation,
    Worksheet,
    LessonPlan,
    Flashcards,
    Song,
    Presentation,
    ExamPrep,
    AnswerKey,
}

impl MaterialType {
    pub const ALL: [MaterialType; 16] = [
        Self::Test,
        Self::Game,
        Self::Grammar,
        Self::Vocabulary,
        Self::Reading,
        Self::Listening,
        Self::Writing,
        Self::Speaking,
        Self::Pronunciation,
        Self::Worksheet,
        Self::LessonPlan,
        Self::Flashcards,
        Self::Song,
        Self::Presentation,
        Self::ExamPrep,
        Self::AnswerKey,
    ];

    /// The name for users: (English, Czech).
    pub fn labels(self) -> (&'static str, &'static str) {
        match self {
            Self::Test => ("Test", "Test"),
            Self::Game => ("Game", "Hra"),
            Self::Grammar => ("Grammar", "Gramatika"),
            Self::Vocabulary => ("Vocabulary", "Slovní zásoba"),
            Self::Reading => ("Reading", "Čtení"),
            Self::Listening => ("Listening", "Poslech"),
            Self::Writing => ("Writing", "Psaní"),
            Self::Speaking => ("Speaking", "Mluvení"),
            Self::Pronunciation => ("Pronunciation", "Výslovnost"),
            Self::Worksheet => ("Worksheet", "Pracovní list"),
            Self::LessonPlan => ("Lesson plan", "Příprava na hodinu"),
            Self::Flashcards => ("Flashcards", "Kartičky"),
            Self::Song => ("Song", "Písnička"),
            Self::Presentation => ("Presentation", "Prezentace"),
            Self::ExamPrep => ("Exam practice", "Příprava na zkoušku"),
            Self::AnswerKey => ("Answer key", "Klíč"),
        }
    }

    pub fn parse(name: &str) -> Option<MaterialType> {
        Self::ALL.into_iter().find(|t| format!("{t:?}") == name)
    }
}

#[derive(Clone, Copy, Debug, PartialEq, Eq, PartialOrd, Ord, Default, Serialize, Deserialize)]
pub enum FileKind {
    #[default]
    Word,
    Pdf,
    Presentation,
    Spreadsheet,
    Text,
    Web,
    GoogleDoc,
    GoogleSlides,
    GoogleSheet,
    Image,
    Audio,
    Video,
}

impl FileKind {
    /// The kind by the file extension, or None when the extension is not cataloged at all.
    pub fn of(name: &str) -> Option<FileKind> {
        let extension = name.rsplit_once('.')?.1.to_ascii_lowercase();
        Some(match extension.as_str() {
            "docx" | "docm" | "dotx" | "dotm" | "doc" | "dot" | "odt" | "ott" | "rtf" => Self::Word,
            "pdf" => Self::Pdf,
            "pptx" | "pptm" | "ppsx" | "potx" | "ppt" | "pps" | "odp" => Self::Presentation,
            "xlsx" | "xlsm" | "xls" | "ods" | "csv" => Self::Spreadsheet,
            "txt" | "md" => Self::Text,
            "htm" | "html" => Self::Web,
            "gdoc" => Self::GoogleDoc,
            "gslides" => Self::GoogleSlides,
            "gsheet" => Self::GoogleSheet,
            "jpg" | "jpeg" | "png" | "gif" | "webp" => Self::Image,
            "mp3" | "wav" | "m4a" | "ogg" => Self::Audio,
            "mp4" | "mov" | "avi" | "mkv" | "webm" => Self::Video,
            _ => return None,
        })
    }

    /// Cataloged by name and folder only.
    pub fn is_media(self) -> bool {
        matches!(self, Self::Image | Self::Audio | Self::Video)
    }

    /// Native Google files: only a link on disk, the content is on Google's servers.
    pub fn is_google(self) -> bool {
        matches!(self, Self::GoogleDoc | Self::GoogleSlides | Self::GoogleSheet)
    }
}

/// Where the level of a document came from.
#[derive(Clone, Copy, Debug, PartialEq, Eq, Default, Serialize, Deserialize)]
pub enum LevelSource {
    #[default]
    None,
    /// The file or folder name says it ("B1", "Pre-intermediate", "PET").
    Path,
    /// The document says it near its start ("Level: A2").
    Text,
    /// Estimated from the words, the sentences and the grammar practised.
    Content,
}

/// A level stated in a name or text, or a range (A2–B1).
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Marker {
    pub level: Cefr,
    pub max: Option<Cefr>,
    pub evidence: String,
}

/// Why a topic was found.
#[derive(Clone, Debug, Default, Serialize, Deserialize)]
pub struct TopicHit {
    pub id: String,
    pub from_name: bool,
    /// Found from the exercises (verb forms and options around the gaps), not from the topic's name.
    pub from_exercises: bool,
    pub count: usize,
    pub words: Vec<String>,
    pub score: f64,
}

#[derive(Clone, Debug, Default, Serialize, Deserialize)]
pub struct Analysis {
    pub language: Option<String>,
    pub other_languages: Vec<String>,
    pub level: Option<Cefr>,
    pub level_max: Option<Cefr>,
    pub level_source: LevelSource,
    pub level_confidence: f64,
    pub level_marker: Option<String>,
    /// The level estimated from the content alone (also when the name states one).
    pub content_level: Option<Cefr>,
    pub content_score: Option<f64>,
    /// Shares of the content words per level A1…C2; the seventh is the share of words not in the word lists.
    pub profile: Option<[f64; 7]>,
    /// The score the level is estimated from: the content and, in exercises, the grammar they practise.
    pub score: Option<f64>,
    /// Words of the text found in the word lists: how much the estimate rests on.
    pub known_words: usize,
    pub types: Vec<MaterialType>,
    pub topics: Vec<TopicHit>,
    pub exercises: Vec<String>,
    pub exam_part: Option<String>,
    /// Typical words of the text, to find similar materials.
    pub keywords: Vec<String>,
    pub word_count: usize,
    pub sentence_length: f64,
}

impl Analysis {
    pub fn has_topic(&self, id: &str) -> bool {
        self.topics.iter().any(|t| t.id == id)
    }
}
