namespace TeachingMaterials.Core.Extraction;

/// <summary>The text read from a file.</summary>
public sealed record ExtractedText
{
    public string Text { get; init; } = "";

    /// <summary>Title from the document properties, when set.</summary>
    public string? Title { get; init; }

    public int? PageCount { get; init; }

    /// <summary>Web address of a native Google file.</summary>
    public string? Url { get; init; }

    /// <summary>True when the text is a best-effort guess (old binary Word/PowerPoint/Excel formats).</summary>
    public bool Approximate { get; init; }

    public static ExtractedText Empty { get; } = new();
}

/// <summary>A file whose text could not be read (damaged, encrypted, not what its extension says).</summary>
public sealed class ExtractionException(string message, Exception? inner = null) : Exception(message, inner);
