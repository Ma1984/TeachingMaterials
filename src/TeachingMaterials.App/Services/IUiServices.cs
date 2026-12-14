namespace TeachingMaterials.App.Services;

/// <summary>What the view models need from the window: dialogs. Replaced in tests.</summary>
public interface IUiServices
{
    /// <summary>Lets the user pick a folder; null when cancelled.</summary>
    Task<string?> PickFolderAsync(string? startFolder, string? title = null);

    Task ShowSettingsAsync();
}
