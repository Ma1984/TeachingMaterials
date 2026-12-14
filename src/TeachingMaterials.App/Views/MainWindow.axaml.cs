using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using TeachingMaterials.App.Services;
using TeachingMaterials.App.ViewModels;

namespace TeachingMaterials.App.Views;

public sealed partial class MainWindow : Window, IUiServices
{
    public MainWindow()
    {
        InitializeComponent();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.F && e.KeyModifiers.HasFlag(KeyModifiers.Control))
            {
                SearchBox.Focus();
                SearchBox.SelectAll();
                e.Handled = true;
            }
        };
    }

    private MainWindowViewModel? ViewModel => DataContext as MainWindowViewModel;

    public async Task<string?> PickFolderAsync(string? startFolder, string? title = null)
    {
        IStorageFolder? start = null;
        if (!string.IsNullOrWhiteSpace(startFolder) && Directory.Exists(startFolder))
        {
            start = await StorageProvider.TryGetFolderFromPathAsync(startFolder).ConfigureAwait(true);
        }

        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title ?? Localization.Loc.Instance["ChooseFolder"],
            AllowMultiple = false,
            SuggestedStartLocation = start,
        }).ConfigureAwait(true);
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    public async Task ShowSettingsAsync()
    {
        if (ViewModel is { } vm)
        {
            await new SettingsWindow { DataContext = new SettingsViewModel(vm) }.ShowDialog(this).ConfigureAwait(true);
        }
    }

    private void OnResultDoubleTapped(object? sender, TappedEventArgs e)
    {
        ViewModel?.OpenSelectedCommand.Execute(null);
    }

    private void OnResultKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            ViewModel?.OpenSelectedCommand.Execute(null);
            e.Handled = true;
        }
    }
}
