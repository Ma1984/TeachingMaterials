using TeachingMaterials.Core.Model;

namespace TeachingMaterials.Core.Catalog;

/// <summary>A proposal to set a level for a whole folder, learned from the levels the user set by hand in it.</summary>
public sealed record RuleSuggestion(string Folder, CefrLevel Level, CefrLevel? LevelMax, int Corrected, int WouldChange);

/// <summary>
/// Levels for whole folders: "everything in English/Year 7 is A2". A level set by hand on a file wins over the rule;
/// the nearest rule (the deepest folder) wins over rules further up.
/// </summary>
public static class FolderRules
{
    /// <summary>Corrections needed in one folder before a rule is suggested.</summary>
    public const int MinCorrections = 2;

    /// <summary>Sets <see cref="CatalogEntry.RuleLevel"/> of every entry from the catalog's rules.</summary>
    public static void Apply(MaterialCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        var rules = catalog.FolderRules.OrderByDescending(r => r.Folder.Length).ToList();
        foreach (var entry in catalog.Entries)
        {
            var rule = rules.FirstOrDefault(r => Contains(r.Folder, entry.Folder));
            entry.RuleLevel = rule?.Level;
            entry.RuleLevelMax = rule?.LevelMax;
            entry.RuleFolder = rule?.Folder;
        }
    }

    /// <summary>Adds or replaces the rule of <paramref name="folder"/> and applies the rules.</summary>
    public static void Set(MaterialCatalog catalog, string folder, CefrLevel level, CefrLevel? levelMax)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        catalog.FolderRules.RemoveAll(r => Same(r.Folder, folder));
        catalog.FolderRules.Add(new FolderRule { Folder = folder, Level = level, LevelMax = levelMax is { } max && max > level ? max : null });
        catalog.DeclinedRuleFolders.RemoveAll(f => Same(f, folder));
        Apply(catalog);
    }

    public static void Remove(MaterialCatalog catalog, string folder)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        catalog.FolderRules.RemoveAll(r => Same(r.Folder, folder));
        Apply(catalog);
    }

    public static void Decline(MaterialCatalog catalog, string folder)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        if (!catalog.DeclinedRuleFolders.Any(f => Same(f, folder)))
        {
            catalog.DeclinedRuleFolders.Add(folder);
        }
    }

    /// <summary>The number of files a rule for <paramref name="folder"/> covers.</summary>
    public static int CountIn(MaterialCatalog catalog, string folder)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        return catalog.Entries.Count(e => e.Status != EntryStatus.Missing && Contains(folder, e.Folder));
    }

    /// <summary>
    /// After the user set the level of <paramref name="edited"/> by hand: when at least <see cref="MinCorrections"/>
    /// files of its folder got the same level by hand, none a different one, and other files of the folder would change,
    /// proposes that level for the whole folder. Null when there is nothing to propose.
    /// </summary>
    public static RuleSuggestion? Suggest(MaterialCatalog catalog, CatalogEntry edited)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(edited);
        if (edited.Edits.Level is not { } level)
        {
            return null;
        }

        var folder = edited.Folder;
        if (catalog.FolderRules.Any(r => Same(r.Folder, folder)) || catalog.DeclinedRuleFolders.Any(f => Same(f, folder)))
        {
            return null;
        }

        var inFolder = catalog.Entries.Where(e => e.Status != EntryStatus.Missing && Same(e.Folder, folder)).ToList();
        var manual = inFolder.Where(e => e.Edits.Level is not null).ToList();
        if (manual.Count < MinCorrections || manual.Any(e => e.Edits.Level != level || e.Edits.LevelMax != edited.Edits.LevelMax))
        {
            return null;
        }

        var wouldChange = inFolder.Count(e => e.Edits.Level is null && (e.EffectiveLevel != level || e.EffectiveLevelMax != edited.Edits.LevelMax));
        return wouldChange == 0 ? null : new RuleSuggestion(folder, level, edited.Edits.LevelMax, manual.Count, wouldChange);
    }

    /// <summary>True when <paramref name="folder"/> is <paramref name="ruleFolder"/> or below it.</summary>
    public static bool Contains(string ruleFolder, string folder)
    {
        ArgumentNullException.ThrowIfNull(ruleFolder);
        ArgumentNullException.ThrowIfNull(folder);
        return ruleFolder.Length == 0 || Same(ruleFolder, folder) || folder.StartsWith(ruleFolder + "/", StringComparison.OrdinalIgnoreCase);
    }

    private static bool Same(string a, string b)
    {
        return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }
}
