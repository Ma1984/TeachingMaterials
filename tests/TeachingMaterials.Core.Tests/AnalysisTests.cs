using TeachingMaterials.Core.Analysis;
using TeachingMaterials.Core.Extraction;
using TeachingMaterials.Core.Model;

namespace TeachingMaterials.Core.Tests;

public sealed class AnalysisTests
{
    private static DocumentAnalysis Analyze(string path, string text, FileKind kind = FileKind.Word)
    {
        return DocumentAnalyzer.Analyze(path, kind, new ExtractedText { Text = text });
    }

    [Fact]
    public void Word_list_is_loaded_with_levels()
    {
        var words = CefrWordList.English;
        Assert.True(words.Count > 8000);
        Assert.Equal(CefrLevel.A1, words.LevelOf("dog"));
        Assert.Equal(CefrLevel.A1, words.LevelOf("dogs"));
        Assert.Equal(CefrLevel.A1, words.LevelOf("went"));
        Assert.Equal(CefrLevel.A1, words.LevelOf("running"));
        Assert.Equal(CefrLevel.C2, words.LevelOf("proliferation"));
        Assert.Null(words.LevelOf("qwertyuiop"));
    }

    [Theory]
    [InlineData(Samples.A1, CefrLevel.A1, CefrLevel.A2)]
    [InlineData(Samples.A2Story, CefrLevel.A1, CefrLevel.A2)]
    [InlineData(Samples.B1Article, CefrLevel.B1, CefrLevel.B2)]
    [InlineData(Samples.B2Article, CefrLevel.B1, CefrLevel.C1)]
    [InlineData(Samples.B2, CefrLevel.B1, CefrLevel.C2)]
    [InlineData(Samples.C1, CefrLevel.B2, CefrLevel.C2)]
    public void Level_is_estimated_from_vocabulary(string text, CefrLevel min, CefrLevel max)
    {
        var analysis = Analyze("texts/sample.docx", text);
        Assert.Equal("en", analysis.Language);
        Assert.Equal(LevelSource.Vocabulary, analysis.LevelSource);
        Assert.InRange(analysis.Level!.Value, min, max);
        Assert.Equal(7, analysis.LevelProfile.Length);
    }

    [Fact]
    public void Estimated_levels_are_ordered()
    {
        var a1 = Analyze("a.docx", Samples.A1).Level!.Value;
        var b2 = Analyze("b.docx", Samples.B2).Level!.Value;
        var c1 = Analyze("c.docx", Samples.C1).Level!.Value;
        Assert.True(a1 < b2, $"{a1} < {b2}");
        Assert.True(b2 <= c1, $"{b2} <= {c1}");
    }

    [Theory]
    [InlineData("English/B1/Grammar/past simple.docx", CefrLevel.B1, null)]
    [InlineData("English/Pre-intermediate/test.docx", CefrLevel.A2, CefrLevel.B1)]
    [InlineData("Materials/A2-B1 speaking cards.pdf", CefrLevel.A2, CefrLevel.B1)]
    [InlineData("Exams/PET reading part 1.pdf", CefrLevel.B1, null)]
    [InlineData("Upper intermediate/Unit 3.docx", CefrLevel.B2, null)]
    [InlineData("Začátečníci/barvy.docx", CefrLevel.A1, null)]
    [InlineData("English/B1plus revision.docx", CefrLevel.B1, null)]
    [InlineData("Speaking/A2 B1 cards.docx", CefrLevel.A2, CefrLevel.B1)]
    [InlineData("Angličtina/8. třída/test.docx", CefrLevel.A2, null)]
    [InlineData("Project 3/Unit 2 test.docx", CefrLevel.A2, null)]
    [InlineData("Kids/Kid's Box/colours.docx", CefrLevel.A1, null)]
    public void Level_comes_from_the_path(string path, CefrLevel level, CefrLevel? max)
    {
        var analysis = Analyze(path, Samples.C1);
        Assert.Equal(LevelSource.Path, analysis.LevelSource);
        Assert.Equal(level, analysis.Level);
        Assert.Equal(max, analysis.LevelMax);
    }

    [Fact]
    public void File_name_wins_over_folder()
    {
        var analysis = Analyze("B1/extra A2 quiz.docx", "");
        Assert.Equal(CefrLevel.A2, analysis.Level);
    }

    [Fact]
    public void My_pet_is_not_an_exam_level()
    {
        Assert.Null(LevelMarkers.InName("my pet"));
        Assert.Null(LevelMarkers.InName("Unit 12 exercise"));
    }

    [Fact]
    public void Level_stated_in_the_text()
    {
        var analysis = Analyze("worksheets/food.docx", "Food vocabulary\nLevel: A2\n" + Samples.A1);
        Assert.Equal(LevelSource.Text, analysis.LevelSource);
        Assert.Equal(CefrLevel.A2, analysis.Level);
    }

    [Fact]
    public void Level_in_the_heading_of_the_text()
    {
        var analysis = Analyze("worksheets/unit3.docx", "English A2 – Unit 3\nName: ________\n" + Samples.C1);
        Assert.Equal(LevelSource.Text, analysis.LevelSource);
        Assert.Equal(CefrLevel.A2, analysis.Level);
    }

    [Fact]
    public void Exercise_labels_are_not_levels()
    {
        var analysis = Analyze("worksheets/unit3.docx", "Exercise A1\nMatch the words.\nExercise B2\nFill in the gaps.\n" + Samples.A1);
        Assert.NotEqual(LevelSource.Text, analysis.LevelSource);
    }

    [Fact]
    public void Content_level_is_kept_next_to_the_name_level()
    {
        var analysis = Analyze("C1/reading.docx", Samples.A2Story);
        Assert.Equal(CefrLevel.C1, analysis.Level);
        Assert.NotNull(analysis.ContentLevel);
        Assert.True(analysis.ContentLevel <= CefrLevel.A2);
    }

    [Fact]
    public void Types_from_name_and_text()
    {
        var test = Analyze("Tests/Present perfect test.docx", "Name: ______ Class: ____\n1. Complete the sentences. (5 points)\n2. Choose the correct form. (5 points)\nTotal: __/20");
        Assert.Contains(MaterialType.Test, test.Types);
        Assert.Contains(MaterialType.Grammar, test.Types);
        Assert.Contains("present-perfect", test.Topics);

        var game = Analyze("Fun/Animals bingo.pdf", "Bingo! Play in groups. The teacher calls out an animal. Cross out the picture. The winner shouts Bingo.");
        Assert.Contains(MaterialType.Game, game.Types);

        var czech = Analyze("Písemky/opakování 6. třída.docx", "");
        Assert.Contains(MaterialType.Test, czech.Types);
    }

    [Fact]
    public void Topics_need_several_words_of_a_set()
    {
        var food = Analyze("unit5.docx", "We had breakfast: bread, cheese and milk. For lunch I like soup and rice. Dinner is pizza or pasta with vegetables. Drinks: juice, tea, coffee.");
        Assert.Contains("food", food.Topics);
        var notFood = Analyze("unit5.docx", Samples.B2);
        Assert.DoesNotContain("food", notFood.Topics);
    }

    [Fact]
    public void One_sentence_does_not_make_a_topic()
    {
        var text = Samples.B1Article + "\nYesterday I went to school by bus, then I took a taxi and a tram home.";
        Assert.DoesNotContain("transport", Analyze("reading/phones.docx", text).Topics);
    }

    [Fact]
    public void A_far_folder_does_not_name_a_vocabulary_topic()
    {
        var analysis = Analyze("Transport/Year 7/Grammar/past simple.docx", Samples.A2Story);
        Assert.DoesNotContain("transport", analysis.Topics);
        Assert.Contains("past-simple", analysis.Topics);
        Assert.True(analysis.TopicHits.Single(h => h.Id == "past-simple").FromName);
    }

    [Fact]
    public void Topics_are_few_and_strongest_first()
    {
        var text = string.Join("\n", Enumerable.Repeat("Animals: a dog, a cat, a horse, a cow, a lion, an elephant, a tiger and a monkey live here.", 6)) + "\nWe ate bread, cheese, apples and soup.";
        var analysis = Analyze("worksheet.docx", text);
        Assert.Equal("animals", analysis.Topics.FirstOrDefault());
        Assert.True(analysis.Topics.Count <= 4);
    }

    [Fact]
    public void Education_topic_is_found()
    {
        var text = "The education system in England. Children start primary school at five. Pupils study subjects such as maths, history and science. Students take exams at sixteen. Many then go to college or university. Every school has a headteacher and a timetable.";
        Assert.Contains("school", Analyze("reading/education.docx", text).Topics);
    }

    [Fact]
    public void Czech_text_is_detected_and_not_estimated()
    {
        var analysis = Analyze("cz.docx", "Toto je pracovní list pro žáky. Přečtěte si text a odpovězte na otázky, které jsou pod ním. Je to jednoduché a když nevíte, zeptejte se učitele.");
        Assert.Equal("cs", analysis.Language);
        Assert.Null(analysis.Level);
    }

    [Fact]
    public void Google_link_is_cataloged_by_name()
    {
        var analysis = DocumentAnalyzer.Analyze("A2/Halloween quiz.gdoc", FileKind.GoogleDoc, ExtractedText.Empty);
        Assert.Equal(CefrLevel.A2, analysis.Level);
        Assert.Contains(MaterialType.Test, analysis.Types);
        Assert.Contains("halloween", analysis.Topics);
    }

    [Fact]
    public void Title_and_keywords()
    {
        var analysis = Analyze("x.docx", Samples.B2);
        Assert.Equal("The impact of social media on young people", analysis.Title);
        Assert.NotEmpty(analysis.Keywords);
    }

    [Theory]
    [InlineData("studied", "study")]
    [InlineData("stopped", "stop")]
    [InlineData("making", "make")]
    [InlineData("children", "child")]
    [InlineData("happier", "happy")]
    public void Lemmatizer(string form, string lemma)
    {
        Assert.Contains(lemma, EnglishLemmatizer.Candidates(form));
    }
}

