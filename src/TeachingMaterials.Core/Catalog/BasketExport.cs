using TeachingMaterials.Core.Model;

namespace TeachingMaterials.Core.Catalog;

/// <summary>What happened when the basket was copied to a folder.</summary>
public sealed record ExportResult(int Copied, int Missing, IReadOnlyList<string> Errors, string Folder);

/// <summary>Copies the materials picked for a lesson to a folder (a USB stick, a folder to print from…).</summary>
public static class BasketExport
{
    /// <summary>
    /// Copies <paramref name="entries"/> into <paramref name="targetFolder"/>. A file of the same name already there
    /// is not overwritten: the copy gets " (2)", " (3)"… Files that are gone are counted as missing.
    /// </summary>
    public static ExportResult CopyTo(MaterialCatalog catalog, IEnumerable<CatalogEntry> entries, string targetFolder)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetFolder);
        Directory.CreateDirectory(targetFolder);
        var copied = 0;
        var missing = 0;
        var errors = new List<string>();
        foreach (var entry in entries)
        {
            var source = catalog.FullPath(entry);
            if (!File.Exists(source))
            {
                missing++;
                continue;
            }

            try
            {
                File.Copy(source, FreeName(targetFolder, entry.FileName));
                copied++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                errors.Add($"{entry.FileName}: {ex.Message}");
            }
        }

        return new ExportResult(copied, missing, errors, targetFolder);
    }

    /// <summary>A path in <paramref name="folder"/> for <paramref name="fileName"/> that does not exist yet.</summary>
    public static string FreeName(string folder, string fileName)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(fileName);
        var path = Path.Combine(folder, fileName);
        var name = Path.GetFileNameWithoutExtension(fileName);
        var extension = Path.GetExtension(fileName);
        for (var i = 2; File.Exists(path); i++)
        {
            path = Path.Combine(folder, $"{name} ({i}){extension}");
        }

        return path;
    }
}
