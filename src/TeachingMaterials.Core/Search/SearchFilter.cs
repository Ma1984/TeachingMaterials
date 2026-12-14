using TeachingMaterials.Core.Model;

namespace TeachingMaterials.Core.Search;

/// <summary>
/// A search: free text plus filters. Values within one filter are alternatives (A2 or B1); different filters must
/// all match (A2 or B1, and a game).
/// </summary>
public sealed class SearchFilter
{
    /// <summary>Key used in <see cref="Languages"/> and facets for documents without a detected language.</summary>
    public const string Unknown = "?";

    public string Text { get; set; } = "";

    public HashSet<CefrLevel> Levels { get; set; } = [];

    /// <summary>Also (or only, when <see cref="Levels"/> is empty) documents without a level.</summary>
    public bool UnknownLevel { get; set; }

    public HashSet<MaterialType> Types { get; set; } = [];

    public HashSet<string> Topics { get; set; } = [];

    public HashSet<string> Languages { get; set; } = [];

    public HashSet<FileKind> Kinds { get; set; } = [];

    public HashSet<string> Tags { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public HashSet<EntryStatus> Statuses { get; set; } = [];

    /// <summary>Exercise format ids (gap-fill, matching…).</summary>
    public HashSet<string> Exercises { get; set; } = [];

    /// <summary>Only the user's favourites.</summary>
    public bool FavoritesOnly { get; set; }

    /// <summary>Only files with exact copies or with other versions (for tidying up).</summary>
    public CleanupFilter Cleanup { get; set; }

    /// <summary>The catalog's relations, set by the search engine for <see cref="Cleanup"/>.</summary>
    internal Catalog.CatalogRelations? Relations { get; set; }

    /// <summary>Only files in this folder (relative, '/' separators) or below it; "" means files directly in the root.</summary>
    public string? Folder { get; set; }

    public bool IsEmpty => string.IsNullOrWhiteSpace(Text) && Levels.Count == 0 && !UnknownLevel && Types.Count == 0 && Topics.Count == 0
                           && Languages.Count == 0 && Kinds.Count == 0 && Tags.Count == 0 && Statuses.Count == 0 && Folder is null
                           && Exercises.Count == 0 && !FavoritesOnly && Cleanup == CleanupFilter.None;

    public SearchFilter Clone()
    {
        return new SearchFilter
        {
            Text = Text,
            Levels = [.. Levels],
            UnknownLevel = UnknownLevel,
            Types = [.. Types],
            Topics = [.. Topics],
            Languages = [.. Languages],
            Kinds = [.. Kinds],
            Tags = new HashSet<string>(Tags, StringComparer.OrdinalIgnoreCase),
            Statuses = [.. Statuses],
            Folder = Folder,
            Exercises = [.. Exercises],
            FavoritesOnly = FavoritesOnly,
            Cleanup = Cleanup,
        };
    }
}

public enum CleanupFilter
{
    None,
    Copies,
    Versions,
}

public enum SortOrder
{
    Relevance,
    Rating,
    Name,
    Level,
    Modified,
    Folder,
}
