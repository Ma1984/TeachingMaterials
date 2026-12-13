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

/// <summary>Changes the user made by hand. Kept when the file is re-analyzed or moved.</summary>
public sealed class UserEdits
{
    public CefrLevel? Level { get; set; }

    public CefrLevel? LevelMax { get; set; }

    /// <summary>When not null, replaces the detected types.</summary>
    public List<MaterialType>? Types { get; set; }

    public List<string> Tags { get; set; } = [];

    public string? Note { get; set; }

    public bool IsEmpty => Level is null && LevelMax is null && Types is null && Tags.Count == 0 && string.IsNullOrWhiteSpace(Note);
}

/// <summary>One file of the catalog.</summary>
public sealed class CatalogEntry
{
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

    public CefrLevel? EffectiveLevel => Edits.Level ?? Analysis?.Level;

    public CefrLevel? EffectiveLevelMax => Edits.Level is not null ? Edits.LevelMax : Analysis?.LevelMax;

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
