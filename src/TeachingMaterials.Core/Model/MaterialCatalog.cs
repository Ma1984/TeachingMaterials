namespace TeachingMaterials.Core.Model;

/// <summary>The catalog of one root folder: every cataloged file with its analysis and the user's edits.</summary>
public sealed class MaterialCatalog
{
    public const int CurrentFormat = 1;

    public int Format { get; set; } = CurrentFormat;

    /// <summary>The absolute path of the folder this catalog describes.</summary>
    public string RootPath { get; set; } = "";

    public DateTime CreatedUtc { get; set; }

    public DateTime? SavedUtc { get; set; }

    /// <summary>When the folder was last fully checked against the disk.</summary>
    public DateTime? CheckedUtc { get; set; }

    public List<CatalogEntry> Entries { get; set; } = [];

    /// <summary>The full path of an entry on this machine.</summary>
    public string FullPath(CatalogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return Path.Combine(RootPath, entry.RelativePath.Replace('/', Path.DirectorySeparatorChar));
    }
}
