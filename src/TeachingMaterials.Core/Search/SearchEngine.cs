using System.Runtime.CompilerServices;
using TeachingMaterials.Core.Analysis;
using TeachingMaterials.Core.Catalog;
using TeachingMaterials.Core.Model;

namespace TeachingMaterials.Core.Search;

/// <summary>A value of a filter with the number of documents it would give (with the other filters applied).</summary>
public sealed record FacetValue<T>(T Value, int Count);

public sealed record SearchHit(CatalogEntry Entry, double Score);

public sealed record SearchResult
{
    public IReadOnlyList<SearchHit> Hits { get; init; } = [];

    public IReadOnlyList<FacetValue<CefrLevel?>> Levels { get; init; } = [];

    public IReadOnlyList<FacetValue<MaterialType>> Types { get; init; } = [];

    public IReadOnlyList<FacetValue<string>> Topics { get; init; } = [];

    public IReadOnlyList<FacetValue<string>> Languages { get; init; } = [];

    public IReadOnlyList<FacetValue<FileKind>> Kinds { get; init; } = [];

    public IReadOnlyList<FacetValue<string>> Tags { get; init; } = [];

    public IReadOnlyList<FacetValue<string>> Exercises { get; init; } = [];

    /// <summary>Favourites among the results of the other filters.</summary>
    public int Favorites { get; init; }

    public IReadOnlyList<FacetValue<EntryStatus>> Statuses { get; init; } = [];

    /// <summary>Top-level folders ("" for files directly in the root).</summary>
    public IReadOnlyList<FacetValue<string>> Folders { get; init; } = [];
}

/// <summary>
/// Searches a catalog: full text over names, folders, analysis, tags, notes and the document text, with faceted
/// filters. Folded (lower case, no accents) copies of the texts are cached per entry and analysis.
/// </summary>
public sealed class SearchEngine
{
    private readonly ConditionalWeakTable<CatalogEntry, Folded> _cache = [];

    /// <summary>Searches <paramref name="catalog"/>; <paramref name="relations"/> are needed for <see cref="SearchFilter.Cleanup"/> (built when null).</summary>
    public SearchResult Search(MaterialCatalog catalog, SearchFilter filter, SortOrder sort = SortOrder.Relevance, CatalogRelations? relations = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(filter);
        var query = ParsedQuery.Parse(filter.Text);
        var combined = Combine(filter, query.Inline);
        if (combined.Cleanup != CleanupFilter.None)
        {
            relations ??= CatalogRelations.Build(catalog);
        }

        combined.Relations = relations;

        // 1. Text (and extension) match, with a score.
        var scored = new List<SearchHit>();
        foreach (var entry in catalog.Entries)
        {
            if (query.Extensions.Count > 0 && !query.Extensions.Contains(Path.GetExtension(entry.RelativePath)))
            {
                continue;
            }

            var score = TextScore(entry, query);
            if (score is { } s)
            {
                scored.Add(new SearchHit(entry, s));
            }
        }

        // 2. Filters; facet counts use all filters except their own dimension.
        var hits = scored.Where(h => Passes(h.Entry, combined, null)).ToList();
        Sort(hits, sort, query.HasText);
        return new SearchResult
        {
            Hits = hits,
            Levels = CountLevels(scored, combined),
            Types = Count(scored, combined, Dimension.Type, e => e.EffectiveTypes),
            Topics = Count<string>(scored, combined, Dimension.Topic, e => (IEnumerable<string>?)e.Analysis?.Topics ?? []),
            Languages = Count<string>(scored, combined, Dimension.Language, e => [e.Analysis?.Language ?? SearchFilter.Unknown]),
            Kinds = Count<FileKind>(scored, combined, Dimension.Kind, e => [e.Kind]),
            Tags = Count(scored, combined, Dimension.Tag, e => e.Edits.Tags, StringComparer.OrdinalIgnoreCase),
            Statuses = Count<EntryStatus>(scored, combined, Dimension.Status, e => [e.Status]),
            Folders = Count<string>(scored, combined, Dimension.Folder, e => [TopFolder(e)], StringComparer.OrdinalIgnoreCase),
            Exercises = Count<string>(scored, combined, Dimension.Exercise, e => (IEnumerable<string>?)e.Analysis?.Exercises ?? []),
            Favorites = scored.Count(h => h.Entry.Edits.Favorite && Passes(h.Entry, combined, Dimension.Favorite)),
        };
    }

    private enum Dimension
    {
        Level,
        Type,
        Topic,
        Language,
        Kind,
        Tag,
        Status,
        Folder,
        Exercise,
        Favorite,
    }

    /// <summary>The first folder of the entry's path, or "" for a file in the root.</summary>
    public static string TopFolder(CatalogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var slash = entry.RelativePath.IndexOf('/', StringComparison.Ordinal);
        return slash < 0 ? "" : entry.RelativePath[..slash];
    }

    private static SearchFilter Combine(SearchFilter panel, SearchFilter inline)
    {
        var combined = panel.Clone();
        // Typed filters narrow the panel's: when both set a dimension, the typed values replace the panel's.
        if (inline.Levels.Count > 0 || inline.UnknownLevel)
        {
            combined.Levels = [.. inline.Levels];
            combined.UnknownLevel = inline.UnknownLevel;
        }

        if (inline.Types.Count > 0)
        {
            combined.Types = [.. inline.Types];
        }

        if (inline.Topics.Count > 0)
        {
            combined.Topics = [.. inline.Topics];
        }

        if (inline.Languages.Count > 0)
        {
            combined.Languages = [.. inline.Languages];
        }

        if (inline.Tags.Count > 0)
        {
            combined.Tags = new HashSet<string>(inline.Tags, StringComparer.OrdinalIgnoreCase);
        }

        if (!string.IsNullOrEmpty(inline.Folder))
        {
            combined.Folder = inline.Folder;
        }

        return combined;
    }

    private static bool Passes(CatalogEntry e, SearchFilter f, Dimension? skip)
    {
        if (skip != Dimension.Favorite && f.FavoritesOnly && !e.Edits.Favorite)
        {
            return false;
        }

        if (skip != Dimension.Exercise && f.Exercises.Count > 0 && !(e.Analysis?.Exercises ?? []).Any(f.Exercises.Contains))
        {
            return false;
        }

        if (f.Cleanup == CleanupFilter.Copies && f.Relations?.HasCopies(e) != true)
        {
            return false;
        }

        if (f.Cleanup == CleanupFilter.Versions && f.Relations?.HasVersions(e) != true)
        {
            return false;
        }

        if (skip != Dimension.Level && (f.Levels.Count > 0 || f.UnknownLevel))
        {
            var ok = e.EffectiveLevel is null ? f.UnknownLevel : f.Levels.Any(e.CoversLevel);
            if (!ok)
            {
                return false;
            }
        }

        if (skip != Dimension.Type && f.Types.Count > 0 && !e.EffectiveTypes.Any(f.Types.Contains))
        {
            return false;
        }

        if (skip != Dimension.Topic && f.Topics.Count > 0 && !(e.Analysis?.Topics ?? []).Any(f.Topics.Contains))
        {
            return false;
        }

        if (skip != Dimension.Language && f.Languages.Count > 0 && !f.Languages.Contains(e.Analysis?.Language ?? SearchFilter.Unknown)
            && !(e.Analysis?.OtherLanguages ?? []).Any(f.Languages.Contains))
        {
            return false;
        }

        if (skip != Dimension.Kind && f.Kinds.Count > 0 && !f.Kinds.Contains(e.Kind))
        {
            return false;
        }

        if (skip != Dimension.Tag && f.Tags.Count > 0 && !e.Edits.Tags.Any(f.Tags.Contains))
        {
            return false;
        }

        if (skip != Dimension.Status && f.Statuses.Count > 0 && !f.Statuses.Contains(e.Status))
        {
            return false;
        }

        if (skip != Dimension.Folder && f.Folder is not null)
        {
            var folder = e.Folder;
            if (!(string.Equals(folder, f.Folder, StringComparison.OrdinalIgnoreCase)
                  || folder.StartsWith(f.Folder + "/", StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }
        }

        return true;
    }

    private static List<FacetValue<CefrLevel?>> CountLevels(List<SearchHit> scored, SearchFilter filter)
    {
        var counts = new int[7];
        foreach (var hit in scored)
        {
            if (!Passes(hit.Entry, filter, Dimension.Level))
            {
                continue;
            }

            if (hit.Entry.EffectiveLevel is null)
            {
                counts[6]++;
                continue;
            }

            foreach (var level in CefrLevels.All)
            {
                if (hit.Entry.CoversLevel(level))
                {
                    counts[(int)level]++;
                }
            }
        }

        var result = CefrLevels.All.Select(l => new FacetValue<CefrLevel?>(l, counts[(int)l])).ToList();
        result.Add(new FacetValue<CefrLevel?>(null, counts[6]));
        return result;
    }

    private static List<FacetValue<T>> Count<T>(List<SearchHit> scored, SearchFilter filter, Dimension dimension, Func<CatalogEntry, IEnumerable<T>> values,
        IEqualityComparer<T>? comparer = null)
        where T : notnull
    {
        var counts = new Dictionary<T, int>(comparer);
        foreach (var hit in scored)
        {
            if (!Passes(hit.Entry, filter, dimension))
            {
                continue;
            }

            foreach (var value in values(hit.Entry).Distinct(comparer))
            {
                counts[value] = counts.GetValueOrDefault(value) + 1;
            }
        }

        return [.. counts.OrderByDescending(kv => kv.Value).Select(kv => new FacetValue<T>(kv.Key, kv.Value))];
    }

    private static void Sort(List<SearchHit> hits, SortOrder sort, bool hasText)
    {
        Comparison<SearchHit> byName = (a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.Entry.FileName, b.Entry.FileName);
        Comparison<SearchHit> comparison = sort switch
        {
            SortOrder.Relevance when hasText => (a, b) => b.Score.CompareTo(a.Score) is var c && c != 0 ? c : byName(a, b),
            SortOrder.Rating => (a, b) => RatingKey(b.Entry).CompareTo(RatingKey(a.Entry)) is var c && c != 0 ? c : byName(a, b),
            SortOrder.Level => (a, b) => LevelKey(a.Entry).CompareTo(LevelKey(b.Entry)) is var c && c != 0 ? c : byName(a, b),
            SortOrder.Modified => (a, b) => b.Entry.LastWriteUtc.CompareTo(a.Entry.LastWriteUtc),
            SortOrder.Folder => (a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.Entry.RelativePath, b.Entry.RelativePath),
            _ => byName,
        };
        hits.Sort(comparison);
    }

    private static int RatingKey(CatalogEntry e)
    {
        return (e.Edits.Rating * 2) + (e.Edits.Favorite ? 1 : 0);
    }

    private static int LevelKey(CatalogEntry e)
    {
        return e.EffectiveLevel is { } l ? ((int)l * 10) + (int)(e.EffectiveLevelMax ?? l) : 100;
    }

    // ---- Text matching ----------------------------------------------------------------------------------------

    /// <summary>Null when the entry does not match the text; otherwise a relevance score.</summary>
    private double? TextScore(CatalogEntry entry, ParsedQuery query)
    {
        if (!query.HasText && query.Excluded.Count == 0)
        {
            return 0;
        }

        var f = _cache.GetValue(entry, e => new Folded(e));
        if (!f.IsCurrent(entry))
        {
            f = new Folded(entry);
            _cache.AddOrUpdate(entry, f);
        }

        foreach (var excluded in query.Excluded)
        {
            if (WordStarts(f.Name, excluded) > 0 || WordStarts(f.Meta, excluded) > 0 || WordStarts(f.Text, excluded) > 0)
            {
                return null;
            }
        }

        var score = 0.0;
        foreach (var term in query.Terms)
        {
            var name = WordStarts(f.Name, term);
            var meta = WordStarts(f.Meta, term);
            var text = WordStarts(f.Text, term, 50);
            if (name + meta + text == 0)
            {
                return null;
            }

            score += (name * 8) + (meta * 4) + (Math.Log2(1 + text) * 2);
        }

        foreach (var phrase in query.Phrases)
        {
            var name = Occurrences(f.Name, phrase);
            var meta = Occurrences(f.Meta, phrase);
            var text = Occurrences(f.Text, phrase, 50);
            if (name + meta + text == 0)
            {
                return null;
            }

            score += (name * 10) + (meta * 5) + (Math.Log2(1 + text) * 3);
        }

        return score;
    }

    /// <summary>How often <paramref name="term"/> occurs at the start of a word in <paramref name="text"/>.</summary>
    internal static int WordStarts(string text, string term, int max = int.MaxValue)
    {
        var count = 0;
        var index = 0;
        while (count < max && (index = text.IndexOf(term, index, StringComparison.Ordinal)) >= 0)
        {
            if (index == 0 || !char.IsLetterOrDigit(text[index - 1]))
            {
                count++;
            }

            index += term.Length;
        }

        return count;
    }

    private static int Occurrences(string text, string phrase, int max = int.MaxValue)
    {
        var count = 0;
        var index = 0;
        while (count < max && (index = text.IndexOf(phrase, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += phrase.Length;
        }

        return count;
    }

    /// <summary>Folded texts of an entry, rebuilt when its analysis or edits change.</summary>
    private sealed class Folded
    {
        public Folded(CatalogEntry entry)
        {
            Stamp = StampOf(entry);
            Name = Tokenizer.Fold(entry.RelativePath.Replace('_', ' ').Replace('-', ' '));
            var meta = new List<string>();
            if (entry.Analysis is { } a)
            {
                meta.Add(a.Title ?? "");
                meta.AddRange(a.Keywords);
                foreach (var id in a.Topics)
                {
                    if (Analysis.Topics.ById(id) is { } topic)
                    {
                        meta.Add(topic.English);
                        meta.Add(topic.Czech);
                    }
                }
            }

            foreach (var id in entry.Analysis?.Exercises ?? [])
            {
                if (ExerciseFormats.ById(id) is { } format)
                {
                    meta.Add(format.English);
                    meta.Add(format.Czech);
                }
            }

            meta.Add(entry.Analysis?.ExamPart ?? "");
            foreach (var type in entry.EffectiveTypes)
            {
                meta.Add(Labels.Of(type, false));
                meta.Add(Labels.Of(type, true));
            }

            meta.AddRange(entry.Edits.Tags);
            meta.Add(entry.Edits.Note ?? "");
            Meta = Tokenizer.Fold(string.Join(" | ", meta));
            Text = Tokenizer.Fold(entry.Text ?? "");
        }

        public string Name { get; }

        public string Meta { get; }

        public string Text { get; }

        private string Stamp { get; }

        public bool IsCurrent(CatalogEntry entry)
        {
            return Stamp == StampOf(entry);
        }

        private static string StampOf(CatalogEntry e)
        {
            return $"{e.RelativePath}|{e.AnalyzedUtc?.Ticks}|{string.Join(',', e.Edits.Tags)}|{e.Edits.Note}|{(e.Edits.Types is { } t ? string.Join(',', t) : "-")}";
        }
    }
}
