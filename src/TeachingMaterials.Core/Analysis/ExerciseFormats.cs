using System.Text.RegularExpressions;

namespace TeachingMaterials.Core.Analysis;

/// <summary>A kind of exercise: gap fill, matching, word formation, an essay…</summary>
/// <param name="Id">Stable id stored in catalogs.</param>
/// <param name="English">Label in English.</param>
/// <param name="Czech">Label in Czech.</param>
/// <param name="Rubric">Typical instructions (lower case, no accents), or null.</param>
/// <param name="Name">Words in a file name, or null.</param>
public sealed record ExerciseFormat(string Id, string English, string Czech, Regex? Rubric, Regex? Name)
{
    public string Label(bool czech)
    {
        return czech ? Czech : English;
    }
}

/// <summary>
/// Finds the exercise formats of a document from its instructions ("Use the word given in capitals…"), its layout
/// (lines with gaps, a) b) c) options, T/F) and its name; and the exam part a file is for ("FCE Reading Part 5").
/// </summary>
public static partial class ExerciseFormats
{
    // id | English | Czech | rubric alternatives (in the text) || name alternatives (in the file and folder names)
    private const string Table = """
        multiple-choice|Multiple choice|Výběr z možností|choose the (?:correct|best|right) (?:answer|option|word|picture)|circle the (?:correct|right|best)|for each question,? choose|tick the (?:correct|right) (?:box|answer)|underline the (?:correct|right)|zakrouzkujte spravnou||multiple choice|abcd|vyber z moznosti
        mc-cloze|Multiple-choice cloze|Výběrová doplňovačka|decide which answer \(a, b, c or d\) best fits each gap|choose the (?:correct|best) (?:answer|word) for each (?:gap|space)||multiple choice cloze|mc cloze
        open-cloze|Open cloze|Doplňování slov (open cloze)|think of the word which best fits each gap|use only one word in each gap|write one word (?:in|for) each (?:gap|space)||open cloze
        word-formation|Word formation|Tvoření slov|use the word given in capitals|form a word that fits||word formation|tvoreni slov
        key-word|Key word transformation|Transformace vět|complete the second sentence so that it has a similar meaning|using the word given||key word transformations?|transformations|transformace
        gap-fill|Gap fill|Doplňovačka|fill in the (?:gaps|blanks|missing)|complete the (?:sentences|text|gaps|table|dialogue|conversation)|put the (?:verbs?|words?) in(?:to)? (?:brackets|the correct form)|use the (?:verbs?|words?) in (?:brackets|the box)|doplnte (?:slova|vety|spravne)||gap ?fill|fill in|doplnovacka|doplnovani
        matching|Matching|Přiřazování|match the|which (?:person|paragraph|text|section) (?:says|mentions|is)|connect the|join the (?:halves|sentences)|draw lines|spojte|prirad'?te||matching|match the|match up|prirazovani|spojovacka
        gapped-text|Gapped text|Text s chybějícími větami|sentences have been removed|paragraphs have been removed|choose from the sentences|choose from the paragraphs||gapped text
        true-false|True / false|Pravda / nepravda|true or false|true \/ false|right, wrong or doesn'?t say|\(t\/f\)|write t or f|pravda nebo nepravda||true false|true or false|pravda nepravda
        word-order|Word order|Pořadí slov|put the words in (?:the )?(?:correct |right )?order|unscramble the|order the words|make sentences from the words|seradte slova||word order|unscramble
        crossword|Crossword|Křížovka|crossword|krizovk[ay]||crossword|krizovk[ay]
        word-search|Word search|Osmisměrka|word ?search|find the (?:hidden )?words|osmismerk[ay]||word ?search|osmismerk[ay]
        essay|Essay / article|Esej / článek|write an (?:essay|article|opinion essay)|in your essay|write (?:between|about) \d+(?:\s?(?:-|and)\s?\d+)? words||essay|esej|writing article
        email|Email / letter|E-mail / dopis|write an? (?:email|e-mail|letter|note|message|postcard) to|write to your (?:friend|pen ?friend)|reply to (?:the|this|his|her) (?:email|e-mail|letter)|napiste (?:e-?mail|dopis)||email writing|e-mail writing|letter writing|formal letter|informal letter|dopis
        story|Story|Příběh|write (?:a|the|your) story|your story must begin|look at the (?:three )?pictures\.? write||story writing|vypraveni
        pictures|Describing pictures|Popis obrázků|compare the (?:photographs|photos|pictures)|describe the (?:picture|photo)|talk about the (?:pictures|photos)|popiste obrazek||picture description|describing pictures|popis obrazku
        """;

    private static readonly Lazy<IReadOnlyList<ExerciseFormat>> AllFormats = new(Build);

    public static IReadOnlyList<ExerciseFormat> All => AllFormats.Value;

    public static ExerciseFormat? ById(string id)
    {
        return All.FirstOrDefault(f => f.Id == id);
    }

    /// <summary>The formats of a document, strongest first (at most four).</summary>
    /// <param name="foldedName">File name and folders, lower case without accents.</param>
    /// <param name="foldedText">The text, lower case without accents.</param>
    /// <param name="examTopics">Exam topic ids found (cambridge-fce…), to map "Part 4" to its format.</param>
    /// <param name="examPart">The exam part named in the name or heading ("Use of English Part 4"), or null.</param>
    public static List<string> Detect(string foldedName, string foldedText, IReadOnlyCollection<string> examTopics, out string? examPart)
    {
        ArgumentNullException.ThrowIfNull(foldedName);
        ArgumentNullException.ThrowIfNull(foldedText);
        ArgumentNullException.ThrowIfNull(examTopics);
        var scores = new Dictionary<string, double>(StringComparer.Ordinal);
        void Add(string id, double score) => scores[id] = scores.GetValueOrDefault(id) + score;

        foreach (var format in All)
        {
            if (format.Name?.IsMatch(foldedName) == true)
            {
                Add(format.Id, 10);
            }

            if (format.Rubric is not null && foldedText.Length > 0)
            {
                var hits = format.Rubric.Count(foldedText);
                if (hits > 0)
                {
                    Add(format.Id, 4 + Math.Min(3, hits));
                }
            }
        }

        // Layout: lines with gaps, a) b) c) options, T/F columns.
        if (foldedText.Length > 0)
        {
            var lines = foldedText.Split('\n');
            var gapLines = lines.Count(l => Gap().IsMatch(l));
            var optionLines = lines.Count(l => OptionLine().IsMatch(l));
            var trueFalseLines = lines.Count(l => TrueFalseLine().IsMatch(l));
            if (gapLines >= 4)
            {
                Add("gap-fill", 3 + Math.Min(4, gapLines / 4));
            }

            if (optionLines >= 6)
            {
                Add("multiple-choice", 3 + Math.Min(4, optionLines / 6));
            }

            if (trueFalseLines >= 3)
            {
                Add("true-false", 5);
            }
        }

        // The exam part: from the name, else from the first lines.
        examPart = null;
        var part = ExamPart().Match(foldedName);
        if (!part.Success && foldedText.Length > 0)
        {
            part = ExamPart().Match(foldedText[..Math.Min(400, foldedText.Length)]);
        }

        if (part.Success)
        {
            var skill = part.Groups[1].Value;
            var number = int.Parse(part.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
            examPart = $"{SkillLabel(skill)} Part {number}";
            if (CambridgePart(examTopics, skill, number) is { } mapped)
            {
                Add(mapped, 12);
            }
        }

        // More specific formats replace the general ones they are made of.
        if (scores.ContainsKey("mc-cloze") || scores.ContainsKey("open-cloze") || scores.ContainsKey("word-formation") || scores.ContainsKey("key-word"))
        {
            scores.Remove("gap-fill");
        }

        if (scores.ContainsKey("mc-cloze"))
        {
            scores.Remove("multiple-choice");
        }

        var ordered = scores.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).ToList();
        var best = ordered.Count > 0 ? ordered[0].Value : 0;
        return [.. ordered.Where(kv => kv.Value >= 4 && kv.Value >= best * 0.4).Take(4).Select(kv => kv.Key)];
    }

    private static string SkillLabel(string skill)
    {
        return skill switch
        {
            "use of english" => "Use of English",
            "reading and use of english" => "Reading and Use of English",
            "reading and writing" => "Reading and Writing",
            "reading" or "cteni" => "Reading",
            "listening" or "poslech" => "Listening",
            "writing" or "psani" => "Writing",
            _ => "Speaking",
        };
    }

    /// <summary>The format of a numbered part of a Cambridge exam (2020+ formats), or null.</summary>
    private static string? CambridgePart(IReadOnlyCollection<string> exams, string skill, int part)
    {
        var useOfEnglish = skill is "use of english" or "reading and use of english";
        var reading = useOfEnglish || skill is "reading" or "reading and writing" or "cteni";
        var writing = skill is "writing" or "psani";
        if (exams.Contains("cambridge-fce") || exams.Contains("cambridge-cae") || exams.Contains("cambridge-cpe"))
        {
            if (reading)
            {
                var cae = exams.Contains("cambridge-cae");
                return part switch
                {
                    1 => "mc-cloze",
                    2 => "open-cloze",
                    3 => "word-formation",
                    4 => "key-word",
                    5 => "multiple-choice",
                    6 => cae ? "matching" : "gapped-text",
                    7 => cae ? "gapped-text" : "matching",
                    8 => "matching",
                    _ => null,
                };
            }

            return writing && part == 1 ? "essay" : null;
        }

        if (exams.Contains("cambridge-pet"))
        {
            if (writing)
            {
                return part == 1 ? "email" : part == 2 ? "story" : null;
            }

            return reading ? part switch
            {
                1 or 3 => "multiple-choice",
                2 => "matching",
                4 => "gapped-text",
                5 => "mc-cloze",
                6 => "open-cloze",
                _ => null,
            } : null;
        }

        if (exams.Contains("cambridge-ket") && reading)
        {
            return part switch
            {
                1 or 3 => "multiple-choice",
                2 => "matching",
                4 => "mc-cloze",
                5 => "open-cloze",
                6 => "email",
                7 => "story",
                _ => null,
            };
        }

        return null;
    }

    private static List<ExerciseFormat> Build()
    {
        var formats = new List<ExerciseFormat>();
        foreach (var line in Table.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var halves = line.Split("||");
            var parts = halves[0].Split('|');
            var names = halves.Length > 1 ? halves[1].Split('|') : [];
            formats.Add(new ExerciseFormat(parts[0], parts[1], parts[2], Pattern(parts[3..]), names.Length > 0 ? Pattern(names) : null));
        }

        return formats;
    }

    private static Regex Pattern(IEnumerable<string> alternatives)
    {
        return new Regex($@"(?<![\p{{L}}\d])(?:{string.Join('|', alternatives)})(?![\p{{L}}\d])", RegexOptions.CultureInvariant | RegexOptions.Compiled);
    }

    /// <summary>A gap: ____, ……, ........, or (1) ____.</summary>
    [GeneratedRegex(@"_{3,}|\.{5,}|…{2,}")]
    internal static partial Regex Gap();

    [GeneratedRegex(@"^\s*(?:\(?[a-d]\)|[a-d][\.\)])\s+\S")]
    private static partial Regex OptionLine();

    [GeneratedRegex(@"(?:\bt\s*/\s*f\b|\btrue\s*/\s*false\b|\bt\s{2,}f\s*$)")]
    private static partial Regex TrueFalseLine();

    [GeneratedRegex(@"(reading and use of english|reading and writing|use of english|reading|listening|writing|speaking|cteni|poslech|psani)\s*(?:-|–|:)?\s*(?:part|cast|p\.)\s*(\d)(?!\d)")]
    private static partial Regex ExamPart();
}
