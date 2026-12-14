using TeachingMaterials.Core.Analysis;
using TeachingMaterials.Core.Model;
using TeachingMaterials.Core.Search;

namespace TeachingMaterials.Core.Tests;

public sealed class SearchTests
{
    private static CatalogEntry Entry(string path, CefrLevel? level, MaterialType[] types, string text = "", string[]? topics = null, string lang = "en", CefrLevel? max = null)
    {
        return new CatalogEntry
        {
            RelativePath = path,
            Kind = FileKinds.Of(path) ?? FileKind.Other,
            Text = text,
            AnalyzedUtc = DateTime.UtcNow,
            Analysis = new DocumentAnalysis { Level = level, LevelMax = max, Types = [.. types], Topics = [.. topics ?? []], Language = lang, Title = Path.GetFileNameWithoutExtension(path) },
        };
    }

    private static MaterialCatalog Catalog()
    {
        return new MaterialCatalog
        {
            RootPath = "/m",
            Entries =
            [
                Entry("A2/Animals bingo.pdf", CefrLevel.A2, [MaterialType.Game], "Bingo with animals: dog, cat.", ["animals"]),
                Entry("B1/Past simple test.docx", CefrLevel.B1, [MaterialType.Test, MaterialType.Grammar], "Complete the sentences in the past simple.", ["past-simple"]),
                Entry("B1/Education system reading.docx", CefrLevel.B1, [MaterialType.Reading], "The education system in England. Pupils go to school.", ["school"]),
                Entry("B2/Debate cards.docx", CefrLevel.B2, [MaterialType.Speaking], "Discuss: Should school uniforms be banned?", ["school"]),
                Entry("Mixed/Píseň Halloween.docx", CefrLevel.A2, [MaterialType.Song], "Halloween song lyrics", ["halloween"], max: CefrLevel.B1),
                Entry("cz/pokyny.docx", null, [], "Pokyny pro učitele", lang: "cs"),
            ],
        };
    }

    private static List<string> Names(SearchResult result)
    {
        return [.. result.Hits.Select(h => h.Entry.FileName)];
    }

    [Fact]
    public void Levels_are_alternatives_and_ranges_overlap()
    {
        var result = new SearchEngine().Search(Catalog(), new SearchFilter { Levels = [CefrLevel.B1] });
        Assert.Equal(3, result.Hits.Count); // two B1 plus the A2–B1 song
        Assert.Contains("Píseň Halloween.docx", Names(result));
    }

    [Fact]
    public void Filters_combine()
    {
        var filter = new SearchFilter { Levels = [CefrLevel.A2, CefrLevel.B1], Types = [MaterialType.Game, MaterialType.Reading] };
        var names = Names(new SearchEngine().Search(Catalog(), filter, SortOrder.Name));
        Assert.Equal(["Animals bingo.pdf", "Education system reading.docx"], names);
    }

    [Fact]
    public void Text_search_ignores_case_accents_and_plurals()
    {
        var engine = new SearchEngine();
        Assert.Equal(["Píseň Halloween.docx"], Names(engine.Search(Catalog(), new SearchFilter { Text = "pisen" })));
        Assert.Contains("Animals bingo.pdf", Names(engine.Search(Catalog(), new SearchFilter { Text = "Games" })));
        Assert.Contains("Animals bingo.pdf", Names(engine.Search(Catalog(), new SearchFilter { Text = "hra" })));
    }

    [Fact]
    public void Words_must_all_match_and_exclusions_apply()
    {
        var engine = new SearchEngine();
        Assert.Equal(["Education system reading.docx"], Names(engine.Search(Catalog(), new SearchFilter { Text = "education system" })));
        Assert.Equal(["Debate cards.docx"], Names(engine.Search(Catalog(), new SearchFilter { Text = "school -england" })));
        Assert.Equal(["Education system reading.docx"], Names(engine.Search(Catalog(), new SearchFilter { Text = "\"education system\"" })));
    }

    [Fact]
    public void Inline_filters()
    {
        var engine = new SearchEngine();
        Assert.Equal(["Education system reading.docx"], Names(engine.Search(Catalog(), new SearchFilter { Text = "school level:b1" })));
        Assert.Equal(["Animals bingo.pdf"], Names(engine.Search(Catalog(), new SearchFilter { Text = "type:game" })));
        Assert.Equal(["Animals bingo.pdf"], Names(engine.Search(Catalog(), new SearchFilter { Text = "ext:pdf" })));
        Assert.Equal(["pokyny.docx"], Names(engine.Search(Catalog(), new SearchFilter { Text = "lang:cs" })));
        Assert.Equal(2, engine.Search(Catalog(), new SearchFilter { Text = "topic:skola" }).Hits.Count);
    }

    [Fact]
    public void Facets_count_without_their_own_filter()
    {
        var result = new SearchEngine().Search(Catalog(), new SearchFilter { Levels = [CefrLevel.B1], Types = [MaterialType.Test] });
        Assert.Single(result.Hits);
        // Level counts ignore the level filter but apply the type filter.
        Assert.Equal(1, result.Levels.Single(l => l.Value == CefrLevel.B1).Count);
        Assert.Equal(0, result.Levels.Single(l => l.Value == CefrLevel.A2).Count);
        // Type counts ignore the type filter but apply the level filter.
        Assert.Equal(1, result.Types.Single(t => t.Value == MaterialType.Reading).Count);
        Assert.Equal(0, result.Levels.Single(l => l.Value is null).Count);
    }

    [Fact]
    public void User_edits_override_and_are_searchable()
    {
        var catalog = Catalog();
        var debate = catalog.Entries.Single(e => e.FileName == "Debate cards.docx");
        debate.Edits.Level = CefrLevel.C1;
        debate.Edits.Tags.Add("Year 9");
        var engine = new SearchEngine();
        Assert.Equal(["Debate cards.docx"], Names(engine.Search(catalog, new SearchFilter { Levels = [CefrLevel.C1] })));
        Assert.Equal(["Debate cards.docx"], Names(engine.Search(catalog, new SearchFilter { Text = "\"year 9\"" })));
        Assert.Equal(["Debate cards.docx"], Names(engine.Search(catalog, new SearchFilter { Tags = { "year 9" } })));
    }

    [Fact]
    public void Topic_ids_are_unique()
    {
        Assert.Equal(Topics.All.Count, Topics.All.Select(t => t.Id).Distinct().Count());
    }

    [Fact]
    public void Favorites_exercises_and_rating_sort()
    {
        var catalog = Catalog();
        catalog.Entries[1].Edits.Favorite = true;
        catalog.Entries[1].Analysis!.Exercises = ["gap-fill"];
        catalog.Entries[3].Edits.Rating = 5;
        var engine = new SearchEngine();

        var favorites = engine.Search(catalog, new SearchFilter { FavoritesOnly = true });
        Assert.Equal(["Past simple test.docx"], Names(favorites));
        Assert.Equal(1, engine.Search(catalog, new SearchFilter()).Favorites);

        var gapFill = engine.Search(catalog, new SearchFilter { Exercises = ["gap-fill"] });
        Assert.Equal(["Past simple test.docx"], Names(gapFill));
        Assert.Contains(gapFill.Exercises, f => f.Value == "gap-fill" && f.Count == 1);
        Assert.Single(engine.Search(catalog, new SearchFilter { Text = "doplnovacka" }).Hits);

        var byRating = engine.Search(catalog, new SearchFilter(), SortOrder.Rating);
        Assert.Equal("Debate cards.docx", byRating.Hits[0].Entry.FileName);
        Assert.Equal("Past simple test.docx", byRating.Hits[1].Entry.FileName);
    }

    [Fact]
    public void Cleanup_shows_copies()
    {
        var catalog = Catalog();
        foreach (var entry in catalog.Entries)
        {
            entry.Hash = entry.RelativePath;
            entry.Size = 10;
        }

        catalog.Entries[0].Hash = catalog.Entries[3].Hash;
        var result = new SearchEngine().Search(catalog, new SearchFilter { Cleanup = CleanupFilter.Copies }, SortOrder.Name);
        Assert.Equal(["Animals bingo.pdf", "Debate cards.docx"], Names(result));
    }
}

public sealed class QueryParserTests
{
    [Fact]
    public void Parses_terms_phrases_exclusions_and_filters()
    {
        var q = ParsedQuery.Parse("Games \"past simple\" -key level:a2-b1 type:hra folder:\"My stuff/B1\" ext:pdf");
        Assert.Equal(["game"], q.Terms);
        Assert.Equal(["past simple"], q.Phrases);
        Assert.Equal(["key"], q.Excluded);
        Assert.Equal([CefrLevel.A2, CefrLevel.B1], q.Inline.Levels.Order());
        Assert.Contains(MaterialType.Game, q.Inline.Types);
        Assert.Equal("My stuff/B1", q.Inline.Folder);
        Assert.Contains(".pdf", q.Extensions);
    }
}
