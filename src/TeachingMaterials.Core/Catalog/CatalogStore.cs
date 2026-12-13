using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using TeachingMaterials.Core.Model;

namespace TeachingMaterials.Core.Catalog;

/// <summary>
/// Saves one catalog per root folder as gzip-compressed JSON in the app data folder
/// (Catalogs/&lt;hash of the root path&gt;.catalog.json.gz). The previous version is kept as .bak.
/// </summary>
public sealed class CatalogStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public CatalogStore(string? directory = null)
    {
        Directory = directory ?? Path.Combine(AppPaths.DataDirectory(), "Catalogs");
    }

    public string Directory { get; }

    public string PathFor(string rootPath)
    {
        var key = AppPaths.NormalizeRoot(rootPath);
        if (OperatingSystem.IsWindows())
        {
            key = key.ToUpperInvariant();
        }

        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..16];
        return Path.Combine(Directory, hash + ".catalog.json.gz");
    }

    /// <summary>The saved catalog of <paramref name="rootPath"/>, or null when there is none (or it is unreadable).</summary>
    public MaterialCatalog? Load(string rootPath)
    {
        foreach (var file in new[] { PathFor(rootPath), PathFor(rootPath) + ".bak" })
        {
            try
            {
                if (!File.Exists(file))
                {
                    continue;
                }

                using var stream = File.OpenRead(file);
                using var gzip = new GZipStream(stream, CompressionMode.Decompress);
                var catalog = JsonSerializer.Deserialize<MaterialCatalog>(gzip, JsonOptions);
                if (catalog is not null)
                {
                    catalog.RootPath = AppPaths.NormalizeRoot(rootPath);
                    catalog.Entries ??= [];
                    foreach (var entry in catalog.Entries)
                    {
                        entry.Edits ??= new UserEdits();
                        entry.Edits.Tags ??= [];
                    }

                    return catalog;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (JsonException) { }
            catch (InvalidDataException) { }
        }

        return null;
    }

    /// <summary>A deep copy, so a check can work on it while the original stays visible and searchable.</summary>
    public static MaterialCatalog Clone(MaterialCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(catalog, JsonOptions);
        return JsonSerializer.Deserialize<MaterialCatalog>(bytes, JsonOptions)!;
    }

    /// <summary>Saves atomically: writes a temporary file, keeps the previous catalog as .bak, then replaces it.</summary>
    public void Save(MaterialCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        System.IO.Directory.CreateDirectory(Directory);
        var path = PathFor(catalog.RootPath);
        var temp = path + ".tmp";
        catalog.SavedUtc = DateTime.UtcNow;
        using (var stream = File.Create(temp))
        using (var gzip = new GZipStream(stream, CompressionLevel.Optimal))
        {
            JsonSerializer.Serialize(gzip, catalog, JsonOptions);
        }

        if (File.Exists(path))
        {
            File.Copy(path, path + ".bak", overwrite: true);
        }

        File.Move(temp, path, overwrite: true);
    }
}
