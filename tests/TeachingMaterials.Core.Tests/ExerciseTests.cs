using TeachingMaterials.Core.Analysis;
using TeachingMaterials.Core.Extraction;
using TeachingMaterials.Core.Model;

namespace TeachingMaterials.Core.Tests;

public sealed class ExerciseTests
{
    private static DocumentAnalysis Analyze(string path, string text)
    {
        return DocumentAnalyzer.Analyze(path, FileKind.Word, new ExtractedText { Text = text });
    }

    [Fact]
    public void Past_simple_from_the_exercise_without_its_name()
    {
        const string text = """
            Put the verbs in brackets in the correct form.
            1. I ________ (visit) my grandma yesterday.
            2. We ________ (go) to the cinema last weekend.
            3. She ________ (not watch) TV last night.
            4. They ________ (buy) a new car two years ago.
            5. He ________ (play) football last Saturday.
            """;
        var analysis = Analyze("worksheets/unit 4.docx", text);
        Assert.Contains("past-simple", analysis.Topics);
        Assert.True(analysis.TopicHits.Single(h => h.Id == "past-simple").FromExercises);
        Assert.Contains(MaterialType.Grammar, analysis.Types);
        Assert.Contains("gap-fill", analysis.Exercises);
    }

    [Fact]
    public void Articles_and_quantifiers_from_options()
    {
        const string text = """
            Choose the correct word.
            1. I've got (a / an / the) apple.
            2. Is there (a / an / the) university in your town?
            3. (A / An / The) sun is hot.
            4. She is (a / an / the) engineer.
            5. There isn't (much / many) milk.
            """;
        var analysis = Analyze("ws.docx", text);
        Assert.Contains("articles", analysis.Topics);
        Assert.DoesNotContain("countable", analysis.Topics);
    }

    [Fact]
    public void Present_perfect_and_past_simple_both_found()
    {
        const string text = """
            1. I ____ (live) here since 2010.
            2. Have you ____ (be) to London yet?
            3. She ____ (already / finish) her homework.
            4. We ____ (see) that film last week.
            5. He ____ (lose) his keys yesterday.
            6. They ____ (move) to Brno two years ago.
            7. I ____ (never / eat) sushi so far.
            """;
        var topics = Analyze("ws.docx", text).Topics;
        Assert.Contains("present-perfect", topics);
        Assert.Contains("past-simple", topics);
    }

    [Theory]
    [InlineData("Use the word given in capitals at the end of some of the lines to form a word that fits in the gap.", "word-formation")]
    [InlineData("Complete the second sentence so that it has a similar meaning to the first sentence, using the word given.", "key-word")]
    [InlineData("For questions 1-8, read the text below and decide which answer (A, B, C or D) best fits each gap.", "mc-cloze")]
    [InlineData("Think of the word which best fits each gap. Use only one word in each gap.", "open-cloze")]
    [InlineData("Six sentences have been removed from the article. Choose from the sentences A-G.", "gapped-text")]
    [InlineData("Read the sentences. Are they true or false?", "true-false")]
    [InlineData("Put the words in the correct order to make questions.", "word-order")]
    public void Exercise_format_from_the_instructions(string rubric, string format)
    {
        Assert.Contains(format, Analyze("ws.docx", rubric + "\nSome text follows here.").Exercises);
    }

    [Fact]
    public void Exam_part_maps_to_its_format()
    {
        var analysis = Analyze("Exams/FCE/Use of English part 4.pdf", "Some sentences.");
        Assert.Equal("Use of English Part 4", analysis.ExamPart);
        Assert.Contains("key-word", analysis.Exercises);
        Assert.Contains("cambridge-fce", analysis.Topics);
        Assert.Contains(MaterialType.ExamPrep, analysis.Types);

        var ket = Analyze("KET/Reading part 5.docx", "");
        Assert.Contains("open-cloze", ket.Exercises);
    }

    [Fact]
    public void Story_in_the_text_is_not_a_writing_format()
    {
        var analysis = Analyze("reading.docx", Samples.A2Story + "\nThis story is about my email and a letter from my friend.");
        Assert.DoesNotContain("story", analysis.Exercises);
        Assert.DoesNotContain("email", analysis.Exercises);
    }
}
