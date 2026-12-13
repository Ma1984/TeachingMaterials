# TeachingMaterials

A desktop catalog of teaching materials (Windows, Linux and **Chromebook**): choose the folder with your materials,
and every document in it is read and analyzed **offline**: language, **CEFR level (A1–C2)**, **type** (test, game,
grammar, reading, …) and **topics**. Then find what you need for a lesson with full-text search and filters, for
example *English, A2 or B1, a game about food*.

*Česky:* desktopový katalog výukových materiálů. Vyberete složku (např. na Google Disku), aplikace přečte všechny
dokumenty a určí jazyk, úroveň A1–C2, typ (písemka, hra, gramatika, čtení…) a témata. Pak materiály vyhledáte podle
textu, úrovně, typu, tématu a vlastních štítků. UI je v češtině i angličtině.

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
- At every start (and with **⟳** / F5) the catalog is compared with the folder, in the background:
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
  1. the **name** of the file or of the nearest folder: `A2`, `A2-B1`, `B1+`, *Beginner*, *Elementary*,
     *Pre-intermediate* (A2–B1), *Intermediate*, *Upper-intermediate*, *Advanced*, *Proficiency*, *Starters/Movers/Flyers*,
     `KET`/`PET`/`FCE`/`CAE`/`CPE` (in capitals), Czech *začátečníci*, *mírně/středně pokročilí*;
  2. a level **stated near the start of the text** (`Level: A2`, `CEFR B1`, `(B2) level`);
  3. an **estimate from the vocabulary**: every English word is looked up in the CEFR-J word list (A1–B2, ~7,800
     words) and the Octanove C1/C2 list; the level is the lowest one whose words cover 92 % of the content words
     (each distinct word weighted by the square root of its frequency, names skipped). Long sentences raise it by one
     level. The detail panel shows the profile (share of words per level) and *Why this level and type*.
- **Type** (several possible): test/quiz, game, grammar, vocabulary, reading, listening, writing, speaking,
  pronunciation, worksheet, lesson plan, flashcards, song, presentation, exam practice, answer key — from words in the
  name (English and Czech: *písemka, hra, slovíčka, poslech, klíč…*) and typical instructions in the text
  (*fill in, roll the dice, listen and…, Name: ____, /20 points*).
- **Topics**: about 30 grammar points (*present perfect, conditionals, passive…*), 25 vocabulary themes
  (*food, family, school & education, travel, environment…*), occasions (*Christmas, Halloween…*) and exams
  (*Cambridge KET…CPE, maturita, IELTS*).
- **Keywords**, the **title** (document properties or first line) and the start of the text.

The analysis is a heuristic. Everything can be corrected in *My classification* (level or range, types, tags, note);
your edits win over the analysis and are kept when the file changes or moves.

## Search

- Filters on the left, with counts: **level** chips (a document A2–B1 matches A2 and B1), type, topics, grammar,
  my tags, language, format, top folder, status. Values in one filter are alternatives; different filters all apply.
- The search box: all words must appear (name, folder, title, topics, tags, note or text), accents and case are
  ignored, plurals match (`games` finds *game*). `"exact phrase"`, `-exclude`, and typed filters:
  `level:a2`, `level:a2-b1`, `type:game` (or `type:hra`), `topic:food`, `tag:7.A`, `lang:en`, `ext:pdf`, `folder:"Grammar"`.
- Sorting: best match, name, level, newest, folder.
- **Saved searches**: save the current text and filters under a name (e.g. *B1 games*) and reuse them.
- Keys: Ctrl+F search, Enter/double-click open, F5 check, Ctrl+O choose folder, Ctrl+, settings.

## Settings

Language (system, English, Čeština), theme (system, light, dark, grey like Lightroom — the same palettes as
PhotoTools), cataloging of media files, *Re-analyze all* (after an update, from the stored texts), *Remove missing*.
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
