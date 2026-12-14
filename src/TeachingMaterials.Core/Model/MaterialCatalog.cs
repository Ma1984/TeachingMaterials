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

    /// <summary>"Everything in this folder is B1": levels set for whole folders.</summary>
    public List<FolderRule> FolderRules { get; set; } = [];

    /// <summary>Folders whose rule suggestion the user declined.</summary>
    public List<string> DeclinedRuleFolders { get; set; } = [];

    /// <summary>The materials picked for the next lesson (entry ids, in the order added).</summary>
    public List<string> Basket { get; set; } = [];

    /// <summary>Named, saved selections of materials ("7.A – 15 January").</summary>
    public List<LessonSet> LessonSets { get; set; } = [];

    /// <summary>The full path of an entry on this machine.</summary>
    public string FullPath(CatalogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return Path.Combine(RootPath, entry.RelativePath.Replace('/', Path.DirectorySeparatorChar));
    }
}

/// <summary>A level for every file in a folder and below it, unless set by hand on the file.</summary>
public sealed class FolderRule
{
    /// <summary>Relative folder ('/' separators, "" for the root).</summary>
    public string Folder { get; set; } = "";

    public CefrLevel Level { get; set; }

    public CefrLevel? LevelMax { get; set; }
}

/// <summary>A saved selection of materials, e.g. for one lesson.</summary>
public sealed class LessonSet
{
    public string Name { get; set; } = "";

    public DateTime CreatedUtc { get; set; }

    public List<string> EntryIds { get; set; } = [];
}
