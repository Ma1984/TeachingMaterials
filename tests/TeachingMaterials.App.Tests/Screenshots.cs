using Avalonia.Controls;
using Avalonia.Headless;

namespace TeachingMaterials.App.Tests;

/// <summary>Saves a frame of a window to the folder in TM_SCREENSHOTS (for review), when it is set.</summary>
internal static class Screenshots
{
    public static void Save(Window window, string name)
    {
        var folder = Environment.GetEnvironmentVariable("TM_SCREENSHOTS");
        if (string.IsNullOrWhiteSpace(folder))
        {
            return;
        }

        Directory.CreateDirectory(folder);
        using var stream = File.Create(Path.Combine(folder, name));
#pragma warning disable CS0618 // PNG with default options is all a review screenshot needs.
        window.CaptureRenderedFrame()?.Save(stream);
#pragma warning restore CS0618
    }
}
