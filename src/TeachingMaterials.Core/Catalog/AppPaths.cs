namespace TeachingMaterials.Core.Catalog;

/// <summary>
/// Where the app keeps its files: %APPDATA%\TeachingMaterials on Windows, ~/.config/TeachingMaterials on Linux
/// (also inside the Linux container of a Chromebook).
/// </summary>
public static class AppPaths
{
    public static string DataDirectory()
    {
        var baseDir = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create);
        if (string.IsNullOrEmpty(baseDir))
        {
            baseDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
        }

        return Path.Combine(baseDir, "TeachingMaterials");
    }

    /// <summary>Windows paths are case-insensitive, Linux paths are not.</summary>
    public static StringComparer PathComparer { get; } = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    /// <summary>The full path without a trailing separator (except for a drive or file system root).</summary>
    public static string NormalizeRoot(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var full = Path.GetFullPath(path);
        var root = Path.GetPathRoot(full);
        return full.Length > (root?.Length ?? 0) ? full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) : full;
    }
}
