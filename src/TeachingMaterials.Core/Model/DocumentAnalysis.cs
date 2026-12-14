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

    /// <summary>What decided the level: the name or text that states it ("B1", "Pre-intermediate", "Level: A2").</summary>
    public string? LevelMarker { get; set; }

    /// <summary>The file or folder name that states the level (for <see cref="LevelSource.Path"/>).</summary>
    public string? LevelMarkerIn { get; set; }

    /// <summary>The level estimated from the content alone (also when the name states one), or null for too little English text.</summary>
    public CefrLevel? ContentLevel { get; set; }

    /// <summary>The content estimate as a number: 0 ≈ A1 … 5 ≈ C2.</summary>
    public double? ContentScore { get; set; }

    /// <summary>Types found in the file or folder names (the others come from the text or the format).</summary>
    public List<MaterialType> TypesFromName { get; set; } = [];

    /// <summary>Shares of word occurrences per level A1…C2, plus a seventh share for words not in the word list.</summary>
    public double[] LevelProfile { get; set; } = [];

    public List<MaterialType> Types { get; set; } = [];

    /// <summary>Topic ids (see <see cref="Analysis.Topics"/>).</summary>
    public List<string> Topics { get; set; } = [];

    /// <summary>Why each topic was chosen, in the order of <see cref="Topics"/>.</summary>
    public List<TopicHit> TopicHits { get; set; } = [];

    /// <summary>Exercise formats found (ids of <see cref="Analysis.ExerciseFormats"/>): gap fill, matching, word formation…</summary>
    public List<string> Exercises { get; set; } = [];

    /// <summary>The exam part named in the file name or heading, e.g. "Reading Part 4".</summary>
    public string? ExamPart { get; set; }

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

/// <summary>Why a topic was found: its name in the file or folder name, or words in the text.</summary>
public sealed class TopicHit
{
    public string Id { get; set; } = "";

    public bool FromName { get; set; }

    /// <summary>Found from the exercises (verb forms and options around the gaps), not from the topic's name.</summary>
    public bool FromExercises { get; set; }

    /// <summary>Matches in the text.</summary>
    public int Count { get; set; }

    /// <summary>Some of the words that matched.</summary>
    public List<string> Words { get; set; } = [];

    public double Score { get; set; }
}
