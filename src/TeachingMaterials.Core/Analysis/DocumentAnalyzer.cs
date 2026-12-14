using System.Globalization;
using System.Text.RegularExpressions;
using TeachingMaterials.Core.Extraction;
using TeachingMaterials.Core.Model;

namespace TeachingMaterials.Core.Analysis;

/// <summary>
/// Offline analysis of one document: language, CEFR level, material types, topics, keywords, title and excerpt.
/// Uses the file name and folders as much as the text, because teachers name their files well
/// ("B1/Grammar/Past simple test.docx").
/// </summary>
public static partial class DocumentAnalyzer
{
    /// <summary>Raise when the rules change: catalogs then re-analyze their stored texts at the next check.</summary>
    public const int Version = 3;

    /// <summary>Share of the (weighted) known words that must be at or below a level for the text to be that level.</summary>
    internal const double CoverageThreshold = 0.92;

    private const int MinWordsForEstimate = 25;

    public static DocumentAnalysis Analyze(string relativePath, FileKind kind, ExtractedText extracted)
    {
        ArgumentNullException.ThrowIfNull(relativePath);
        ArgumentNullException.ThrowIfNull(extracted);
        var analysis = new DocumentAnalysis { AnalyzerVersion = Version, PageCount = extracted.PageCount };
        var text = extracted.Text ?? "";
        var tokens = Tokenizer.Words(text);
        analysis.WordCount = tokens.Count;
        analysis.AverageSentenceLength = Math.Round(Tokenizer.AverageSentenceLength(text), 1);

        var segments = relativePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var fileName = Path.GetFileNameWithoutExtension(segments.Length > 0 ? segments[^1] : relativePath);
        analysis.Title = Title(extracted.Title, text, fileName);
        analysis.Excerpt = Excerpt(text);

        // Language: from the text; a document without text (media, Google link) is assumed to be in English when
        // its name has English words, which is what the catalog is mostly about.
        var languages = LanguageDetector.Detect(tokens);
        if (languages.Count > 0)
        {
            analysis.Language = languages[0].Language;
            analysis.OtherLanguages = [.. languages.Skip(1).Where(l => l.Share >= 0.15).Select(l => l.Language)];
        }

        if (extracted.Approximate)
        {
            analysis.Evidence.Add("text read approximately (old binary format)");
        }

        DetermineLevel(analysis, segments, fileName, text, tokens);
        var nameText = Tokenizer.Fold(string.Join(" / ", segments.Select(s => Path.GetFileNameWithoutExtension(s))) + " / " + (extracted.Title ?? "")).Replace('_', ' ');
        var foldedText = Tokenizer.Fold(text);
        DetermineTypes(analysis, kind, nameText, foldedText);
        DetermineTopics(analysis, segments, extracted.Title, foldedText);
        DetermineExercises(analysis, nameText, foldedText);
        analysis.Keywords = Keywords(tokens, analysis.Language);
        return analysis;
    }

    // ---- Level ------------------------------------------------------------------------------------------------

    private static void DetermineLevel(DocumentAnalysis analysis, string[] segments, string fileName, string text, List<Token> tokens)
    {
        // The content estimate is computed anyway: the detail panel shows it next to a level from the name.
        if (analysis.Language is null or "en" && ContentLevel.Estimate(tokens, analysis.AverageSentenceLength) is { } estimate)
        {
            analysis.ContentLevel = estimate.Level;
            analysis.ContentScore = Math.Round(estimate.Score, 2);
            analysis.LevelProfile = [.. estimate.Features.Profile.Select(p => Math.Round(p, 4))];
        }

        // 1. The name: the file name first, then the nearest folder up.
        var names = new List<string> { fileName };
        names.AddRange(segments.Reverse().Skip(1));
        foreach (var name in names)
        {
            if (LevelMarkers.InName(name) is { } marker)
            {
                analysis.Level = marker.Level;
                analysis.LevelMax = marker.Max;
                analysis.LevelSource = LevelSource.Path;
                analysis.LevelConfidence = 0.95;
                analysis.LevelMarker = marker.Evidence;
                analysis.LevelMarkerIn = name;
                analysis.Evidence.Add($"level from name \"{name}\" ({marker.Evidence})");
                return;
            }
        }

        // 2. The text says it.
        if (LevelMarkers.InText(text) is { } stated)
        {
            analysis.Level = stated.Level;
            analysis.LevelMax = stated.Max;
            analysis.LevelSource = LevelSource.Text;
            analysis.LevelConfidence = 0.85;
            analysis.LevelMarker = stated.Evidence;
            analysis.Evidence.Add($"level stated in the text ({stated.Evidence})");
            return;
        }

        // 3. Estimated from the content.
        if (analysis.ContentLevel is { } level && ContentLevel.Estimate(tokens, analysis.AverageSentenceLength) is { } e)
        {
            analysis.Level = level;
            analysis.LevelSource = LevelSource.Vocabulary;
            analysis.LevelConfidence = e.Confidence;
            // Right between two levels: show both (A2–B1).
            if (ContentLevel.Range(e.Score) is { } range)
            {
                analysis.Level = range.Low;
                analysis.LevelMax = range.High;
            }

            analysis.Evidence.Add(string.Create(CultureInfo.InvariantCulture, $"estimated from content: score {e.Score:0.00} ({e.Features.KnownWords} listed words, {e.Features.SentenceLength:0.#} words/sentence, {e.Features.Profile[6]:P0} unlisted)"));
        }
    }

    // ---- Types ------------------------------------------------------------------------------------------------

    private static void DetermineTypes(DocumentAnalysis analysis, FileKind kind, string nameText, string foldedText)
    {
        var scores = new Dictionary<MaterialType, double>();
        foreach (var (type, pattern) in TypeRules.Name)
        {
            var hits = pattern.Count(nameText);
            if (hits > 0)
            {
                scores[type] = scores.GetValueOrDefault(type) + 10;
                analysis.TypesFromName.Add(type);
            }
        }

        // Text hits: at least TypeRules.TextThreshold, and more in long documents.
        var words = Math.Max(1, analysis.WordCount);
        var threshold = Math.Max(TypeRules.TextThreshold, words / 500.0);
        foreach (var (type, pattern) in TypeRules.Text)
        {
            var hits = pattern.Count(foldedText);
            if (hits >= threshold)
            {
                scores[type] = scores.GetValueOrDefault(type) + Math.Min(9, hits);
            }
        }

        if (kind == FileKind.Presentation || kind == FileKind.GoogleSlides)
        {
            scores[MaterialType.Presentation] = 10;
        }

        if (kind == FileKind.Audio && !scores.ContainsKey(MaterialType.Song))
        {
            scores[MaterialType.Listening] = scores.GetValueOrDefault(MaterialType.Listening) + 10;
        }

        // A gap-fill on a grammar point is a grammar worksheet even if the word "grammar" never appears.
        if (!scores.ContainsKey(MaterialType.Grammar) && Topics.All.Any(t => t.Category == TopicCategory.Grammar && t.Pattern.IsMatch(nameText)))
        {
            scores[MaterialType.Grammar] = 10;
        }

        // Up to four types, strongest first; weak text-only types are dropped when strong ones exist.
        var ordered = scores.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key).ToList();
        var best = ordered.Count > 0 ? ordered[0].Value : 0;
        analysis.Types = [.. ordered.Where(kv => kv.Value >= Math.Min(best, 10) * 0.4).Take(4).Select(kv => kv.Key)];
    }

    // ---- Topics -----------------------------------------------------------------------------------------------

    private static void DetermineTopics(DocumentAnalysis analysis, string[] segments, string? title, string foldedText)
    {
        // Grammar points and exams may be named anywhere up the path ("Grammar/Present perfect/…"). Vocabulary themes
        // only count in the file's own name, its folder and its title: a folder "Transport" three levels up says
        // little about a worksheet deep inside it.
        var names = segments.Select(s => Path.GetFileNameWithoutExtension(s)).ToList();
        var fullName = Fold(string.Join(" / ", names) + " / " + title);
        var nearName = Fold(string.Join(" / ", names.TakeLast(2)) + " / " + title);
        var lines = foldedText.Split('\n');
        var hits = new List<TopicHit>();
        var words = Math.Max(1, analysis.WordCount);
        foreach (var topic in Topics.All)
        {
            var nameText = topic.NamePattern ? fullName : nearName;
            if (topic.Pattern.IsMatch(nameText))
            {
                hits.Add(new TopicHit { Id = topic.Id, FromName = true, Score = 1000 });
                continue;
            }

            if (foldedText.Length == 0)
            {
                continue;
            }

            var matches = topic.Pattern.Matches(foldedText);
            if (matches.Count == 0)
            {
                continue;
            }

            var distinct = matches.Select(m => m.Value).Distinct(StringComparer.Ordinal).ToList();
            if (topic.NamePattern)
            {
                // Exam acronyms in running text ("pet") are too ambiguous; grammar names count when the text names
                // them twice or in its heading ("Present perfect – exercises").
                if (topic.Category == TopicCategory.Exam && matches.All(m => m.Value.Length <= 3))
                {
                    continue;
                }

                if (matches.Count >= 2 || matches[0].Index < 300)
                {
                    hits.Add(new TopicHit { Id = topic.Id, Count = matches.Count, Words = [.. distinct.Take(3)], Score = 20 + matches.Count });
                }

                continue;
            }

            // Word sets: several different words, dense enough for the length of the text, and spread over the
            // text, so that one sentence about buses does not make a worksheet "Transport".
            var density = (double)matches.Count / words;
            var spread = SpreadOver(lines, matches);
            if (distinct.Count >= 4 && matches.Count >= Math.Max(5, words * MinTopicDensity) && spread >= 3)
            {
                hits.Add(new TopicHit
                {
                    Id = topic.Id,
                    Count = matches.Count,
                    Words = [.. distinct.Take(6)],
                    Score = (density * 100) + distinct.Count,
                });
            }
        }

        // Grammar points the exercises test without naming them: "She ____ (go) there yesterday."
        if (foldedText.Length > 0)
        {
            foreach (var (id, lineCount) in GrammarExercises.Detect(foldedText))
            {
                if (hits.Any(h => h.Id == id))
                {
                    continue;
                }

                hits.Add(new TopicHit { Id = id, FromExercises = true, Count = lineCount, Score = 15 + lineCount });
            }
        }

        // Keep what is clearly about the document: named topics, plus text topics close to the strongest one of
        // their kind (grammar points and themes are compared separately: a past simple worksheet about holidays
        // has both).
        static bool IsGrammar(TopicHit h) => Topics.ById(h.Id)?.Category == TopicCategory.Grammar;
        var bestGrammar = hits.Where(h => !h.FromName && IsGrammar(h)).Select(h => h.Score).DefaultIfEmpty(0).Max();
        var bestOther = hits.Where(h => !h.FromName && !IsGrammar(h)).Select(h => h.Score).DefaultIfEmpty(0).Max();
        var kept = hits
            .Where(h => h.FromName || h.Score >= (IsGrammar(h) ? bestGrammar : bestOther) * 0.35)
            .OrderByDescending(h => h.FromName)
            .ThenByDescending(h => IsGrammar(h) ? h.Score : h.Score * 1.2)
            .Take(MaxTopics)
            .ToList();
        analysis.TopicHits = kept;
        analysis.Topics = [.. kept.Select(h => h.Id)];
    }

    // ---- Exercises --------------------------------------------------------------------------------------------

    private static void DetermineExercises(DocumentAnalysis analysis, string nameText, string foldedText)
    {
        var exams = analysis.Topics.Where(id => Topics.ById(id)?.Category == TopicCategory.Exam).ToList();
        analysis.Exercises = ExerciseFormats.Detect(nameText, foldedText, exams, out var examPart);
        analysis.ExamPart = examPart;

        // An exercise on a grammar point is grammar practice even when it never says "grammar".
        if (!analysis.Types.Contains(MaterialType.Grammar) && analysis.TopicHits.Any(h => h.FromExercises) && analysis.Types.Count < 4)
        {
            analysis.Types.Add(MaterialType.Grammar);
        }

        if (examPart is not null && !analysis.Types.Contains(MaterialType.ExamPrep) && exams.Count > 0 && analysis.Types.Count < 4)
        {
            analysis.Types.Add(MaterialType.ExamPrep);
        }
    }

    private const double MinTopicDensity = 0.02;
    private const int MaxTopics = 4;

    private static string Fold(string name)
    {
        return Tokenizer.Fold(name).Replace('_', ' ');
    }

    /// <summary>How many different lines (paragraphs, cells, sentences of a list) the matches fall on.</summary>
    private static int SpreadOver(string[] lines, MatchCollection matches)
    {
        var starts = new int[lines.Length];
        var position = 0;
        for (var i = 0; i < lines.Length; i++)
        {
            starts[i] = position;
            position += lines[i].Length + 1;
        }

        var seen = new HashSet<int>();
        foreach (Match match in matches)
        {
            var index = Array.BinarySearch(starts, match.Index);
            seen.Add(index >= 0 ? index : ~index - 1);
        }

        // One long paragraph (PDF without line breaks): count sentences instead.
        if (seen.Count < 3 && lines.Length <= 3)
        {
            var sentences = new HashSet<int>();
            var text = string.Join('\n', lines);
            foreach (Match match in matches)
            {
                sentences.Add(text.AsSpan(0, match.Index).Count('.') + text.AsSpan(0, match.Index).Count('?') + text.AsSpan(0, match.Index).Count('!'));
            }

            return sentences.Count;
        }

        return seen.Count;
    }

    // ---- Keywords, title, excerpt -----------------------------------------------------------------------------

    private static List<string> Keywords(List<Token> tokens, string? language)
    {
        if (language is not (null or "en"))
        {
            return [];
        }

        var words = CefrWordList.English;
        var scores = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var token in tokens)
        {
            var w = token.Lower;
            if (w.Length < 4 || EnglishFunctionWords.Contains(w) || token.CapitalizedMidSentence)
            {
                continue;
            }

            var level = words.LevelOf(w);
            if (level is null)
            {
                continue;
            }

            var weight = level switch
            {
                CefrLevel.A1 => 0.6,
                CefrLevel.A2 => 0.9,
                _ => 1.2,
            };
            scores[w] = scores.GetValueOrDefault(w) + weight;
        }

        return [.. scores.Where(kv => kv.Value >= 1.8).OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).Take(10).Select(kv => kv.Key)];
    }

    private static string Title(string? propertyTitle, string text, string fileName)
    {
        if (!string.IsNullOrWhiteSpace(propertyTitle))
        {
            var t = WordPrefix().Replace(propertyTitle.Trim(), "");
            if (t.Length >= 3 && !GenericTitle().IsMatch(t))
            {
                return t;
            }
        }

        foreach (var raw in text.Split('\n', 12))
        {
            var line = Spaces().Replace(raw, " ").Trim();
            if (line.Length is >= 4 and <= 90 && line.Count(char.IsLetter) >= line.Length / 2 && line.Contains(' ', StringComparison.Ordinal)
                && !line.StartsWith("name", StringComparison.OrdinalIgnoreCase)
                && !char.IsDigit(line[0]) && !ExerciseFormats.Gap().IsMatch(line))
            {
                return line;
            }
        }

        return fileName.Replace('_', ' ');
    }

    private static string? Excerpt(string text)
    {
        var compact = Spaces().Replace(text, " ").Trim();
        if (compact.Length == 0)
        {
            return null;
        }

        return compact.Length <= 600 ? compact : compact[..600] + "…";
    }

    [GeneratedRegex(@"^Microsoft (?:Word|PowerPoint) - ")]
    private static partial Regex WordPrefix();

    [GeneratedRegex(@"^(?:document|dokument|presentation|prezentace|untitled|bez názvu|slide)\s*\d*$|^PowerPoint Presentation$", RegexOptions.IgnoreCase)]
    private static partial Regex GenericTitle();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    /// <summary>Very common words that say nothing about the level.</summary>
    internal static readonly HashSet<string> EnglishFunctionWords = new(
        "the and of to in is you that it for are on with as was this be have at or not your what can they from but we an there do which their if will my all one has about when how who would his her so him she he me our them its were been had did does yes no these those than then also just very".Split(' '),
        StringComparer.Ordinal);
}
