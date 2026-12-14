using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using TeachingMaterials.App.ViewModels;
using TeachingMaterials.App.Views;

namespace TeachingMaterials.App;

public sealed class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow();
            var viewModel = new MainWindowViewModel(ui: window);
            window.DataContext = viewModel;
            desktop.MainWindow = window;
            window.Opened += async (_, _) =>
            {
                await viewModel.StartAsync().ConfigureAwait(true);
                viewModel.EnableAutoCheck();
            };
            desktop.ShutdownRequested += (_, _) => viewModel.SaveNow();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
