namespace TeachingMaterials.Core.Model;

/// <summary>The kind of file, used for the format filter and to pick a text extractor.</summary>
public enum FileKind
{
    Word,
    Pdf,
    Presentation,
    Spreadsheet,
    Text,
    Web,
    GoogleDoc,
    GoogleSlides,
    GoogleSheet,
    Image,
    Audio,
    Video,
    Other,
}

/// <summary>Maps file extensions to <see cref="FileKind"/>.</summary>
public static class FileKinds
{
    private static readonly Dictionary<string, FileKind> ByExtension = new(StringComparer.OrdinalIgnoreCase)
    {
        [".docx"] = FileKind.Word,
        [".docm"] = FileKind.Word,
        [".dotx"] = FileKind.Word,
        [".dotm"] = FileKind.Word,
        [".doc"] = FileKind.Word,
        [".dot"] = FileKind.Word,
        [".odt"] = FileKind.Word,
        [".ott"] = FileKind.Word,
        [".rtf"] = FileKind.Word,
        [".pdf"] = FileKind.Pdf,
        [".pptx"] = FileKind.Presentation,
        [".pptm"] = FileKind.Presentation,
        [".ppsx"] = FileKind.Presentation,
        [".potx"] = FileKind.Presentation,
        [".ppt"] = FileKind.Presentation,
        [".pps"] = FileKind.Presentation,
        [".odp"] = FileKind.Presentation,
        [".xlsx"] = FileKind.Spreadsheet,
        [".xlsm"] = FileKind.Spreadsheet,
        [".xls"] = FileKind.Spreadsheet,
        [".ods"] = FileKind.Spreadsheet,
        [".csv"] = FileKind.Spreadsheet,
        [".txt"] = FileKind.Text,
        [".md"] = FileKind.Text,
        [".htm"] = FileKind.Web,
        [".html"] = FileKind.Web,
        [".gdoc"] = FileKind.GoogleDoc,
        [".gslides"] = FileKind.GoogleSlides,
        [".gsheet"] = FileKind.GoogleSheet,
        [".jpg"] = FileKind.Image,
        [".jpeg"] = FileKind.Image,
        [".png"] = FileKind.Image,
        [".gif"] = FileKind.Image,
        [".webp"] = FileKind.Image,
        [".mp3"] = FileKind.Audio,
        [".wav"] = FileKind.Audio,
        [".m4a"] = FileKind.Audio,
        [".ogg"] = FileKind.Audio,
        [".mp4"] = FileKind.Video,
        [".mov"] = FileKind.Video,
        [".avi"] = FileKind.Video,
        [".mkv"] = FileKind.Video,
        [".webm"] = FileKind.Video,
    };

    /// <summary>The kind of the file, or null when the extension is not cataloged at all.</summary>
    public static FileKind? Of(string path)
    {
        return ByExtension.TryGetValue(Path.GetExtension(path), out var kind) ? kind : null;
    }

    /// <summary>Images, audio and video: cataloged by name and folder only (their content is not read).</summary>
    public static bool IsMedia(FileKind kind)
    {
        return kind is FileKind.Image or FileKind.Audio or FileKind.Video;
    }

    /// <summary>Native Google files: on disk only a link, the content is on Google's servers.</summary>
    public static bool IsGoogle(FileKind kind)
    {
        return kind is FileKind.GoogleDoc or FileKind.GoogleSlides or FileKind.GoogleSheet;
    }
}
