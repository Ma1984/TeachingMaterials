using System.Globalization;
using System.Text;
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
    public const int Version = 1;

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
        DetermineTopics(analysis, nameText, foldedText);
        analysis.Keywords = Keywords(tokens, analysis.Language);
        return analysis;
    }

    // ---- Level ------------------------------------------------------------------------------------------------

    private static void DetermineLevel(DocumentAnalysis analysis, string[] segments, string fileName, string text, List<Token> tokens)
    {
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
                analysis.Evidence.Add($"level from name \"{name}\" ({marker.Evidence})");
                break;
            }
        }

        // The vocabulary profile is computed anyway: it is shown in the detail panel.
        var estimate = analysis.Language is null or "en" ? EstimateFromVocabulary(tokens, analysis.AverageSentenceLength) : null;
        if (estimate is not null)
        {
            analysis.LevelProfile = estimate.Value.Profile;
        }

        if (analysis.LevelSource == LevelSource.Path)
        {
            return;
        }

        // 2. The text says it.
        if (LevelMarkers.InText(text) is { } stated)
        {
            analysis.Level = stated.Level;
            analysis.LevelMax = stated.Max;
            analysis.LevelSource = LevelSource.Text;
            analysis.LevelConfidence = 0.85;
            analysis.Evidence.Add($"level stated in the text ({stated.Evidence})");
            return;
        }

        // 3. Estimated from the words.
        if (estimate is { } e)
        {
            analysis.Level = e.Level;
            analysis.LevelSource = LevelSource.Vocabulary;
            analysis.LevelConfidence = e.Confidence;
            analysis.Evidence.Add(e.Evidence);
        }
    }

    internal readonly record struct Estimate(CefrLevel Level, double Confidence, double[] Profile, string Evidence);

    /// <summary>
    /// The lowest level whose words cover <see cref="CoverageThreshold"/> of the text's content words. Each distinct
    /// word counts with the square root of its frequency, so a topic word repeated twenty times does not decide.
    /// Long sentences raise the result by one level.
    /// </summary>
    internal static Estimate? EstimateFromVocabulary(IReadOnlyList<Token> tokens, double averageSentenceLength)
    {
        var words = CefrWordList.English;
        var counts = new Dictionary<string, (int Count, CefrLevel? Level)>(StringComparer.Ordinal);
        foreach (var token in tokens)
        {
            var w = token.Lower;
            if (w.Length <= 2 || EnglishFunctionWords.Contains(w))
            {
                continue;
            }

            var wordLevel = words.LevelOf(w);
            if (wordLevel is null && token.CapitalizedMidSentence)
            {
                // Names of people and places are not vocabulary.
                continue;
            }

            counts[w] = counts.TryGetValue(w, out var c) ? (c.Count + 1, c.Level) : (1, wordLevel);
        }

        var profile = new double[7];
        foreach (var (count, wordLevel) in counts.Values)
        {
            profile[wordLevel is { } l ? (int)l : 6] += Math.Sqrt(count);
        }

        var total = profile.Sum();
        var known = total - profile[6];
        var knownTokens = counts.Values.Where(v => v.Level is not null).Sum(v => v.Count);
        if (knownTokens < MinWordsForEstimate || known <= 0)
        {
            return null;
        }

        // Mostly words that are not in the word list: not an English text after all (or OCR noise).
        if (profile[6] / total > 0.5)
        {
            return null;
        }

        for (var i = 0; i < 7; i++)
        {
            profile[i] = Math.Round(profile[i] / total, 4);
        }

        var cumulative = 0.0;
        var level = CefrLevel.C2;
        var knownShare = known / total;
        for (var i = 0; i < 6; i++)
        {
            cumulative += profile[i] / knownShare;
            if (cumulative >= CoverageThreshold)
            {
                level = (CefrLevel)i;
                break;
            }
        }

        var evidence = new StringBuilder().Append(CultureInfo.InvariantCulture, $"estimated from {knownTokens} known words");
        if (averageSentenceLength >= 22 && level < CefrLevel.C1)
        {
            level++;
            evidence.Append(CultureInfo.InvariantCulture, $", long sentences ({averageSentenceLength:0.#} words)");
        }
        else if (averageSentenceLength is > 0 and < 7 && level is CefrLevel.B2 or CefrLevel.C1 && knownTokens < 150)
        {
            level--;
            evidence.Append(CultureInfo.InvariantCulture, $", short sentences ({averageSentenceLength:0.#} words)");
        }

        var confidence = Math.Round(Math.Min(0.75, 0.3 + (knownTokens / 1000.0)), 2);
        return new Estimate(level, confidence, profile, evidence.ToString());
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
                analysis.Evidence.Add($"{type}: in the name");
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

    private static void DetermineTopics(DocumentAnalysis analysis, string nameText, string foldedText)
    {
        var found = new List<(string Id, double Score)>();
        var words = Math.Max(1, analysis.WordCount);
        foreach (var topic in Topics.All)
        {
            if (topic.Pattern.IsMatch(nameText))
            {
                found.Add((topic.Id, 100));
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

            if (topic.NamePattern)
            {
                // Exam acronyms in running text ("pet") are too ambiguous; grammar names are fine.
                if (topic.Category == TopicCategory.Exam && matches.All(m => m.Value.Length <= 3))
                {
                    continue;
                }

                found.Add((topic.Id, 10 + matches.Count));
                continue;
            }

            var distinct = matches.Select(m => m.Value).Distinct(StringComparer.Ordinal).Count();
            // Word sets need several different words, and enough of them for the length of the text.
            if (distinct >= 4 && matches.Count >= Math.Max(5, words / 150.0))
            {
                found.Add((topic.Id, distinct + (matches.Count / 4.0)));
            }
        }

        analysis.Topics = [.. found.OrderByDescending(f => f.Score).Take(6).Select(f => f.Id)];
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
                && !line.StartsWith("name", StringComparison.OrdinalIgnoreCase))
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
