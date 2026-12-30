# Third-party notices

TeachingMaterials is MIT licensed (see [LICENSE](LICENSE)). It includes or uses:

## CEFR-J Vocabulary Profile 1.5

`crates/tm-core/data/cefrj-vocabulary-profile-1.5.csv`, from
[openlanguageprofiles/olp-en-cefrj](https://github.com/openlanguageprofiles/olp-en-cefrj).

> The CEFR-J Wordlist Version 1.5. Compiled by Yukio Tono, Tokyo University of Foreign Studies.
> Retrieved from http://www.cefr-j.org/download.html on 1/20/2020.

The CEFR-J vocabulary profile can be used for research and commercial purposes with no charge, provided that the
dataset is cited properly. The copyright belongs to Tono Laboratory at TUFS (Tokyo University of Foreign Studies).
Neither CEFR-J nor Open Language Profiles is responsible or liable for any inaccuracies in the dataset or any damage
resulting from using the dataset.

## Octanove Vocabulary Profile C1/C2 1.0

`crates/tm-core/data/octanove-vocabulary-profile-c1c2-1.0.csv`, created by
[Octanove Labs](http://www.octanove.com/), from the same repository. Licensed under
[Creative Commons Attribution-ShareAlike 4.0 International](https://creativecommons.org/licenses/by-sa/4.0/);
the file is distributed unchanged under that license.

## Figtree

`app/ui/fonts`, copyright 2022 The Figtree Project Authors, SIL Open Font License 1.1 (`app/ui/fonts/OFL.txt`).

## Libraries (Rust)

[Tauri](https://tauri.app) and its plugins, serde, regex, zip, quick-xml, pdf-extract, notify and others, under the MIT, Apache 2.0, BSD, ISC and
similar licenses; a few parts of the window toolkit are under the MPL 2.0 and used unchanged. The full list with versions is in `Cargo.lock`; `cargo tree --format "{p} {l}"` prints the license of each.
