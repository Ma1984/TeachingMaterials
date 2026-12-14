using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TeachingMaterials.App.Localization;
using TeachingMaterials.Core.Localization;
using TeachingMaterials.Core.Settings;

namespace TeachingMaterials.App.ViewModels;

/// <summary>The settings window. Changes apply and save immediately.</summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly MainWindowViewModel _main;

    public SettingsViewModel(MainWindowViewModel main)
    {
        _main = main;
        Languages = [new(AppLanguage.System, "LanguageSystem"), new(AppLanguage.English, "LanguageEnglish"), new(AppLanguage.Czech, "LanguageCzech")];
        Themes = [new(AppTheme.System, "ThemeSystem"), new(AppTheme.Light, "ThemeLight"), new(AppTheme.Dark, "ThemeDark"), new(AppTheme.Grey, "ThemeGrey")];
        SelectedLanguage = Languages.First(l => l.Value == main.Settings.Language);
        SelectedTheme = Themes.First(t => t.Value == main.Settings.Theme);
        IncludeMedia = main.Settings.IncludeMedia;
        AutoCheck = main.Settings.AutoCheck;
    }

    [ObservableProperty]
    public partial bool AutoCheck { get; set; }

    partial void OnAutoCheckChanged(bool value)
    {
        _main.Settings.AutoCheck = value;
        _main.SaveSettings();
        _main.RestartWatcher();
    }

    public IReadOnlyList<LocalizedOption<AppLanguage>> Languages { get; }

    public IReadOnlyList<LocalizedOption<AppTheme>> Themes { get; }

    [ObservableProperty]
    public partial LocalizedOption<AppLanguage> SelectedLanguage { get; set; }

    [ObservableProperty]
    public partial LocalizedOption<AppTheme> SelectedTheme { get; set; }

    [ObservableProperty]
    public partial bool IncludeMedia { get; set; }

    [ObservableProperty]
    public partial string ActionResult { get; set; } = "";

    public string CatalogFile => _main.CatalogFilePath ?? "—";

    public bool HasCatalog => _main.Catalog is not null;

    partial void OnSelectedLanguageChanged(LocalizedOption<AppLanguage> value)
    {
        _main.Settings.Language = value.Value;
        _main.ApplyAppearance();
    }

    partial void OnSelectedThemeChanged(LocalizedOption<AppTheme> value)
    {
        _main.Settings.Theme = value.Value;
        _main.ApplyAppearance();
    }

    partial void OnIncludeMediaChanged(bool value)
    {
        _main.Settings.IncludeMedia = value;
        _main.SaveSettings();
    }

    [RelayCommand]
    private void Reanalyze()
    {
        _main.ReanalyzeAll();
        ActionResult = _main.StatusText;
    }

    [RelayCommand]
    private void RemoveMissing()
    {
        _main.RemoveMissingCommand.Execute(null);
        ActionResult = _main.StatusText;
    }
}
