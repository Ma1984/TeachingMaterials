# TeachingMaterials

A desktop catalog of teaching materials (Windows, Linux and **Chromebook**): choose the folder with your materials,
and every document in it is read and analyzed **offline**: language, **CEFR level (A1–C2)**, **type** (test, game,
grammar, reading, …) and **topics**. Then find what you need for a lesson with full-text search and filters, for
example *English, A2 or B1, a game about food*.

*Česky:* desktopový katalog výukových materiálů. Vyberete složku (např. na Google Disku), aplikace přečte všechny
dokumenty a určí jazyk, úroveň A1–C2, typ (písemka, hra, gramatika, čtení…) a témata. Pak materiály vyhledáte podle
textu, úrovně, typu, tématu, typu cvičení a vlastních štítků. K testu najde klíč, ukáže verze a kopie i podobné
materiály; vybrané soubory dáte do košíku *Do hodiny* a zkopírujete nebo uložíte jako sadu. UI je v češtině i angličtině.

![TeachingMaterials main window](docs/screenshot.png)

## Download

Releases on GitHub contain:

| File | For |
| --- | --- |
| `TeachingMaterials-<version>-win-x64.exe` | Windows: just run it (one self-contained file) |
| `TeachingMaterials-<version>-win-x64.zip` | Windows: the same with README and licenses |
| `TeachingMaterials-<version>-linux-x64.tar.gz` | Linux and Chromebooks with an Intel/AMD processor |
| `TeachingMaterials-<version>-linux-arm64.tar.gz` | Chromebooks with an ARM processor (MediaTek, Snapdragon…) |

Windows SmartScreen may warn about an unknown publisher (the exe is not signed): *More info → Run anyway*.

### Chromebook

1. *Settings → About ChromeOS → Developers → Linux development environment → Turn on*.
2. In the Linux terminal (the `uname -m` command says `x86_64` or `aarch64`):

   ```bash
   mkdir -p ~/TeachingMaterials && tar -xzf ~/TeachingMaterials-*-linux-*.tar.gz -C ~/TeachingMaterials
   ~/TeachingMaterials/TeachingMaterials
   ```

   (Move the downloaded file from *Downloads* to *Linux files* first.)
3. Share the materials with Linux: in the *Files* app right-click *Google Drive* (or the folder) → *Share with Linux*.
   The folder then appears under `/mnt/chromeos/GoogleDrive/MyDrive/…` (or `/mnt/chromeos/MyFiles/…`); choose it in
   the app.

### Google Drive on Windows

Install *Google Drive for desktop*; Drive then appears as a drive (e.g. `G:\My Drive`). Choose the folder there.
Files that are "online only" are downloaded by Drive when the app reads them, so the **first** check of a large folder
can take a while; later checks only read files that changed.

## Catalog

- The chosen folder stays selected (also after a restart) until you choose another one. Each folder has its own
  catalog: switching back to a folder used before opens its catalog again, with your edits.
- At every start (and with **⟳** / F5) the catalog is compared with the folder, in the background. While the app
  is open it also **checks by itself**: a few seconds after files are added, changed or deleted in the folder
  (and every 10 minutes, for drives that report no changes). This can be turned off in *Settings*.
  - **new** files are analyzed;
  - files whose size or time changed are hashed (SHA-256) and **re-analyzed only when the content really changed**;
  - **moved or renamed** files are recognized by their content and keep their analysis and your edits;
  - files that are gone are marked **missing** (shown faded, filter *Status*); *Remove missing* drops them;
  - when the whole folder is unavailable (drive not connected), nothing is marked missing and the saved catalog is shown.
- When anything changed, the new catalog is saved (the previous one is kept as `.bak`). Your edits are saved
  automatically too.
- Catalogs are in `%APPDATA%\TeachingMaterials\Catalogs` (Windows) or `~/.config/TeachingMaterials/Catalogs` (Linux),
  as gzip-compressed JSON, one per folder.

## Formats

| Format | Content read |
| --- | --- |
| Word `.docx .docm .dotx`, OpenDocument `.odt`, `.rtf` | full text (with headers, footers, footnotes), title, pages |
| PowerPoint `.pptx .ppsx`, `.odp` | slides in order and speaker notes |
| Excel `.xlsx`, `.ods`, `.csv` | cell texts |
| PDF | text of every page (a scan without a text layer is cataloged by name) |
| `.txt .md .html` | text |
| Old `.doc .ppt .xls` | approximate text (good enough for level and topic) |
| Google Docs / Slides / Sheets (`.gdoc .gslides .gsheet`) | only a link on disk: cataloged by **name and folder**, *Open* opens it in the browser |
| Pictures, audio, video | by name and folder (can be switched off in the settings) |

## Analysis (offline)

Nothing is sent anywhere. The analysis uses the file and folder names as much as the text, because materials are
usually well named (`English/B1/Grammar/Past simple test.docx`).

- **Language**: from the most frequent function words (English, Czech, Slovak, German, French, Spanish, Italian, Polish);
  a second language with a noticeable share (Czech instructions in an English worksheet) is shown too.
- **Level**, in this order:
  1. the **name** of the file, then of the folders up from it: `A2`, `A2-B1`, `A2 B1`, `B1+`/`B1plus`, *Beginner*,
     *Elementary*, *Pre-intermediate* (A2–B1), *Intermediate*, *Upper-intermediate*, *Advanced*, *Proficiency*,
     *Starters/Movers/Flyers*, `KET`/`PET`/`FCE`/`CAE`/`CPE` (in capitals), Czech *začátečníci*, *mírně/středně
     pokročilí*, Czech school years (*6. třída* → A1–A2, *8. třída* → A2) and coursebook series (*Project 1–5*,
     *Kid's Box*, *Super Minds*…);
  2. a level **stated in the text**: near the start (`Level: A2`, `CEFR B1`, `(B2) level`) or in a heading line
     (`English A2 – Unit 3`); exercise labels such as *Exercise A1* do not count;
  3. an **estimate from the content**: every English word is looked up in the CEFR-J word list (A1–B2, ~7,800 words)
     and the Octanove C1/C2 list; the share of words per level, the share of unlisted words, word length and sentence
     length go into a small linear model calibrated on the CEFR-SP corpus of level-annotated sentences
     (`scripts/calibrate-level.py`; on held-out data 86 % exact and 100 % within one level). Close to the border
     between two levels the result is a range (A2–B1).

  The content estimate is kept also when the name states the level: the detail panel shows it on an A1–C2 scale and
  notes when the text itself seems two or more levels easier or harder.
- **Type** (several possible): test/quiz, game, grammar, vocabulary, reading, listening, writing, speaking,
  pronunciation, worksheet, lesson plan, flashcards, song, presentation, exam practice, answer key — from words in the
  name (English and Czech: *písemka, hra, slovíčka, poslech, klíč…*) and typical instructions in the text
  (*fill in, roll the dice, listen and…, Name: ____, /20 points*).
- **Topics**: about 30 grammar points (*present perfect, conditionals, passive…*), 25 vocabulary themes
  (*food, family, school & education, travel, environment…*), occasions (*Christmas, Halloween…*) and exams
  (*Cambridge KET…CPE, maturita, IELTS*). A topic must be what the document is about, not something it mentions:
  - a vocabulary theme counts from the file name, its folder or the title, or from the text when at least four
    different words of the theme make up 2 % of the words and are spread over at least three lines or sentences;
  - a grammar point counts from anywhere in the path, or from the text when named twice or in the heading;
  - only topics close to the strongest one are kept, at most four.
- **Exercises**: the formats of the tasks inside: multiple choice, multiple-choice cloze, open cloze, word
  formation, key word transformation, gap fill, matching, gapped text, true/false, word order, crossword, word
  search, essay, email/letter, story, picture description — from the instructions (*circle the correct answer,
  complete the text with one word…*), the layout (lines with gaps, a)/b)/c) options, T/F) and the name.
  **Exam tasks** are recognized too: *FCE Use of English Part 4* is a key word transformation, *KET Reading Part 5*
  an open cloze.
- **Grammar from exercises**: a worksheet without a grammar word in its name is still recognized by its exercises:
  `I ____ (visit) my grandma yesterday.` is past simple, `(already / finish)` present perfect, options
  `a / an / the` articles, `in / on / at` prepositions, `who / which / that` relative clauses…
- **Keywords** and the **title** (document properties or first line). The text itself is used for search only and is
  not shown.

The detail panel on the right works like Lightroom's: a header with the level, title and *Open*/*Show in folder*,
then sections that open and close (and stay so): *Overview* (type, topics, tags, language), *Level* (where it comes
from in plain words, the text's difficulty on an A1–C2 scale, words by level), *My classification*, *File* and *How it
was classified*.

The analysis is a heuristic. Everything can be corrected in *My classification* (level or range, types, tags, note);
your edits win over the analysis and are kept when the file changes or moves.

**Learning from corrections**: when you set the same level on two or more files of one folder, the app offers to
use it for the whole folder (*All files in "Year 7" are A2?*). A folder rule applies to its files and subfolders
(the nearest rule wins), new files included; your own edits of a single file still win. The rule can be removed in the
*Level* section, and a declined suggestion is not offered again.

## Related materials

- **Answer key ↔ test**: `Unit 3 test - key.docx` (also *answers, solutions, klíč, řešení*) is paired with
  `Unit 3 test.docx` in the same folder, a subfolder such as *Keys* or the folder above. The row shows *+ answer key*,
  and the detail opens one from the other.
- **Versions and copies**: identical files anywhere in the folder are copies; `Test v2`, `Test final`,
  `Test - copy`, `Test (1)`, `Test upraveno` in one folder are versions. The filter *Cleanup* lists only files with
  copies or versions, to tidy the drive.
- **Similar materials**: the detail suggests up to six materials with the same topics at the same or a neighbouring
  level — another kind of activity first (a game to a test), favourites preferred.

## For the lesson, favourites and rating

- **+** on a row (or *Add to lesson* in the detail) puts the file into the **For the lesson** basket at the top.
  From there: *Copy to folder* (e.g. to a USB stick or a lesson folder; nothing is overwritten), *Open all*, or
  *Save as set* under a name (*7.A – Thursday*) to use again next year.
- **☆** marks a favourite; *Only favourites* in the filters shows just them. In the detail you can rate a material
  with 1–5 stars; sort *By my rating* puts the best first.

## Search

- Filters on the left, with counts: **level** chips (a document A2–B1 matches A2 and B1), only favourites, type,
  topics, grammar, exercises, my tags, language, format, top folder, status, cleanup. Values in one filter are alternatives; different filters all apply.
- The search box: all words must appear (name, folder, title, topics, tags, note or text), accents and case are
  ignored, plurals match (`games` finds *game*). `"exact phrase"`, `-exclude`, and typed filters:
  `level:a2`, `level:a2-b1`, `type:game` (or `type:hra`), `topic:food`, `tag:7.A`, `lang:en`, `ext:pdf`, `folder:"Grammar"`.
- Sorting: best match, my rating, name, level, newest, folder.
- **Saved searches**: save the current text and filters under a name (e.g. *B1 games*) and reuse them.
- Keys: Ctrl+F search, Enter/double-click open, F5 check, Ctrl+O choose folder, Ctrl+, settings.

## Settings

Language (system, English, Čeština), theme (system, light, dark, grey like Lightroom — the same palettes as
PhotoTools), cataloging of media files, automatic checking, *Re-analyze all* (after an update, from the stored texts), *Remove missing*.
Settings are in `settings.json` next to the catalogs.

## Build

.NET 11 SDK (see `global.json`).

```bash
dotnet test
dotnet run --project src/TeachingMaterials.App
dotnet publish src/TeachingMaterials.App -c Release -r win-x64 -o publish/win-x64
```

Releases: pushing a tag `v<major>.<minor>.<patch>` builds and tests on GitHub Actions and attaches the packages above
to a GitHub release.

## License

MIT. Word lists and libraries: see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
