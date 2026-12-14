using TeachingMaterials.Core.Localization;

namespace TeachingMaterials.Core.Settings;

public enum AppTheme
{
    System,
    Light,
    Dark,

    /// <summary>Muted mid-grey, the same palette as PhotoTools' Lightroom theme.</summary>
    Grey,
}

/// <summary>A search the user saved by name: the text and the filter panel's state.</summary>
public sealed class SavedSearch
{
    public string Name { get; set; } = "";

    public string Text { get; set; } = "";

    public List<string> Levels { get; set; } = [];

    public bool UnknownLevel { get; set; }

    public List<string> Types { get; set; } = [];

    public List<string> Topics { get; set; } = [];

    public List<string> Languages { get; set; } = [];

    public List<string> Kinds { get; set; } = [];

    public List<string> Tags { get; set; } = [];

    public List<string> Exercises { get; set; } = [];

    public bool FavoritesOnly { get; set; }
}

public sealed class AppSettings
{
    public AppLanguage Language { get; set; } = AppLanguage.System;

    public AppTheme Theme { get; set; } = AppTheme.System;

    /// <summary>The folder whose catalog is open. Stays selected until the user picks another one.</summary>
    public string? CatalogRoot { get; set; }

    /// <summary>Also catalog pictures, audio and video (by name and folder).</summary>
    public bool IncludeMedia { get; set; } = true;

    /// <summary>Check the folder by itself: when files change and every few minutes.</summary>
    public bool AutoCheck { get; set; } = true;

    public List<SavedSearch> SavedSearches { get; set; } = [];

    /// <summary>Sections of the detail panel the user closed ("level", "edit", "file", "why").</summary>
    public List<string> CollapsedSections { get; set; } = ["why"];

    /// <summary>Folders used before, newest first, for quick switching.</summary>
    public List<string> RecentRoots { get; set; } = [];
}
