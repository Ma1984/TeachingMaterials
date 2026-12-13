using System.ComponentModel;
using System.Diagnostics;

namespace TeachingMaterials.Core.Platform;

/// <summary>Opens a file with the system's default application (a video in the default player).</summary>
public static class SystemOpener
{
    /// <summary>The process start info for opening <paramref name="path"/>; separate so it can be tested.</summary>
    public static ProcessStartInfo StartInfo(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (OperatingSystem.IsWindows())
        {
            return new ProcessStartInfo(path) { UseShellExecute = true };
        }

        var info = new ProcessStartInfo(OperatingSystem.IsMacOS() ? "open" : "xdg-open") { UseShellExecute = false };
        info.ArgumentList.Add(path);
        return info;
    }

    /// <summary>Opens the file. Returns an error message, or null on success.</summary>
    public static string? Open(string path)
    {
        try
        {
            using var process = Process.Start(StartInfo(path));
            return null;
        }
        catch (Win32Exception ex) { return ex.Message; }
        catch (InvalidOperationException ex) { return ex.Message; }
    }

    /// <summary>Shows the file in the file manager (selected on Windows; the folder elsewhere). Returns an error message or null.</summary>
    public static string? ShowInFolder(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        try
        {
            if (OperatingSystem.IsWindows())
            {
                var info = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
                info.ArgumentList.Add($"/select,{path}");
                using var process = Process.Start(info);
                return null;
            }

            var folder = File.Exists(path) ? Path.GetDirectoryName(path)! : path;
            using var opened = Process.Start(StartInfo(folder));
            return null;
        }
        catch (Win32Exception ex) { return ex.Message; }
        catch (InvalidOperationException ex) { return ex.Message; }
    }

    /// <summary>Opens a web address in the default browser.</summary>
    public static string? OpenUrl(Uri url)
    {
        ArgumentNullException.ThrowIfNull(url);
        if (url.Scheme != Uri.UriSchemeHttps && url.Scheme != Uri.UriSchemeHttp)
        {
            return "Unsupported address";
        }

        return Open(url.AbsoluteUri);
    }
}
