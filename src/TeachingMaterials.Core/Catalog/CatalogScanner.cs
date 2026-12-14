using System.Collections.Concurrent;
using System.Security.Cryptography;
using TeachingMaterials.Core.Analysis;
using TeachingMaterials.Core.Extraction;
using TeachingMaterials.Core.Model;

namespace TeachingMaterials.Core.Catalog;

/// <summary>Progress of a check: which phase, how many files are done.</summary>
public sealed record ScanProgress(ScanPhase Phase, int Done, int Total, string? CurrentFile);

public enum ScanPhase
{
    Listing,
    Checking,
    Analyzing,
    Done,
}

/// <summary>What a check found.</summary>
public sealed record ScanResult
{
    public int Total { get; init; }

    public int Unchanged { get; init; }

    public int Added { get; init; }

    public int Changed { get; init; }

    public int Moved { get; init; }

    public int Missing { get; init; }

    public int Reanalyzed { get; init; }

    /// <summary>Files that were missing and are back.</summary>
    public int Restored { get; init; }

    public int Errors { get; init; }

    /// <summary>True when the root folder itself was not available (nothing was marked missing then).</summary>
    public bool RootUnavailable { get; init; }

    public bool AnythingChanged => Added + Changed + Moved + Missing + Reanalyzed + Restored > 0;
}

public sealed record ScanOptions
{
    /// <summary>Also catalog images, audio and video (by name and folder only).</summary>
    public bool IncludeMedia { get; init; } = true;

    /// <summary>Files read at the same time. Kept low: on Google Drive every read may download the file.</summary>
    public int Parallelism { get; init; } = 4;
}

/// <summary>
/// Brings a catalog in line with its folder: new files are analyzed, files whose size or time changed are hashed and
/// re-analyzed only when the content really changed, moved or renamed files keep their analysis and the user's edits,
/// and files that are gone are marked missing (not dropped, so edits are not lost when a drive is temporarily away).
/// </summary>
public static class CatalogScanner
{
    public static async Task<ScanResult> ScanAsync(MaterialCatalog catalog, ScanOptions? options = null, IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        options ??= new ScanOptions();
        var root = catalog.RootPath;
        if (!Directory.Exists(root))
        {
            return new ScanResult { Total = catalog.Entries.Count, RootUnavailable = true };
        }

        progress?.Report(new ScanProgress(ScanPhase.Listing, 0, 0, null));
        var files = await Task.Run(() => ListFiles(root, options), cancellationToken).ConfigureAwait(false);
        var now = DateTime.UtcNow;

        var byPath = new Dictionary<string, CatalogEntry>(AppPaths.PathComparer);
        foreach (var entry in catalog.Entries)
        {
            byPath.TryAdd(entry.RelativePath, entry);
        }

        var seen = new HashSet<CatalogEntry>(ReferenceEqualityComparer.Instance);
        var work = new List<(FileInfo File, string RelativePath, CatalogEntry? Existing)>();
        var unchanged = 0;
        var reanalyzed = 0;
        var restoredUnchanged = 0;
        foreach (var (file, relative) in files)
        {
            if (byPath.TryGetValue(relative, out var existing))
            {
                seen.Add(existing);
                if (existing.Size == file.Length && existing.LastWriteUtc == file.LastWriteTimeUtc && existing.Status != EntryStatus.Error)
                {
                    if (existing.Status == EntryStatus.Missing)
                    {
                        existing.Status = EntryStatus.Ok;
                        existing.MissingSinceUtc = null;
                        restoredUnchanged++;
                    }

                    // New analyzer rules: re-analyze the stored text, no need to read the file again.
                    if (existing.Analysis is not null && existing.Analysis.AnalyzerVersion != DocumentAnalyzer.Version)
                    {
                        Reanalyze(existing, now);
                        reanalyzed++;
                    }
                    else if (existing.Analysis is null)
                    {
                        work.Add((file, relative, existing));
                        continue;
                    }

                    unchanged++;
                    continue;
                }

                work.Add((file, relative, existing));
            }
            else
            {
                work.Add((file, relative, null));
            }
        }

        // Entries not found on disk: candidates for moved files, otherwise missing.
        var unseen = catalog.Entries.Where(e => !seen.Contains(e)).ToList();
        var unseenByHash = unseen.Where(e => e.Hash is not null).GroupBy(e => (e.Hash!, e.Size)).ToDictionary(g => g.Key, g => new Queue<CatalogEntry>(g));

        var results = new ConcurrentBag<(CatalogEntry Entry, string Outcome)>();
        var done = 0;
        await Parallel.ForEachAsync(work, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, options.Parallelism), CancellationToken = cancellationToken },
            (item, ct) =>
            {
                var n = Interlocked.Increment(ref done);
                progress?.Report(new ScanProgress(ScanPhase.Analyzing, n - 1, work.Count, item.RelativePath));
                results.Add(Process(item.File, item.RelativePath, item.Existing, now));
                return ValueTask.CompletedTask;
            }).ConfigureAwait(false);

        int added = 0, changed = 0, moved = 0, errors = 0, restoredCount = 0;
        var newEntries = new List<CatalogEntry>();
        foreach (var (entry, outcome) in results.OrderBy(r => r.Entry.RelativePath, StringComparer.Ordinal))
        {
            switch (outcome)
            {
                case "new":
                    // Same content as a file that disappeared: it was moved or renamed. Keep its edits.
                    if (entry.Hash is not null && unseenByHash.TryGetValue((entry.Hash, entry.Size), out var queue) && queue.Count > 0)
                    {
                        var old = queue.Dequeue();
                        unseen.Remove(old);
                        old.RelativePath = entry.RelativePath;
                        old.Kind = entry.Kind;
                        old.LastWriteUtc = entry.LastWriteUtc;
                        old.Status = EntryStatus.Ok;
                        old.MissingSinceUtc = null;
                        old.Url = entry.Url ?? old.Url;
                        old.PropertyTitle = entry.PropertyTitle;
                        // The folder is part of the analysis (level and type from folder names).
                        old.Text = entry.Text ?? old.Text;
                        old.Analysis = entry.Analysis;
                        old.AnalyzedUtc = entry.AnalyzedUtc;
                        moved++;
                    }
                    else
                    {
                        newEntries.Add(entry);
                        added++;
                    }

                    break;
                case "changed":
                    changed++;
                    break;
                case "touched":
                    unchanged++;
                    break;
                case "restored":
                    restoredCount++;
                    break;
                case "error-new":
                    newEntries.Add(entry);
                    errors++;
                    break;
                case "error":
                    errors++;
                    break;
            }
        }

        catalog.Entries.AddRange(newEntries);
        var missing = 0;
        foreach (var entry in unseen)
        {
            if (entry.Status != EntryStatus.Missing)
            {
                entry.Status = EntryStatus.Missing;
                entry.MissingSinceUtc = now;
                missing++;
            }
        }

        catalog.Entries.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.RelativePath, b.RelativePath));
        catalog.CheckedUtc = now;
        FolderRules.Apply(catalog);
        progress?.Report(new ScanProgress(ScanPhase.Done, work.Count, work.Count, null));
        return new ScanResult
        {
            Total = catalog.Entries.Count,
            Unchanged = unchanged,
            Added = added,
            Changed = changed,
            Moved = moved,
            Missing = missing,
            Reanalyzed = reanalyzed,
            Restored = restoredCount + restoredUnchanged,
            Errors = errors,
        };
    }

    /// <summary>Re-runs the analysis on the stored text of every entry (after a rule change), without reading files.</summary>
    public static void ReanalyzeAll(MaterialCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        var now = DateTime.UtcNow;
        foreach (var entry in catalog.Entries.Where(e => e.Status != EntryStatus.Error))
        {
            Reanalyze(entry, now);
        }
    }

    private static void Reanalyze(CatalogEntry entry, DateTime now)
    {
        entry.Analysis = DocumentAnalyzer.Analyze(entry.RelativePath, entry.Kind, new ExtractedText { Text = entry.Text ?? "", Url = entry.Url, PageCount = entry.Analysis?.PageCount, Title = entry.PropertyTitle });
        entry.AnalyzedUtc = now;
    }

    private static (CatalogEntry Entry, string Outcome) Process(FileInfo file, string relativePath, CatalogEntry? existing, DateTime now)
    {
        var kind = FileKinds.Of(file.Name) ?? FileKind.Other;
        string? hash;
        try
        {
            hash = FileKinds.IsMedia(kind) ? PartialHash(file.FullName) : Hash(file.FullName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Failed(existing, relativePath, kind, file, now, ex.Message);
        }

        if (existing is not null && existing.Hash == hash && existing.Analysis is not null && existing.Status != EntryStatus.Error)
        {
            // Only the time changed (copied, synced, opened and saved without changes), or a missing file came back.
            existing.LastWriteUtc = file.LastWriteTimeUtc;
            existing.Size = file.Length;
            var restored = existing.Status == EntryStatus.Missing;
            existing.Status = EntryStatus.Ok;
            existing.MissingSinceUtc = null;
            return (existing, restored ? "restored" : "touched");
        }

        ExtractedText extracted;
        try
        {
            extracted = TextExtractor.Extract(file.FullName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ExtractionException)
        {
            var failed = Failed(existing, relativePath, kind, file, now, ex.Message);
            failed.Entry.Hash = hash;
            // A file that cannot be read is still cataloged by its name.
            failed.Entry.Analysis = DocumentAnalyzer.Analyze(relativePath, kind, ExtractedText.Empty);
            return failed;
        }

        var entry = existing ?? new CatalogEntry { RelativePath = relativePath, AddedUtc = now };
        entry.Kind = kind;
        entry.Size = file.Length;
        entry.LastWriteUtc = file.LastWriteTimeUtc;
        entry.Hash = hash;
        entry.Status = EntryStatus.Ok;
        entry.Error = null;
        entry.MissingSinceUtc = null;
        entry.Url = extracted.Url;
        entry.PropertyTitle = extracted.Title;
        entry.Text = string.IsNullOrWhiteSpace(extracted.Text) ? null : extracted.Text;
        entry.Analysis = DocumentAnalyzer.Analyze(relativePath, kind, extracted);
        entry.AnalyzedUtc = now;
        return (entry, existing is null ? "new" : "changed");
    }

    private static (CatalogEntry Entry, string Outcome) Failed(CatalogEntry? existing, string relativePath, FileKind kind, FileInfo file, DateTime now, string message)
    {
        var entry = existing ?? new CatalogEntry { RelativePath = relativePath, AddedUtc = now, Kind = kind };
        entry.Size = file.Length;
        entry.LastWriteUtc = file.LastWriteTimeUtc;
        entry.Status = EntryStatus.Error;
        entry.Error = message;
        entry.MissingSinceUtc = null;
        return (entry, existing is null ? "error-new" : "error");
    }

    internal static string Hash(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    /// <summary>
    /// Media files are only cataloged by name, so reading all of a video (on Google Drive: downloading it) is not
    /// worth it: the first 64 KB and the length identify it well enough to notice changes and moves.
    /// </summary>
    internal static string PartialHash(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var buffer = new byte[64 * 1024];
        var read = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
        var lengthBytes = BitConverter.GetBytes(stream.Length);
        return "p:" + Convert.ToHexStringLower(SHA256.HashData([.. buffer.AsSpan(0, read), .. lengthBytes]));
    }

    /// <summary>All catalogable files under <paramref name="root"/>, skipping hidden folders and Office lock/temp files.</summary>
    internal static List<(FileInfo File, string RelativePath)> ListFiles(string root, ScanOptions options)
    {
        var result = new List<(FileInfo, string)>();
        var enumeration = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
            ReturnSpecialDirectories = false,
        };
        foreach (var path in Directory.EnumerateFiles(root, "*", enumeration))
        {
            var name = Path.GetFileName(path);
            if (name.StartsWith("~$", StringComparison.Ordinal) || name.StartsWith('.') || name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var relative = Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/');
            if (relative.Split('/').Any(part => part.StartsWith('.')))
            {
                continue;
            }

            if (FileKinds.Of(name) is not { } kind || (!options.IncludeMedia && FileKinds.IsMedia(kind)))
            {
                continue;
            }

            result.Add((new FileInfo(path), relative));
        }

        return result;
    }
}
