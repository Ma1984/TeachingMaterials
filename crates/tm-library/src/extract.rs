//! Reads the plain text of office documents, PDFs and text files. Offline, without external programs.

use quick_xml::{Reader, events::Event};
use regex::Regex;
use std::io::Read;
use std::path::Path;
use std::sync::LazyLock;
use tm_core::FileKind;

/// Longer texts are cut: the start of a document is enough to analyze and search it.
const MAX_CHARS: usize = 200_000;
/// Limits against damaged or hostile files.
const MAX_FILE: u64 = 300 * 1024 * 1024;
const MAX_PART: u64 = 100 * 1024 * 1024;

#[derive(Debug, Default, PartialEq)]
pub struct Extracted {
    pub text: String,
    pub title: Option<String>,
    pub pages: Option<u32>,
    pub url: Option<String>,
    pub approximate: bool,
}

type Result<T> = std::result::Result<T, String>;
type Zip = zip::ZipArchive<std::fs::File>;

/// Reads the text of a file. Media files give an empty text.
pub fn extract(path: &Path) -> Result<Extracted> {
    let name = path.file_name().unwrap_or_default().to_string_lossy();
    let Some(kind) = FileKind::of(&name).filter(|k| !k.is_media()) else {
        return Ok(Extracted::default());
    };
    let size = std::fs::metadata(path).map_err(|e| e.to_string())?.len();
    if size > MAX_FILE {
        return Err("the file is too large".into());
    }
    let extension = name.rsplit_once('.').map(|s| s.1.to_ascii_lowercase()).unwrap_or_default();
    let mut result = match extension.as_str() {
        "docx" | "docm" | "dotx" | "dotm" => docx(path),
        "pptx" | "pptm" | "ppsx" | "potx" => pptx(path),
        "xlsx" | "xlsm" => xlsx(path),
        "odt" | "ott" | "odp" | "ods" => open_document(path),
        "rtf" => Ok(Extracted { text: rtf(&read_text(path)?), ..Default::default() }),
        "pdf" => pdf(path),
        "htm" | "html" => Ok(html(&read_text(path)?)),
        "doc" | "dot" | "ppt" | "pps" | "xls" => legacy(path),
        "gdoc" | "gslides" | "gsheet" => google(path, kind, size),
        _ => Ok(Extracted { text: read_text(path)?, ..Default::default() }),
    }?;
    if let Some((at, _)) = result.text.char_indices().nth(MAX_CHARS) {
        result.text.truncate(at);
    }
    result.title = result.title.map(|t| t.trim().to_string()).filter(|t| !t.is_empty());
    Ok(result)
}

// ---- Office Open XML and OpenDocument ----

fn open(path: &Path) -> Result<Zip> {
    zip::ZipArchive::new(std::fs::File::open(path).map_err(|e| e.to_string())?).map_err(|e| e.to_string())
}

fn part(zip: &mut Zip, name: &str) -> Option<String> {
    let mut data = Vec::new();
    zip.by_name(name).ok()?.take(MAX_PART).read_to_end(&mut data).ok()?;
    Some(String::from_utf8_lossy(&data).into_owned())
}

/// Parts like slide1.xml … slide10.xml in numeric order.
fn numbered(zip: &Zip, prefix: &str) -> Vec<String> {
    let mut parts: Vec<(u32, String)> =
        zip.file_names().filter_map(|n| Some((n.strip_prefix(prefix)?.strip_suffix(".xml")?.parse().ok()?, n.to_string()))).collect();
    parts.sort();
    parts.into_iter().map(|p| p.1).collect()
}

fn docx(path: &Path) -> Result<Extracted> {
    let mut zip = open(path)?;
    let mut text = blocks(&part(&mut zip, "word/document.xml").ok_or("not a Word document")?, &["t"], &["p"]);
    let mut more: Vec<String> = zip
        .file_names()
        .filter(|n| n.starts_with("word/header") || n.starts_with("word/footer") || matches!(*n, "word/footnotes.xml" | "word/endnotes.xml"))
        .map(String::from)
        .collect();
    more.sort();
    for name in more {
        if let Some(xml) = part(&mut zip, &name) {
            text.push('\n');
            text += &blocks(&xml, &["t"], &["p"]);
        }
    }
    let (title, pages) = properties(&mut zip, "Pages");
    Ok(Extracted { text, title, pages, ..Default::default() })
}

fn pptx(path: &Path) -> Result<Extracted> {
    let mut zip = open(path)?;
    let mut text = String::new();
    // Speaker notes often hold the teacher's instructions.
    for prefix in ["ppt/slides/slide", "ppt/notesSlides/notesSlide"] {
        for name in numbered(&zip, prefix) {
            if let Some(xml) = part(&mut zip, &name) {
                text += &blocks(&xml, &["t"], &["p"]);
                text.push('\n');
            }
        }
    }
    let (title, pages) = properties(&mut zip, "Slides");
    Ok(Extracted { text, title, pages, ..Default::default() })
}

fn xlsx(path: &Path) -> Result<Extracted> {
    let mut zip = open(path)?;
    let mut text = part(&mut zip, "xl/sharedStrings.xml").map(|x| blocks(&x, &["t"], &["si"])).unwrap_or_default();
    for name in numbered(&zip, "xl/worksheets/sheet") {
        text += &part(&mut zip, &name).map(|x| blocks(&x, &["t"], &["is"])).unwrap_or_default();
    }
    Ok(Extracted { text, title: properties(&mut zip, "Pages").0, ..Default::default() })
}

fn open_document(path: &Path) -> Result<Extracted> {
    let mut zip = open(path)?;
    let text = blocks(&part(&mut zip, "content.xml").ok_or("not an OpenDocument file")?, &["p", "h"], &["p", "h"]);
    let meta = part(&mut zip, "meta.xml").unwrap_or_default();
    static PAGES: LazyLock<Regex> = LazyLock::new(|| Regex::new(r#"page-count="(\d+)""#).unwrap());
    let pages = PAGES.captures(&meta).and_then(|c| c[1].parse().ok()).filter(|n| *n > 0);
    Ok(Extracted { text, title: element(&meta, "title"), pages, ..Default::default() })
}

fn properties(zip: &mut Zip, count: &str) -> (Option<String>, Option<u32>) {
    let title = part(zip, "docProps/core.xml").and_then(|x| element(&x, "title"));
    let count = part(zip, "docProps/app.xml").and_then(|x| element(&x, count)).and_then(|n| n.trim().parse().ok()).filter(|n| *n > 0);
    (title, count)
}

/// The text inside `text` elements, with a line break after each `block` element. A damaged end gives what was read.
fn blocks(xml: &str, text: &[&str], block: &[&str]) -> String {
    let mut out = String::with_capacity(xml.len() / 8);
    let mut reader = Reader::from_str(xml);
    reader.config_mut().check_end_names = false;
    let mut depth = 0usize;
    loop {
        match reader.read_event() {
            // Word stores a text box twice; the copy for old versions would count its words double.
            Ok(Event::Start(e)) if e.local_name().as_ref() == b"Fallback" => {
                if reader.read_to_end(e.name()).is_err() {
                    return out;
                }
            }
            Ok(Event::Start(e)) => match local(e.local_name().as_ref()) {
                "tab" => out.push('\t'),
                n if text.contains(&n) => depth += 1,
                _ => {}
            },
            Ok(Event::Empty(e)) => match local(e.local_name().as_ref()) {
                "tab" => out.push('\t'),
                "br" | "cr" | "line-break" => out.push('\n'),
                "s" if depth > 0 => out.push(' '),
                _ => {}
            },
            Ok(Event::End(e)) => {
                let name = e.local_name();
                let name = local(name.as_ref());
                if text.contains(&name) {
                    depth = depth.saturating_sub(1);
                }
                if block.contains(&name) {
                    out.push('\n');
                }
            }
            Ok(Event::Text(t)) if depth > 0 => out += &t.decode().unwrap_or_default(),
            Ok(Event::CData(t)) if depth > 0 => out += &t.decode().unwrap_or_default(),
            Ok(Event::GeneralRef(r)) if depth > 0 => {
                if let Ok(Some(c)) = r.resolve_char_ref() {
                    out.push(c);
                } else if let Some(s) = r.decode().ok().and_then(|n| quick_xml::escape::resolve_predefined_entity(&n)) {
                    out += s;
                }
            }
            Ok(Event::Eof) | Err(_) => return out,
            _ => {}
        }
    }
}

fn local(name: &[u8]) -> &str {
    std::str::from_utf8(name).unwrap_or("")
}

/// The text of the first element with this name.
fn element(xml: &str, name: &str) -> Option<String> {
    let mut reader = Reader::from_str(xml);
    let mut value: Option<String> = None;
    loop {
        match reader.read_event().ok()? {
            Event::Start(e) if local(e.local_name().as_ref()) == name => value = Some(String::new()),
            Event::Text(t) => {
                if let Some(v) = value.as_mut() {
                    *v += &t.decode().ok()?;
                }
            }
            Event::GeneralRef(r) => {
                if let (Some(v), Ok(n)) = (value.as_mut(), r.decode()) {
                    *v += quick_xml::escape::resolve_predefined_entity(&n).unwrap_or("");
                }
            }
            Event::End(_) if value.is_some() => return value,
            Event::Eof => return None,
            _ => {}
        }
    }
}

// ---- PDF ----

fn pdf(path: &Path) -> Result<Extracted> {
    let data = std::fs::read(path).map_err(|e| e.to_string())?;
    // The PDF reader panics on some damaged files; one bad file must not stop the check of the folder.
    let pages = std::panic::catch_unwind(|| pdf_extract::extract_text_from_mem_by_pages(&data))
        .map_err(|_| "the PDF could not be read".to_string())?
        .map_err(|e| e.to_string())?;
    let count = u32::try_from(pages.len()).ok().filter(|n| *n > 0);
    let text = pages.iter().map(|p| tidy(p)).collect::<Vec<_>>().join("\n");
    Ok(Extracted { text, title: None, pages: count, ..Default::default() })
}

/// The reader puts an empty line between lines; paragraphs do not matter for the analysis.
fn tidy(page: &str) -> String {
    page.lines().map(str::trim).filter(|l| !l.is_empty()).collect::<Vec<_>>().join("\n")
}

// ---- Text, HTML, RTF ----

/// UTF-8, UTF-16 with a byte order mark, otherwise Windows-1250 (Czech Windows).
fn read_text(path: &Path) -> Result<String> {
    let bytes = std::fs::read(path).map_err(|e| e.to_string())?;
    if let Some((encoding, _)) = encoding_rs::Encoding::for_bom(&bytes) {
        return Ok(encoding.decode(&bytes).0.into_owned());
    }
    Ok(match String::from_utf8(bytes) {
        Ok(s) => s,
        Err(e) => encoding_rs::WINDOWS_1250.decode(e.as_bytes()).0.into_owned(),
    })
}

fn html(source: &str) -> Extracted {
    macro_rules! re {
        ($name:ident, $p:expr) => {
            static $name: LazyLock<Regex> = LazyLock::new(|| Regex::new($p).unwrap());
        };
    }
    re!(TITLE, r"(?is)<title[^>]*>(.*?)</title>");
    re!(DROP, r"(?is)<script\b.*?</script\s*>|<style\b.*?</style\s*>|<head\b.*?</head\s*>|<!--.*?-->");
    re!(BLOCK, r"(?i)<(?:br|/p|/div|/li|/h[1-6]|/tr)\b[^>]*>");
    re!(TAG, r"<[^>]+>");
    let body = DROP.replace_all(source, " ");
    let body = BLOCK.replace_all(&body, "\n");
    let body = TAG.replace_all(&body, " ");
    Extracted { text: entities(&body), title: TITLE.captures(source).map(|c| entities(&c[1])), ..Default::default() }
}

fn entities(s: &str) -> String {
    static ENTITY: LazyLock<Regex> = LazyLock::new(|| Regex::new(r"&(#x?[0-9a-fA-F]+|\w+);").unwrap());
    ENTITY
        .replace_all(s, |c: &regex::Captures| {
            let name = &c[1];
            let code = name.strip_prefix("#x").map(|h| u32::from_str_radix(h, 16)).or_else(|| name.strip_prefix('#').map(str::parse));
            if let Some(ch) = code.and_then(|n| n.ok()).and_then(char::from_u32) {
                return ch.to_string();
            }
            match name {
                "nbsp" => " ",
                "hellip" => "…",
                "ndash" => "–",
                "mdash" => "—",
                "rsquo" | "lsquo" => "'",
                "ldquo" | "rdquo" => "\"",
                n => quick_xml::escape::resolve_predefined_entity(n).unwrap_or(" "),
            }
            .to_string()
        })
        .into_owned()
}

/// A small RTF reader: paragraphs, tabs, \'hh and \uN escapes; groups without text are skipped.
fn rtf(source: &str) -> String {
    const SKIPPED: &[&str] = &[
        "fonttbl",
        "colortbl",
        "stylesheet",
        "info",
        "pict",
        "object",
        "header",
        "footer",
        "headerl",
        "headerr",
        "footerl",
        "footerr",
        "listtable",
        "listoverridetable",
        "rsidtbl",
        "generator",
        "xmlnstbl",
        "themedata",
        "colorschememapping",
        "datastore",
        "latentstyles",
        "pgdsctbl",
        "fldinst",
        "bkmkstart",
        "bkmkend",
        "filetbl",
        "revtbl",
        "mmathPr",
        "wgrffmtfilter",
    ];
    if !source.starts_with(r"{\rtf") {
        return source.into();
    }
    static CODE_PAGE: LazyLock<Regex> = LazyLock::new(|| Regex::new(r"\\ansicpg(\d+)").unwrap());
    let encoding = match CODE_PAGE.captures(source).map(|c| c[1].to_string()).as_deref() {
        Some("1250") => encoding_rs::WINDOWS_1250,
        _ => encoding_rs::WINDOWS_1252,
    };
    let s: Vec<char> = source.chars().collect();
    let mut out = String::with_capacity(source.len() / 2);
    let mut stack: Vec<(bool, usize)> = Vec::new();
    // `uc`: how many characters to drop after \uN.
    let (mut skip, mut uc, mut drop, mut i) = (false, 1usize, 0usize, 0usize);
    while i < s.len() {
        let c = s[i];
        i += 1;
        match c {
            '{' => stack.push((skip, uc)),
            '}' => (skip, uc) = stack.pop().unwrap_or((false, 1)),
            '\r' | '\n' => {}
            '\\' if i < s.len() => {
                let c = s[i];
                if c == '\'' {
                    let hex: String = s[i + 1..].iter().take(2).collect();
                    i += 3;
                    if drop > 0 {
                        drop -= 1;
                    } else if let (false, Ok(b)) = (skip, u8::from_str_radix(&hex, 16)) {
                        out += &encoding.decode(&[b]).0;
                    }
                    continue;
                }
                if !c.is_ascii_alphabetic() {
                    i += 1;
                    match c {
                        '*' => skip = true,
                        _ if skip => {}
                        '\\' | '{' | '}' => out.push(c),
                        '~' => out.push(' '),
                        '_' => out.push('-'),
                        '\r' | '\n' => out.push('\n'),
                        _ => {}
                    }
                    continue;
                }
                let start = i;
                while i < s.len() && s[i].is_ascii_alphabetic() {
                    i += 1;
                }
                let word: String = s[start..i].iter().collect();
                let start = i;
                if i < s.len() && s[i] == '-' {
                    i += 1;
                }
                while i < s.len() && s[i].is_ascii_digit() {
                    i += 1;
                }
                let number = s[start..i].iter().collect::<String>().parse::<i32>().ok();
                if i < s.len() && s[i] == ' ' {
                    i += 1;
                }
                if SKIPPED.contains(&word.as_str()) {
                    skip = true;
                }
                if skip {
                    continue;
                }
                match (word.as_str(), number) {
                    ("par" | "line" | "sect" | "page" | "row", _) => out.push('\n'),
                    ("tab" | "cell", _) => out.push('\t'),
                    ("uc", Some(n)) => uc = n.max(0) as usize,
                    ("u", Some(n)) => {
                        out.push(char::from_u32(if n < 0 { (n + 65536) as u32 } else { n as u32 }).unwrap_or(' '));
                        drop = uc;
                    }
                    ("emdash", _) => out.push('—'),
                    ("endash", _) => out.push('–'),
                    ("bullet", _) => out.push('•'),
                    ("lquote" | "rquote", _) => out.push('\''),
                    ("ldblquote" | "rdblquote", _) => out.push('"'),
                    _ => {}
                }
            }
            _ if drop > 0 => drop -= 1,
            _ if skip => {}
            _ => out.push(c),
        }
    }
    out
}

// ---- Old binary formats and Google links ----

/// Old Word, PowerPoint and Excel files are not parsed: runs of readable characters are good enough for level and topic.
fn legacy(path: &Path) -> Result<Extracted> {
    let mut data = Vec::new();
    std::fs::File::open(path).and_then(|f| f.take(20 * 1024 * 1024).read_to_end(&mut data)).map_err(|e| e.to_string())?;
    let wide = runs(data.as_chunks::<2>().0.iter().map(|b| char::from_u32(u32::from(u16::from_le_bytes([b[0], b[1]]))).unwrap_or('\0')));
    let narrow = runs(data.iter().map(|b| if *b < 0x80 { char::from(*b) } else { encoding_rs::WINDOWS_1250.decode(&[*b]).0.chars().next().unwrap_or('\0') }));
    let letters = |s: &str| s.chars().filter(|c| c.is_alphabetic()).count();
    Ok(Extracted { text: if letters(&wide) >= letters(&narrow) { wide } else { narrow }, approximate: true, ..Default::default() })
}

fn runs(chars: impl Iterator<Item = char>) -> String {
    let is_text = |c: char| {
        matches!(c, '\r' | '\n' | '\t' | ' '..='~' | '’' | '‘' | '“' | '”' | '–' | '—' | '…') || ('\u{a0}'..'\u{2000}').contains(&c) && c.is_alphanumeric()
    };
    let (mut out, mut run) = (String::new(), String::new());
    for c in chars.chain(['\0']) {
        if is_text(c) {
            run.push(if c == '\r' { '\n' } else { c });
            continue;
        }
        // Keep what looks like words, not binary noise.
        let n = run.chars().count();
        let letters = run.chars().filter(|c| c.is_alphabetic()).count();
        if n >= 8 && letters as f64 >= n as f64 * 0.6 && (n >= 12 || run.contains(' ')) {
            out += &run;
            out.push('\n');
        }
        run.clear();
    }
    out
}

/// Google Drive shows its own documents as small JSON files with a link; the content is only on Google's servers.
fn google(path: &Path, kind: FileKind, size: u64) -> Result<Extracted> {
    if size == 0 || size > 64 * 1024 {
        return Ok(Extracted::default());
    }
    let json: serde_json::Value = serde_json::from_str(&read_text(path)?).map_err(|e| e.to_string())?;
    if let Some(url) = json["url"].as_str().filter(|u| u.starts_with("https://")) {
        return Ok(Extracted { url: Some(url.into()), ..Default::default() });
    }
    let id = json["doc_id"].as_str().filter(|id| (10..=100).contains(&id.len()) && id.chars().all(|c| c.is_ascii_alphanumeric() || c == '-' || c == '_'));
    let app = match kind {
        FileKind::GoogleSlides => "presentation",
        FileKind::GoogleSheet => "spreadsheets",
        _ => "document",
    };
    Ok(Extracted { url: id.map(|id| format!("https://docs.google.com/{app}/d/{id}/edit")), ..Default::default() })
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn rtf_text() {
        let source = r"{\rtf1\ansi\ansicpg1250{\fonttbl{\f0 Arial;}}\f0 P\'f8\'edtomn\'fd \u269?as\par Fill in: ____ (go)\par}";
        assert_eq!(rtf(source), "Přítomný čas\nFill in: ____ (go)\n");
    }

    #[test]
    fn html_text() {
        let e = html("<html><head><title>Food &amp; drink</title><style>p{}</style></head><body><p>Bread&nbsp;&#8211; milk</p><p>Tea</p></body></html>");
        assert_eq!(e.title.as_deref(), Some("Food & drink"));
        assert_eq!(e.text.split_whitespace().collect::<Vec<_>>(), ["Bread", "–", "milk", "Tea"]);
    }

    #[test]
    fn office_xml_entities_and_breaks() {
        let xml = r#"<w:p><w:r><w:t>Tom &amp; Anna</w:t><w:tab/><w:t>don&#8217;t</w:t></w:r></w:p><w:p><w:r><w:t>two</w:t><w:br/><w:t>lines</w:t></w:r></w:p>"#;
        assert_eq!(blocks(xml, &["t"], &["p"]), "Tom & Anna\tdon’t\ntwo\nlines\n");
    }
}
