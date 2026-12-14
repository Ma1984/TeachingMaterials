using TeachingMaterials.Core.Catalog;
using TeachingMaterials.Core.Model;

namespace TeachingMaterials.Core.Tests;

public sealed class RelationsTests
{
    private static CatalogEntry Entry(string path, string? hash = null, CefrLevel? level = null, string[]? topics = null)
    {
        return new CatalogEntry
        {
            RelativePath = path,
            Hash = hash ?? path,
            Size = 100,
            Analysis = new DocumentAnalysis { Level = level, Topics = [.. topics ?? []], Language = "en" },
        };
    }

    [Theory]
    [InlineData("Unit 3 test_v2.docx", "unit 3 test")]
    [InlineData("Unit 3 test (1).docx", "unit 3 test")]
    [InlineData("Unit 3 test - kopie.docx", "unit 3 test")]
    [InlineData("Copy of Unit 3 test.pdf", "unit 3 test")]
    [InlineData("Unit 3 test FINAL.docx", "unit 3 test")]
    [InlineData("Test 4.docx", "test 4")]
    public void Version_key(string name, string key)
    {
        Assert.Equal(key, CatalogRelations.VersionKey(name, out _));
    }

    [Fact]
    public void Copies_versions_and_keys()
    {
        var test = Entry("Tests/Unit 3 test.docx", "h1");
        var v2 = Entry("Tests/Unit 3 test v2.docx", "h2");
        var pdf = Entry("Tests/Unit 3 test.pdf", "h3");
        var copy = Entry("Backup/Unit 3 test.docx", "h1");
        var key = Entry("Tests/Keys/Unit 3 test - key.docx", "h4");
        var test4 = Entry("Tests/Test 4.docx", "h5");
        var test5 = Entry("Tests/Test 5.docx", "h6");
        var catalog = new MaterialCatalog { Entries = [test, v2, pdf, copy, key, test4, test5] };
        var relations = CatalogRelations.Build(catalog);

        Assert.Equal([copy], relations.CopiesOf(test));
        Assert.Contains(v2, relations.VersionsOf(test));
        Assert.Contains(pdf, relations.VersionsOf(test));
        Assert.DoesNotContain(copy, relations.VersionsOf(test));
        Assert.Empty(relations.VersionsOf(test4));
        Assert.Same(key, relations.AnswerKeyFor(test));
        Assert.Same(test, relations.MaterialForKey(key));
        Assert.True(CatalogRelations.IsAnswerKey(key));
        Assert.False(CatalogRelations.IsAnswerKey(test));
    }

    [Fact]
    public void Similar_materials_share_topics_at_a_near_level()
    {
        var source = Entry("a/Past simple test.docx", level: CefrLevel.A2, topics: ["past-simple"]);
        var game = Entry("b/Past simple board game.docx", level: CefrLevel.A2, topics: ["past-simple"]);
        game.Analysis!.Types = [MaterialType.Game];
        var harder = Entry("c/Past simple C1.docx", level: CefrLevel.C1, topics: ["past-simple"]);
        var other = Entry("d/Animals.docx", level: CefrLevel.A2, topics: ["animals"]);
        var catalog = new MaterialCatalog { Entries = [source, game, harder, other] };
        var similar = CatalogRelations.Build(catalog).Similar(catalog, source);
        Assert.Equal([game], similar.Select(s => s.Entry));
    }

    [Fact]
    public void Folder_rule_is_suggested_after_two_corrections_and_applies_below()
    {
        var a = Entry("Year 7/a.docx", level: CefrLevel.B1);
        var b = Entry("Year 7/b.docx", level: CefrLevel.B2);
        var c = Entry("Year 7/c.docx", level: CefrLevel.A1);
        var d = Entry("Year 7/Extra/d.docx", level: CefrLevel.C1);
        var catalog = new MaterialCatalog { Entries = [a, b, c, d] };
        a.Edits.Level = CefrLevel.A2;
        Assert.Null(FolderRules.Suggest(catalog, a));
        b.Edits.Level = CefrLevel.A2;
        var suggestion = FolderRules.Suggest(catalog, b);
        Assert.NotNull(suggestion);
        Assert.Equal("Year 7", suggestion.Folder);
        Assert.Equal(CefrLevel.A2, suggestion.Level);

        FolderRules.Set(catalog, suggestion.Folder, suggestion.Level, suggestion.LevelMax);
        Assert.Equal(CefrLevel.A2, c.EffectiveLevel);
        Assert.Equal(LevelOrigin.FolderRule, c.LevelOrigin);
        Assert.Equal(CefrLevel.A2, d.EffectiveLevel);
        Assert.Null(FolderRules.Suggest(catalog, b));

        FolderRules.Remove(catalog, "Year 7");
        Assert.Equal(CefrLevel.A1, c.EffectiveLevel);
    }

    [Fact]
    public void Declined_suggestion_is_not_repeated()
    {
        var a = Entry("F/a.docx", level: CefrLevel.B1);
        var b = Entry("F/b.docx", level: CefrLevel.B1);
        var c = Entry("F/c.docx", level: CefrLevel.B1);
        var catalog = new MaterialCatalog { Entries = [a, b, c] };
        a.Edits.Level = CefrLevel.A2;
        b.Edits.Level = CefrLevel.A2;
        Assert.NotNull(FolderRules.Suggest(catalog, b));
        FolderRules.Decline(catalog, "F");
        Assert.Null(FolderRules.Suggest(catalog, b));
    }
}

public sealed class BasketExportTests
{
    [Fact]
    public void Copies_without_overwriting()
    {
        using var root = new TempFolder();
        using var target = new TempFolder();
        root.File("a/test.txt", "one");
        root.File("b/test.txt", "two");
        var catalog = new MaterialCatalog
        {
            RootPath = root.Path,
            Entries = [new CatalogEntry { RelativePath = "a/test.txt" }, new CatalogEntry { RelativePath = "b/test.txt" }, new CatalogEntry { RelativePath = "c/gone.txt" }],
        };
        var result = BasketExport.CopyTo(catalog, catalog.Entries, target.Path);
        Assert.Equal(2, result.Copied);
        Assert.Equal(1, result.Missing);
        Assert.Equal("one", File.ReadAllText(Path.Combine(target.Path, "test.txt")));
        Assert.Equal("two", File.ReadAllText(Path.Combine(target.Path, "test (2).txt")));
    }
}
