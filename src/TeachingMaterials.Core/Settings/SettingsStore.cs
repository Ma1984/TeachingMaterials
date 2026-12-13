using System.Text.Json;
using System.Text.Json.Serialization;
using TeachingMaterials.Core.Catalog;

namespace TeachingMaterials.Core.Settings;

/// <summary>Loads and saves <see cref="AppSettings"/> as settings.json in the app data folder.</summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public SettingsStore(string? filePath = null)
    {
        FilePath = filePath ?? Path.Combine(AppPaths.DataDirectory(), "settings.json");
    }

    public string FilePath { get; }

    /// <summary>Loads settings; returns defaults when the file is missing or unreadable.</summary>
    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return new AppSettings();
            }

            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), JsonOptions) ?? new AppSettings();
            settings.SavedSearches ??= [];
            settings.RecentRoots ??= [];
            return settings;
        }
        catch (IOException) { return new AppSettings(); }
        catch (UnauthorizedAccessException) { return new AppSettings(); }
        catch (JsonException) { return new AppSettings(); }
    }

    /// <summary>Saves atomically (write temp file, then replace).</summary>
    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var temp = FilePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(settings, JsonOptions));
        File.Move(temp, FilePath, overwrite: true);
    }
}
