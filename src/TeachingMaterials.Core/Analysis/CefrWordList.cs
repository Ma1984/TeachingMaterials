using System.Reflection;
using TeachingMaterials.Core.Model;

namespace TeachingMaterials.Core.Analysis;

/// <summary>
/// English words with their CEFR level: the CEFR-J Vocabulary Profile 1.5 (A1–B2) and the Octanove Vocabulary
/// Profile 1.0 (C1–C2), embedded as resources. A word listed at several levels (different parts of speech) gets
/// the lowest one.
/// </summary>
public sealed class CefrWordList
{
    private static readonly Lazy<CefrWordList> Shared = new(Load);

    private readonly Dictionary<string, CefrLevel> _levels;

    private CefrWordList(Dictionary<string, CefrLevel> levels)
    {
        _levels = levels;
    }

    public static CefrWordList English => Shared.Value;

    public int Count => _levels.Count;

    /// <summary>The level of a lower-case word form, trying the base forms from <see cref="EnglishLemmatizer"/>.</summary>
    public CefrLevel? LevelOf(string word)
    {
        ArgumentNullException.ThrowIfNull(word);
        // The lowest of the form itself and its base forms ("running" is listed as an A2 noun, "run" is A1).
        CefrLevel? best = _levels.TryGetValue(word, out var level) ? level : null;
        if (best == CefrLevel.A1)
        {
            return best;
        }

        foreach (var candidate in EnglishLemmatizer.Candidates(word))
        {
            if (_levels.TryGetValue(candidate, out var l) && (best is null || l < best))
            {
                best = l;
            }
        }

        return best;
    }

    public bool Contains(string word)
    {
        return LevelOf(word) is not null;
    }

    private static CefrWordList Load()
    {
        var levels = new Dictionary<string, CefrLevel>(StringComparer.Ordinal);
        var assembly = typeof(CefrWordList).Assembly;
        foreach (var name in new[] { "TeachingMaterials.Data.cefrj-vocabulary-profile-1.5.csv", "TeachingMaterials.Data.octanove-vocabulary-profile-c1c2-1.0.csv" })
        {
            using var stream = assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException($"Missing resource {name}");
            using var reader = new StreamReader(stream);
            _ = reader.ReadLine(); // header: headword,pos,CEFR,…
            while (reader.ReadLine() is { } line)
            {
                var fields = SplitCsv(line);
                if (fields.Count < 3 || !CefrLevels.TryParse(fields[2], out var level))
                {
                    continue;
                }

                // "a.m./A.M./am/AM", "colour/color": every variant counts. Phrases ("a lot of") are skipped.
                foreach (var variant in fields[0].Split('/'))
                {
                    var word = variant.Trim().ToLowerInvariant();
                    if (word.Length == 0 || word.Contains(' ', StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (!levels.TryGetValue(word, out var existing) || level < existing)
                    {
                        levels[word] = level;
                    }
                }
            }
        }

        return new CefrWordList(levels);
    }

    internal static List<string> SplitCsv(string line)
    {
        var fields = new List<string>();
        var current = new System.Text.StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"')
                {
                    current.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    quoted = false;
                }
                else
                {
                    current.Append(c);
                }
            }
            else if (c == '"')
            {
                quoted = true;
            }
            else if (c == ',')
            {
                fields.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }

        fields.Add(current.ToString());
        return fields;
    }

    internal static Assembly ResourceAssembly => typeof(CefrWordList).Assembly;
}
