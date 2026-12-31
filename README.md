# TeachingMaterials

A desktop catalog of teaching materials for Windows, Linux and Chromebooks. Choose the folder with your materials; every document in it is read
**offline** and sorted by CEFR level (A1–C2), kind (test, game, grammar…) and topic. Then search in everyday words, in Czech or English: *B1 hra jídlo*.

*Česky:* katalog výukových materiálů. Vyberete složku (třeba na Google Disku), aplikace přečte dokumenty a určí úroveň, druh a téma. Hledáte běžnými
slovy (*6. třída písemka minulý čas*), nejisté materiály potvrdíte na jedné obrazovce a vybrané soubory uložíte jako hodinu.

![The main window](docs/screenshot.png)

The window looks and works like [PhotoTools](https://github.com/Ma1984/PhotoTools): on the left the folder, the pages
(*Search*, *Check*, *Basket*) and the filters; in the middle the list; on the right everything about the chosen material; above them the
basket. Light and dark (neutral grey) look, Czech and English.

Since version 0.4 it is written in Rust with a [Tauri](https://tauri.app) window. It takes over the folder, levels, tags, notes, favourites, ratings, folder
rules, saved searches and settings of the C# version 0.3 at its first start, and does not change the old catalog.

## Install

| File | For |
| --- | --- |
| `TeachingMaterials_*_x64-setup.exe` | Windows 10 and 11, for the current user, no administrator needed |
| `TeachingMaterials_*_x64-portable.exe` | Windows 10 and 11 without installing: download and run (no Start menu entry; needs Microsoft Edge WebView2, which Windows 11 and an updated Windows 10 have) |
| `TeachingMaterials_*_amd64.deb` | Chromebooks with an Intel or AMD processor, Debian 12+, Ubuntu 22.04+ |
| `TeachingMaterials_*_arm64.deb` | Chromebooks with an ARM processor |
| `TeachingMaterials_*_amd64.AppImage` | other Linux |

The installer is not signed, so Windows may warn: *More info → Run anyway*. On a Chromebook turn on the Linux development environment, move the .deb to
*Linux files*, right-click → *Install with Linux*, and share the folder with the materials: right-click → *Share with Linux*
(it is then under `/mnt/chromeos/`).

## How materials are sorted

1. **The name says it**: `B1/Past simple.docx`, `Pre-intermediate`, `6. třída`, `PET`. The file name wins over its folder.
2. **The text says it**: `Level: A2` or a heading `English A2 – Unit 3`.
3. **An estimate** from the words (CEFR-J and Octanove word lists), the sentences and, in exercises, the grammar practised. Close to a border it is a
   range (A2–B1).

A level you set wins over everything; a level for a whole folder wins over the name. From 20 files with a stated level on, the estimate is tuned to
your materials, and *Settings* shows how often it agrees with them. *Check* lists the materials worth a look: a name that contradicts the text, very
short texts, and files with nothing to go by. They are all in one list, each with the buttons A1–C2 and the guess framed: one click saves a
level, and the row stays in the list (ticked) so that a wrong click can be corrected.

Accuracy of the estimate alone, on 1,456 whole reading texts with a known level (10-fold cross-validation):

| | exact | within one level |
| --- | --- | --- |
| 0.3 (C#) | 48.6 % | 96.3 % |
| 0.4 | 67.0 % | 97.8 % |
| 0.4, only the first 80 words | 52.4 % | 91.0 % |

There is no public collection of worksheets with levels, so for worksheets it is **not measured**. The levels at which grammar points are taught
(`crates/tm-core/data/taught-at.txt`) are set by hand. Measure your own folder, without changing anything in it:

```bash
cargo run --release -p tm-eval --bin check-folder -- "G:\My Drive\English"
```

## Search

**Without typing**: pick from the filters on the left – level, kind, topic, grammar, exercises, exams, favourites and rating, folder (step by step),
tags, language, format, copies and unreadable files. Each value shows how many files it would give. Values of one filter are alternatives, different
filters must all match. What is chosen shows above the list as chips, with the number of materials left (*2 materials of 120*); a click on a chip takes
its filter away. Searches can be saved under a name, and the results ordered by match, date, name, level, rating or folder.

**With words**: levels, kinds, topics and exercises are recognized, the rest is looked up in names and texts. Accents and case do not matter. `"exact words"`,
`-without`, `folder:Grammar`, `tag:7.A`, `ext:pdf`, *oblíbené*, *kopie* (copies and versions), *chybějící* (missing files).

**Similar materials** are shown only when they clearly are: at least one shared topic (an exam alone is not enough) and besides it the same level,
a second shared topic, or several shared words – never a shared topic two levels away. Each says why (*topic past simple · same level*).

**Basket**: **+** on a row (or the + key) puts a material into the basket above the list. A click on the basket lists what is in it, × takes one
out. *Copy to a folder…* copies them all to a folder you choose (a USB stick, a folder for printing), never overwrites a file, and opens the folder.

**Help**: the first time, bubbles walk through the window (search, filters, chips, the list, the basket, the level, similar materials, *Check*);
the bulb next to the name starts them again any time.

Keys (F1 shows them): Ctrl+F search, ↑ ↓ choose, Enter open, + put into the basket or take it out, F5 check the folder, Esc clear the search;
in *Check* ↑ ↓ a row, 1–6 save a level, Enter confirm the guess, Space skip, O open.

## Files

Word, OpenDocument, RTF, PowerPoint, Excel, PDF, text and HTML are read whole; old `.doc .ppt .xls` roughly; Google Docs, pictures, audio and video by
name. A scanned PDF has no text and is sorted by name. The library is in `%APPDATA%\TeachingMaterials` or `~/.config/TeachingMaterials`.

## Build

```bash
cargo test --workspace
cd app && npm ci && npx tauri build     # Linux needs libwebkit2gtk-4.1-dev and librsvg2-dev
```

- `crates/tm-core` – the classification; its rules are text files in `data/`.
- `crates/tm-library` – reading files, following a folder, storage, search.
- `app` – the window: `src-tauri` (Rust) and `ui` (plain HTML, CSS and JavaScript, no framework).
- `scripts/fit-level.py` – fits the level model.
- `e2e/run.mjs` – drives the real window on Linux (`xvfb-run node e2e/run.mjs target/release/TeachingMaterials`, needs `tauri-driver` and
  `webkit2gtk-driver`): filters, search, the basket, the check page; screenshots go to `e2e/screenshots`.

A pushed branch `release/v0.6.0` (or tag `v0.6.0`) builds the packages and makes a GitHub release with the notes in `docs/releases/v0.6.0.md`.

MIT. Word lists and libraries: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
