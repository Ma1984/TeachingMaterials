//! Reads one JSON object per line ({"path", "text"}) and writes the analysis of each, with the level features.

use std::io::{BufRead, Write};
use tm_core::{Document, analyze, level, text};

fn main() -> std::io::Result<()> {
    let mut out = std::io::BufWriter::new(std::io::stdout().lock());
    for line in std::io::stdin().lock().lines() {
        let doc: serde_json::Value = serde_json::from_str(&line?)?;
        let (path, body) = (doc["path"].as_str().unwrap_or("text.txt"), doc["text"].as_str().unwrap_or(""));
        let analysis = analyze(&Document { path, text: body, ..Default::default() });
        let vector = level::features(&text::words(body), analysis.sentence_length).map(|f| f.vector());
        serde_json::to_writer(&mut out, &serde_json::json!({ "analysis": analysis, "vector": vector }))?;
        writeln!(out)?;
    }
    out.flush()
}
