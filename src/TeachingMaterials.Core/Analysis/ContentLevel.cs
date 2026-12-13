using TeachingMaterials.Core.Model;

namespace TeachingMaterials.Core.Analysis;

/// <summary>Measurements of an English text that tell its difficulty.</summary>
/// <param name="Profile">Share of (weighted) content words per level A1…C2, and a seventh share for words not in the word lists.</param>
/// <param name="MeanLevel">Average level of the listed content words (A1 = 0 … C2 = 5).</param>
/// <param name="Level90">Level index under which 90 % of the listed content words are.</param>
/// <param name="SentenceLength">Average words per sentence.</param>
/// <param name="WordLength">Average letters per content word.</param>
/// <param name="LongWords">Share of content words with 9 or more letters.</param>
/// <param name="KnownWords">How many content-word occurrences were found in the word lists.</param>
public sealed record TextFeatures(double[] Profile, double MeanLevel, double Level90, double SentenceLength, double WordLength, double LongWords, int KnownWords)
{
    /// <summary>The values the level model uses, in the order of <see cref="ContentLevel.Weights"/>.</summary>
    public double[] Vector()
    {
        var a1 = Profile[0];
        var a2 = a1 + Profile[1];
        var b1 = a2 + Profile[2];
        var b2 = b1 + Profile[3];
        return [1, a1, a2, b1, b2, Profile[6], MeanLevel, Level90, Math.Min(SentenceLength, 40), Math.Log(1 + Math.Min(SentenceLength, 40)), WordLength, LongWords];
    }
}

/// <summary>The level of a text estimated from its words and sentences.</summary>
public readonly record struct ContentEstimate(CefrLevel Level, double Score, double Confidence, TextFeatures Features);

/// <summary>
/// Estimates the CEFR level of an English text from its content: how many of its words belong to each level of the
/// CEFR-J / Octanove word lists, how many are not listed at all, and how long its sentences and words are.
/// The weights are a linear model fitted on groups of sentences that English teachers rated A1–C2 (the CEFR-SP
/// corpus, Arase et al. 2022); the corpus itself is not part of the app.
/// </summary>
public static class ContentLevel
{
    /// <summary>Fewer listed words than this give no estimate.</summary>
    public const int MinKnownWords = 20;

    // Fitted by scripts/calibrate-level.py (CEFR-SP, ridge 0.5): on held-out data 86 % of the pseudo-documents got
    // the teachers' level and all were within one level.
    internal static readonly double[] Weights = [-13.1597, 2.0145, 1.9553, 2.2142, -2.8280, 3.9671, 1.3995, 0.2012, -0.0389, 2.4691, 0.9965, -1.3299];

    /// <summary>Scores between Cuts[i-1] and Cuts[i] are level i (A1 = 0).</summary>
    internal static readonly double[] Cuts = [0.5003, 1.3818, 2.5857, 3.5584, 4.4151];

    /// <summary>A score this close to a cut point is shown as a range of the two levels (A2–B1).</summary>
    internal const double RangeMargin = 0.15;

    public static TextFeatures? Features(IReadOnlyList<Token> tokens, double sentenceLength)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        var words = CefrWordList.English;
        var counts = new Dictionary<string, (int Count, CefrLevel? Level)>(StringComparer.Ordinal);
        foreach (var token in tokens)
        {
            var w = token.Lower;
            if (w.Length <= 2 || DocumentAnalyzer.EnglishFunctionWords.Contains(w))
            {
                continue;
            }

            if (counts.TryGetValue(w, out var seen))
            {
                counts[w] = (seen.Count + 1, seen.Level);
                continue;
            }

            var level = words.LevelOf(w);
            // Names of people and places, and words with letters English does not use (Czech instructions), are not vocabulary.
            if (level is null && (token.CapitalizedMidSentence || !w.All(c => c is >= 'a' and <= 'z' or '\'')))
            {
                continue;
            }

            counts[w] = (1, level);
        }

        var known = counts.Values.Where(v => v.Level is not null).Sum(v => v.Count);
        if (known < MinKnownWords)
        {
            return null;
        }

        var profile = new double[7];
        double letters = 0, longWords = 0, weightSum = 0, levelSum = 0, knownWeight = 0;
        foreach (var (word, (count, level)) in counts)
        {
            var weight = Math.Sqrt(count);
            profile[level is { } l ? (int)l : 6] += weight;
            weightSum += weight;
            letters += word.Length * weight;
            if (word.Length >= 9)
            {
                longWords += weight;
            }

            if (level is { } lv)
            {
                levelSum += (int)lv * weight;
                knownWeight += weight;
            }
        }

        for (var i = 0; i < 7; i++)
        {
            profile[i] /= weightSum;
        }

        // Level under which 90 % of the listed words are, interpolated inside the level.
        var knownShare = 1 - profile[6];
        var cumulative = 0.0;
        var level90 = 5.0;
        for (var i = 0; i < 6; i++)
        {
            var share = profile[i] / knownShare;
            if (cumulative + share >= 0.9)
            {
                level90 = i + ((0.9 - cumulative) / Math.Max(share, 1e-9));
                break;
            }

            cumulative += share;
        }

        return new TextFeatures(profile, levelSum / knownWeight, level90, sentenceLength, letters / weightSum, longWords / weightSum, known);
    }

    /// <summary>A continuous difficulty, roughly 0 ≈ A1 … 5 ≈ C2 (see <see cref="Cuts"/>).</summary>
    public static double Score(TextFeatures features)
    {
        ArgumentNullException.ThrowIfNull(features);
        var x = features.Vector();
        var score = 0.0;
        for (var i = 0; i < x.Length; i++)
        {
            score += Weights[i] * x[i];
        }

        return score;
    }

    public static ContentEstimate? Estimate(IReadOnlyList<Token> tokens, double sentenceLength)
    {
        if (Features(tokens, sentenceLength) is not { } features)
        {
            return null;
        }

        var score = Score(features);
        var level = LevelOf(score);
        // More words: a surer estimate. A score near a cut point between two levels is less sure.
        var distance = Cuts.Min(c => Math.Abs(score - c));
        var amount = Math.Min(1.0, features.KnownWords / 250.0);
        var confidence = Math.Round(Math.Clamp(0.3 + (0.3 * amount) + (0.3 * Math.Min(1, distance / 0.5)), 0.2, 0.85), 2);
        return new ContentEstimate(level, score, confidence, features);
    }

    public static CefrLevel LevelOf(double score)
    {
        var level = 0;
        while (level < Cuts.Length && score >= Cuts[level])
        {
            level++;
        }

        return (CefrLevel)level;
    }

    /// <summary>The upper level of a range when the score is near the cut above or below its level, else null.</summary>
    public static (CefrLevel Low, CefrLevel High)? Range(double score)
    {
        for (var i = 0; i < Cuts.Length; i++)
        {
            if (Math.Abs(score - Cuts[i]) < RangeMargin)
            {
                return ((CefrLevel)i, (CefrLevel)(i + 1));
            }
        }

        return null;
    }
}
