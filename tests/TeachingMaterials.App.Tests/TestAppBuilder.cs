using Avalonia;
using Avalonia.Headless;
using TeachingMaterials.App.Tests;

[assembly: AvaloniaTestApplication(typeof(TestAppBuilder))]

namespace TeachingMaterials.App.Tests;

/// <summary>The real App (styles) on the headless platform with Skia, so frames can be captured.</summary>
public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
    }
}
