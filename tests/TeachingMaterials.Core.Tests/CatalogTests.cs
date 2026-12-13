using TeachingMaterials.Core.Catalog;
using TeachingMaterials.Core.Model;

namespace TeachingMaterials.Core.Tests;

public sealed class CatalogTests
{
    private static MaterialCatalog NewCatalog(string root)
    {
        return new MaterialCatalog { RootPath = AppPaths.NormalizeRoot(root), CreatedUtc = DateTime.UtcNow };
    }

    [Fact]
    public async Task First_scan_adds_and_analyzes_files()
    {
        using var folder = new TempFolder();
        folder.Docx("B1/Grammar/past simple test.docx", ["Name: ____", "Complete the sentences."]);
        folder.File("A2/vocabulary.txt", Samples.A1);
        folder.File("A2/~$vocabulary.docx", "lock file");
        folder.File("notes.xyz", "not cataloged");
        var catalog = NewCatalog(folder.Path);

        var result = await CatalogScanner.ScanAsync(catalog, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(2, result.Added);
        Assert.Equal(2, catalog.Entries.Count);
        var test = catalog.Entries.Single(e => e.FileName == "past simple test.docx");
        Assert.Equal("B1/Grammar/past simple test.docx", test.RelativePath);
        Assert.Equal(CefrLevel.B1, test.EffectiveLevel);
        Assert.Contains(MaterialType.Test, test.EffectiveTypes);
        Assert.NotNull(test.Hash);
    }

    [Fact]
    public async Task Rescan_detects_unchanged_changed_moved_and_missing()
    {
        using var folder = new TempFolder();
        var keep = folder.File("keep.txt", "Keep this file about animals.");
        var change = folder.File("change.txt", "Old text.");
        var move = folder.File("old/move.txt", "This file will be moved somewhere else.");
        var delete = folder.File("delete.txt", "This file will be deleted.");
        var catalog = NewCatalog(folder.Path);
        var ct = TestContext.Current.CancellationToken;
        await CatalogScanner.ScanAsync(catalog, cancellationToken: ct);
        catalog.Entries.Single(e => e.FileName == "move.txt").Edits.Tags.Add("favourite");

        File.WriteAllText(change, "New and longer text.");
        File.SetLastWriteTimeUtc(change, DateTime.UtcNow.AddMinutes(1));
        Directory.CreateDirectory(Path.Combine(folder.Path, "new"));
        File.Move(move, Path.Combine(folder.Path, "new", "moved.txt"));
        File.Delete(delete);
        // Only the time changes: no re-analysis.
        File.SetLastWriteTimeUtc(keep, DateTime.UtcNow.AddMinutes(2));

        var result = await CatalogScanner.ScanAsync(catalog, cancellationToken: ct);

        Assert.Equal(1, result.Changed);
        Assert.Equal(1, result.Moved);
        Assert.Equal(1, result.Missing);
        Assert.Equal(0, result.Added);
        Assert.Equal(1, result.Unchanged);
        var moved = catalog.Entries.Single(e => e.FileName == "moved.txt");
        Assert.Equal("new/moved.txt", moved.RelativePath);
        Assert.Contains("favourite", moved.Edits.Tags);
        Assert.Equal(EntryStatus.Missing, catalog.Entries.Single(e => e.FileName == "delete.txt").Status);
        Assert.Contains("longer", catalog.Entries.Single(e => e.FileName == "change.txt").Text, StringComparison.Ordinal);

        // A file that comes back is available again.
        File.WriteAllText(delete, "This file will be deleted.");
        var again = await CatalogScanner.ScanAsync(catalog, cancellationToken: ct);
        Assert.Equal(EntryStatus.Ok, catalog.Entries.Single(e => e.FileName == "delete.txt").Status);
        Assert.True(again.AnythingChanged);
    }

    [Fact]
    public async Task Unavailable_root_marks_nothing_missing()
    {
        using var folder = new TempFolder();
        folder.File("a.txt", "Text.");
        var catalog = NewCatalog(folder.Path);
        await CatalogScanner.ScanAsync(catalog, cancellationToken: TestContext.Current.CancellationToken);
        catalog.RootPath = Path.Combine(folder.Path, "not-mounted");

        var result = await CatalogScanner.ScanAsync(catalog, cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result.RootUnavailable);
        Assert.All(catalog.Entries, e => Assert.Equal(EntryStatus.Ok, e.Status));
    }

    [Fact]
    public async Task Damaged_file_is_cataloged_with_error()
    {
        using var folder = new TempFolder();
        folder.File("A2/bad quiz.docx", "not a zip");
        var catalog = NewCatalog(folder.Path);
        var result = await CatalogScanner.ScanAsync(catalog, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(1, result.Errors);
        var entry = Assert.Single(catalog.Entries);
        Assert.Equal(EntryStatus.Error, entry.Status);
        Assert.Equal(CefrLevel.A2, entry.EffectiveLevel);
    }

    [Fact]
    public async Task Store_round_trip_with_backup()
    {
        using var folder = new TempFolder();
        folder.File("docs/a.txt", Samples.A1);
        var catalog = NewCatalog(Path.Combine(folder.Path, "docs"));
        await CatalogScanner.ScanAsync(catalog, cancellationToken: TestContext.Current.CancellationToken);
        catalog.Entries[0].Edits.Level = CefrLevel.A2;
        var store = new CatalogStore(Path.Combine(folder.Path, "store"));

        store.Save(catalog);
        store.Save(catalog);
        var loaded = store.Load(catalog.RootPath);

        Assert.NotNull(loaded);
        Assert.Single(loaded.Entries);
        Assert.Equal(CefrLevel.A2, loaded.Entries[0].EffectiveLevel);
        Assert.Equal(catalog.Entries[0].Text, loaded.Entries[0].Text);
        Assert.True(File.Exists(store.PathFor(catalog.RootPath) + ".bak"));
        Assert.Null(store.Load(Path.Combine(folder.Path, "other")));
    }
}
