using System.Text;
using TeachingMaterials.Core.Analysis;
using TeachingMaterials.Core.Model;

namespace TeachingMaterials.Core.Search;

/// <summary>
/// The free-text part of a search. Words must all appear (anywhere: name, folder, topics, tags, text);
/// "quoted phrases" must appear as written; -word excludes. Filters can be typed too:
/// level:a2, level:a2-b1, type:game, topic:food, lang:en, tag:favourite, ext:pdf, folder:Grammar.
/// Accents and case are ignored ("pisemka" finds "Písemka").
/// </summary>
public sealed class ParsedQuery
{
    public List<string> Terms { get; } = [];

    public List<string> Phrases { get; } = [];

    public List<string> Excluded { get; } = [];

    /// <summary>Filters typed into the search box; combined with the filter panel.</summary>
    public SearchFilter Inline { get; } = new();

    public HashSet<string> Extensions { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool HasText => Terms.Count > 0 || Phrases.Count > 0;

    public static ParsedQuery Parse(string? text)
    {
        var query = new ParsedQuery();
        if (string.IsNullOrWhiteSpace(text))
        {
            return query;
        }

        foreach (var (token, quoted) in Split(text))
        {
            if (quoted)
            {
                var phrase = Tokenizer.Fold(token).Trim();
                if (phrase.Length > 0)
                {
                    query.Phrases.Add(phrase);
                }

                continue;
            }

            var colon = token.IndexOf(':', StringComparison.Ordinal);
            if (colon > 0 && colon < token.Length - 1 && query.TryFilter(token[..colon].ToLowerInvariant(), token[(colon + 1)..]))
            {
                continue;
            }

            if (token.StartsWith('-') && token.Length > 1)
            {
                query.Excluded.Add(Stem(Tokenizer.Fold(token[1..])));
                continue;
            }

            var folded = Tokenizer.Fold(token).Trim();
            // Punctuation-only tokens are ignored.
            if (folded.Any(char.IsLetterOrDigit))
            {
                query.Terms.Add(Stem(folded.Trim('.', ',', ';', '!', '?')));
            }
        }

        return query;
    }

    /// <summary>Simple English plural stripping, so "games" also finds "game" (terms match word starts).</summary>
    internal static string Stem(string term)
    {
        if (term.Length >= 5 && term.EndsWith("ies", StringComparison.Ordinal))
        {
            return term[..^3];
        }

        if (term.Length >= 5 && (term.EndsWith("ches", StringComparison.Ordinal) || term.EndsWith("shes", StringComparison.Ordinal)
                                 || term.EndsWith("sses", StringComparison.Ordinal) || term.EndsWith("xes", StringComparison.Ordinal)))
        {
            return term[..^2];
        }

        if (term.Length >= 4 && term.EndsWith('s') && !term.EndsWith("ss", StringComparison.Ordinal) && !term.EndsWith("us", StringComparison.Ordinal))
        {
            return term[..^1];
        }

        return term;
    }

    private bool TryFilter(string key, string value)
    {
        var folded = Tokenizer.Fold(value);
        switch (key)
        {
            case "level" or "uroven" or "lvl" or "cefr":
                foreach (var part in folded.Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    var range = part.Split('-', '–');
                    if (range.Length == 2 && CefrLevels.TryParse(range[0], out var low) && CefrLevels.TryParse(range[1], out var high))
                    {
                        for (var l = low; l <= high; l++)
                        {
                            Inline.Levels.Add(l);
                        }
                    }
                    else if (CefrLevels.TryParse(part, out var level))
                    {
                        Inline.Levels.Add(level);
                    }
                    else if (part is "?" or "none" or "unknown")
                    {
                        Inline.UnknownLevel = true;
                    }
                }

                return true;
            case "type" or "typ":
                foreach (var part in folded.Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    foreach (var type in Enum.GetValues<MaterialType>())
                    {
                        if (Matches(type.ToString(), part) || Matches(Labels.Of(type, false), part) || Matches(Labels.Of(type, true), part))
                        {
                            Inline.Types.Add(type);
                        }
                    }
                }

                return true;
            case "topic" or "tema":
                foreach (var part in folded.Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    foreach (var topic in Topics.All.Where(t => Matches(t.Id, part) || Matches(t.English, part) || Matches(t.Czech, part)))
                    {
                        Inline.Topics.Add(topic.Id);
                    }
                }

                return true;
            case "lang" or "language" or "jazyk":
                foreach (var part in folded.Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    Inline.Languages.Add(part.Length == 2 ? part : LanguageCode(part));
                }

                return true;
            case "tag" or "stitek":
                Inline.Tags.Add(value.Trim());
                return true;
            case "ext" or "format":
                foreach (var part in folded.Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    Extensions.Add(part.StartsWith('.') ? part : "." + part);
                }

                return true;
            case "folder" or "slozka":
                Inline.Folder = value.Trim().Replace('\\', '/').Trim('/');
                return true;
            default:
                return false;
        }
    }

    private static bool Matches(string label, string part)
    {
        return Tokenizer.Fold(label).Replace(" ", "", StringComparison.Ordinal).StartsWith(part.Replace(" ", "", StringComparison.Ordinal), StringComparison.Ordinal);
    }

    private static string LanguageCode(string name)
    {
        foreach (var code in new[] { "en", "cs", "sk", "de", "fr", "es", "it", "pl" })
        {
            if (Matches(Labels.Language(code, false), name) || Matches(Labels.Language(code, true), name))
            {
                return code;
            }
        }

        return name;
    }

    /// <summary>Splits at spaces, keeping "quoted phrases" and key:"quoted values" together.</summary>
    private static IEnumerable<(string Token, bool Quoted)> Split(string text)
    {
        var current = new StringBuilder();
        var quoted = false;
        var filterValue = false;
        foreach (var c in text)
        {
            if (c == '"')
            {
                if (quoted)
                {
                    yield return (current.ToString(), !filterValue);
                    current.Clear();
                    filterValue = false;
                }
                else if (current.Length > 0 && current[^1] == ':')
                {
                    // folder:"My materials" – the quotes belong to the filter's value.
                    filterValue = true;
                }
                else if (current.Length > 0)
                {
                    yield return (current.ToString(), false);
                    current.Clear();
                }

                quoted = !quoted;
            }
            else if (char.IsWhiteSpace(c) && !quoted)
            {
                if (current.Length > 0)
                {
                    yield return (current.ToString(), false);
                    current.Clear();
                }
            }
            else
            {
                current.Append(c);
            }
        }

        if (current.Length > 0)
        {
            yield return (current.ToString(), quoted && !filterValue);
        }
    }
}
