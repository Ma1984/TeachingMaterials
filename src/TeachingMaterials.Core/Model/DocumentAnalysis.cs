namespace TeachingMaterials.Core.Model;

/// <summary>Where the level of a document came from.</summary>
public enum LevelSource
{
    /// <summary>No level could be determined.</summary>
    None,

    /// <summary>The file or folder name says it (e.g. "B1", "Pre-intermediate", "PET").</summary>
    Path,

    /// <summary>The document says it near its start (e.g. "Level: A2").</summary>
    Text,

    /// <summary>Estimated from the vocabulary and sentence length.</summary>
    Vocabulary,
}

/// <summary>The automatic analysis of one document. Recomputed when the file or the analyzer changes.</summary>
public sealed class DocumentAnalysis
{
    public int AnalyzerVersion { get; set; }

    /// <summary>ISO 639-1 code of the main language ("en", "cs", …), or null when unknown.</summary>
    public string? Language { get; set; }

    /// <summary>Other languages with a noticeable share, e.g. Czech instructions in an English worksheet.</summary>
    public List<string> OtherLanguages { get; set; } = [];

    public CefrLevel? Level { get; set; }

    /// <summary>Upper end of a range (A2–B1), or null for a single level.</summary>
    public CefrLevel? LevelMax { get; set; }

    public LevelSource LevelSource { get; set; }

    /// <summary>0–1: how sure the estimate is.</summary>
    public double LevelConfidence { get; set; }

    /// <summary>Shares of word occurrences per level A1…C2, plus a seventh share for words not in the word list.</summary>
    public double[] LevelProfile { get; set; } = [];

    public List<MaterialType> Types { get; set; } = [];

    /// <summary>Topic ids (see <see cref="Analysis.Topics"/>).</summary>
    public List<string> Topics { get; set; } = [];

    public List<string> Keywords { get; set; } = [];

    public string? Title { get; set; }

    /// <summary>The start of the text, for the detail panel.</summary>
    public string? Excerpt { get; set; }

    public int WordCount { get; set; }

    public int? PageCount { get; set; }

    public double AverageSentenceLength { get; set; }

    /// <summary>Short notes on why the level/types were chosen (English, technical).</summary>
    public List<string> Evidence { get; set; } = [];
}
