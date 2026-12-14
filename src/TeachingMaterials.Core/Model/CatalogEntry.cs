namespace TeachingMaterials.Core.Model;

public enum EntryStatus
{
    /// <summary>The file exists and was analyzed (or cataloged by name only).</summary>
    Ok,

    /// <summary>The file was not found at the last check.</summary>
    Missing,

    /// <summary>The file exists but its text could not be read.</summary>
    Error,
}

public enum LevelOrigin
{
    Analysis,
    FolderRule,
    Manual,
}

/// <summary>Changes the user made by hand. Kept when the file is re-analyzed or moved.</summary>
public sealed class UserEdits
{
    public CefrLevel? Level { get; set; }

    public CefrLevel? LevelMax { get; set; }

    /// <summary>When not null, replaces the detected types.</summary>
    public List<MaterialType>? Types { get; set; }

    public List<string> Tags { get; set; } = [];

    public string? Note { get; set; }

    /// <summary>Marked as a favourite (the star in the list).</summary>
    public bool Favorite { get; set; }

    /// <summary>The user's rating, 1–5 stars, or 0 when not rated.</summary>
    public int Rating { get; set; }

    public bool IsEmpty => Level is null && LevelMax is null && Types is null && Tags.Count == 0 && string.IsNullOrWhiteSpace(Note) && !Favorite && Rating == 0;
}

/// <summary>One file of the catalog.</summary>
public sealed class CatalogEntry
{
    /// <summary>Stable id: stays the same when the file is renamed or moved (lesson sets refer to it).</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>Path relative to the catalog root, with '/' separators.</summary>
    public string RelativePath { get; set; } = "";

    public FileKind Kind { get; set; }

    public long Size { get; set; }

    public DateTime LastWriteUtc { get; set; }

    /// <summary>SHA-256 of the content (hex), used to tell real changes and moved files apart.</summary>
    public string? Hash { get; set; }

    public EntryStatus Status { get; set; }

    public string? Error { get; set; }

    public DateTime AddedUtc { get; set; }

    public DateTime? AnalyzedUtc { get; set; }

    public DateTime? MissingSinceUtc { get; set; }

    /// <summary>The web address of a native Google file (.gdoc, .gslides, .gsheet).</summary>
    public string? Url { get; set; }

    /// <summary>Title from the document properties, kept for re-analysis.</summary>
    public string? PropertyTitle { get; set; }

    /// <summary>Extracted text (shortened), kept so search and re-analysis need not read the file again.</summary>
    public string? Text { get; set; }

    public DocumentAnalysis? Analysis { get; set; }

    public UserEdits Edits { get; set; } = new();

    /// <summary>The level of the nearest folder rule (see <see cref="FolderRule"/>), or null.</summary>
    public CefrLevel? RuleLevel { get; set; }

    public CefrLevel? RuleLevelMax { get; set; }

    /// <summary>The folder of the rule that set <see cref="RuleLevel"/>.</summary>
    public string? RuleFolder { get; set; }

    public string FileName => RelativePath[(RelativePath.LastIndexOf('/') + 1)..];

    /// <summary>The folder part of <see cref="RelativePath"/> ("" for the root).</summary>
    public string Folder
    {
        get
        {
            var slash = RelativePath.LastIndexOf('/');
            return slash < 0 ? "" : RelativePath[..slash];
        }
    }

    /// <summary>The level to show and filter by: set by hand, else by a folder rule, else from the analysis.</summary>
    public CefrLevel? EffectiveLevel => Edits.Level ?? RuleLevel ?? Analysis?.Level;

    public CefrLevel? EffectiveLevelMax => Edits.Level is not null ? Edits.LevelMax : RuleLevel is not null ? RuleLevelMax : Analysis?.LevelMax;

    /// <summary>Where <see cref="EffectiveLevel"/> comes from.</summary>
    public LevelOrigin LevelOrigin => Edits.Level is not null ? LevelOrigin.Manual : RuleLevel is not null ? LevelOrigin.FolderRule : LevelOrigin.Analysis;

    public IReadOnlyList<MaterialType> EffectiveTypes => Edits.Types ?? Analysis?.Types ?? [];

    /// <summary>True when the effective level range overlaps <paramref name="level"/>.</summary>
    public bool CoversLevel(CefrLevel level)
    {
        if (EffectiveLevel is not { } low)
        {
            return false;
        }

        var high = EffectiveLevelMax ?? low;
        return level >= low && level <= high;
    }
}
