using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using TeachingMaterials.Core.Model;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace TeachingMaterials.Core.Extraction;

/// <summary>Reads the plain text of office documents, PDFs and text files. Offline, no external programs.</summary>
public static partial class TextExtractor
{
    /// <summary>Longer texts are cut: the start of a document is enough to analyze and search it.</summary>
    public const int MaxChars = 200_000;

    /// <summary>Reads the text of <paramref name="path"/>. Media files give an empty text.</summary>
    /// <exception cref="ExtractionException">The file is damaged, encrypted or not in the expected format.</exception>
    public static ExtractedText Extract(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var kind = FileKinds.Of(path);
        var extension = Path.GetExtension(path).ToLowerInvariant();
        try
        {
            var result = extension switch
            {
                ".docx" or ".docm" or ".dotx" or ".dotm" => Docx(path),
                ".pptx" or ".pptm" or ".ppsx" or ".potx" => Pptx(path),
                ".xlsx" or ".xlsm" => Xlsx(path),
                ".odt" or ".ott" or ".odp" or ".ods" => OpenDocument(path),
                ".rtf" => new ExtractedText { Text = Rtf.ToText(ReadText(path)) },
                ".pdf" => Pdf(path),
                ".txt" or ".md" or ".csv" => new ExtractedText { Text = ReadText(path) },
                ".htm" or ".html" => Html(ReadText(path)),
                ".doc" or ".dot" or ".ppt" or ".pps" or ".xls" => LegacyBinary.Extract(path),
                ".gdoc" or ".gslides" or ".gsheet" => GoogleLink(path, kind!.Value),
                _ => ExtractedText.Empty,
            };
            return result.Text.Length > MaxChars ? result with { Text = result.Text[..MaxChars] } : result;
        }
        catch (Exception ex) when (ex is InvalidDataException or XmlException or JsonException or DecoderFallbackException
                                       or UglyToad.PdfPig.Core.PdfDocumentFormatException or InvalidOperationException
                                       or ArgumentException or IndexOutOfRangeException or NullReferenceException)
        {
            throw new ExtractionException(ex.Message, ex);
        }
    }

    // ---- Office Open XML -------------------------------------------------------------------------------------

    private static ExtractedText Docx(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        var text = new StringBuilder();
        AppendWordXml(zip.GetEntry("word/document.xml"), text);
        foreach (var part in zip.Entries.Where(e => e.FullName.StartsWith("word/header", StringComparison.Ordinal)
                                                    || e.FullName.StartsWith("word/footer", StringComparison.Ordinal)
                                                    || e.FullName is "word/footnotes.xml" or "word/endnotes.xml"))
        {
            AppendWordXml(part, text);
        }

        var (title, pages) = OfficeProperties(zip, "Pages");
        return new ExtractedText { Text = text.ToString(), Title = title, PageCount = pages };
    }

    private static ExtractedText Pptx(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        var text = new StringBuilder();
        foreach (var slide in NumberedParts(zip, "ppt/slides/slide"))
        {
            AppendDrawingXml(slide, text);
            text.AppendLine();
        }

        // Speaker notes often hold the teacher's instructions.
        foreach (var notes in NumberedParts(zip, "ppt/notesSlides/notesSlide"))
        {
            AppendDrawingXml(notes, text);
        }

        var (title, slides) = OfficeProperties(zip, "Slides");
        return new ExtractedText { Text = text.ToString(), Title = title, PageCount = slides };
    }

    private static ExtractedText Xlsx(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        var text = new StringBuilder();
        // Most cell texts are in the shared strings; inline strings are in the sheets.
        AppendElements(zip.GetEntry("xl/sharedStrings.xml"), text, "si", "t");
        foreach (var sheet in NumberedParts(zip, "xl/worksheets/sheet"))
        {
            AppendElements(sheet, text, "is", "t");
        }

        var (title, _) = OfficeProperties(zip, "Pages");
        return new ExtractedText { Text = text.ToString(), Title = title };
    }

    /// <summary>Word XML: w:t is text, w:tab a tab, w:br/w:cr a line break, w:p ends a paragraph (DrawingML a:t/a:p/a:br alike).</summary>
    private static void AppendWordXml(ZipArchiveEntry? entry, StringBuilder text)
    {
        AppendElements(entry, text, "p", "t", lineBreaks: true);
        text.AppendLine();
    }

    private static void AppendDrawingXml(ZipArchiveEntry entry, StringBuilder text)
    {
        AppendWordXml(entry, text);
    }

    /// <summary>
    /// Appends the text inside every <paramref name="textElement"/>, with a line break after each
    /// <paramref name="blockElement"/>. Reads node by node so no sibling element is skipped.
    /// </summary>
    private static void AppendElements(ZipArchiveEntry? entry, StringBuilder text, string blockElement, string textElement, bool lineBreaks = false)
    {
        if (entry is null)
        {
            return;
        }

        using var stream = entry.Open();
        using var reader = XmlReader.Create(stream, SafeXml);
        var inText = 0;
        while (reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element when reader.LocalName == textElement:
                    if (!reader.IsEmptyElement)
                    {
                        inText++;
                    }

                    break;
                case XmlNodeType.EndElement when reader.LocalName == textElement:
                    inText = Math.Max(0, inText - 1);
                    break;
                case XmlNodeType.Text or XmlNodeType.SignificantWhitespace or XmlNodeType.Whitespace or XmlNodeType.CDATA when inText > 0:
                    text.Append(reader.Value);
                    break;
                case XmlNodeType.Element when lineBreaks && reader.LocalName == "tab":
                    text.Append('\t');
                    break;
                case XmlNodeType.Element when lineBreaks && reader.LocalName is "br" or "cr":
                    text.AppendLine();
                    break;
                case XmlNodeType.EndElement when reader.LocalName == blockElement:
                    text.AppendLine();
                    break;
            }
        }
    }

    /// <summary>Parts like slide1.xml, slide2.xml … slide10.xml in numeric order.</summary>
    private static IEnumerable<ZipArchiveEntry> NumberedParts(ZipArchive zip, string prefix)
    {
        return zip.Entries
            .Where(e => e.FullName.StartsWith(prefix, StringComparison.Ordinal) && e.FullName.EndsWith(".xml", StringComparison.Ordinal))
            .Select(e => (Entry: e, Number: int.TryParse(e.FullName[prefix.Length..^4], out var n) ? n : int.MaxValue))
            .OrderBy(p => p.Number)
            .Select(p => p.Entry);
    }

    /// <summary>dc:title from docProps/core.xml and a count (Pages/Slides) from docProps/app.xml.</summary>
    private static (string? Title, int? Count) OfficeProperties(ZipArchive zip, string countElement)
    {
        string? title = null;
        int? count = null;
        if (zip.GetEntry("docProps/core.xml") is { } core)
        {
            title = FirstElement(core, "title");
        }

        if (zip.GetEntry("docProps/app.xml") is { } app && int.TryParse(FirstElement(app, countElement), out var n) && n > 0)
        {
            count = n;
        }

        return (string.IsNullOrWhiteSpace(title) ? null : title.Trim(), count);
    }

    private static string? FirstElement(ZipArchiveEntry entry, string localName)
    {
        using var stream = entry.Open();
        using var reader = XmlReader.Create(stream, SafeXml);
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == localName && !reader.IsEmptyElement)
            {
                return reader.ReadElementContentAsString();
            }
        }

        return null;
    }

    // ---- OpenDocument -----------------------------------------------------------------------------------------

    private static ExtractedText OpenDocument(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        var text = new StringBuilder();
        if (zip.GetEntry("content.xml") is { } content)
        {
            using var stream = content.Open();
            using var reader = XmlReader.Create(stream, SafeXml);
            while (reader.Read())
            {
                switch (reader.NodeType)
                {
                    case XmlNodeType.Text or XmlNodeType.SignificantWhitespace:
                        text.Append(reader.Value);
                        break;
                    case XmlNodeType.Element when reader.LocalName is "tab":
                        text.Append('\t');
                        break;
                    case XmlNodeType.Element when reader.LocalName is "s":
                        text.Append(' ');
                        break;
                    case XmlNodeType.Element when reader.LocalName is "line-break":
                        text.AppendLine();
                        break;
                    case XmlNodeType.EndElement when reader.LocalName is "p" or "h":
                        text.AppendLine();
                        break;
                }
            }
        }

        string? title = null;
        int? pages = null;
        if (zip.GetEntry("meta.xml") is { } meta)
        {
            title = FirstElement(meta, "title");
            using var stream = meta.Open();
            using var reader = XmlReader.Create(stream, SafeXml);
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "document-statistic")
                {
                    var value = reader.GetAttribute("page-count", "urn:oasis:names:tc:opendocument:xmlns:meta:1.0");
                    if (int.TryParse(value, out var n) && n > 0)
                    {
                        pages = n;
                    }
                }
            }
        }

        return new ExtractedText { Text = text.ToString(), Title = string.IsNullOrWhiteSpace(title) ? null : title.Trim(), PageCount = pages };
    }

    // ---- PDF --------------------------------------------------------------------------------------------------

    private static ExtractedText Pdf(string path)
    {
        using var document = PdfDocument.Open(path);
        var text = new StringBuilder();
        foreach (var page in document.GetPages())
        {
            text.AppendLine(ContentOrderTextExtractor.GetText(page));
            text.AppendLine();
            if (text.Length > MaxChars)
            {
                break;
            }
        }

        var title = document.Information.Title;
        return new ExtractedText { Text = text.ToString(), Title = string.IsNullOrWhiteSpace(title) ? null : title.Trim(), PageCount = document.NumberOfPages };
    }

    // ---- Text and HTML ----------------------------------------------------------------------------------------

    /// <summary>Reads a text file: UTF-8 (with or without BOM) or UTF-16 with BOM, otherwise Windows-1252/Latin-1.</summary>
    internal static string ReadText(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length >= 2 && ((bytes[0] == 0xFF && bytes[1] == 0xFE) || (bytes[0] == 0xFE && bytes[1] == 0xFF)))
        {
            using var reader = new StreamReader(new MemoryStream(bytes), detectEncodingFromByteOrderMarks: true);
            return reader.ReadToEnd();
        }

        try
        {
            var text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
            return text.Length > 0 && text[0] == '﻿' ? text[1..] : text;
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(bytes);
        }
    }

    internal static ExtractedText Html(string html)
    {
        var titleMatch = HtmlTitle().Match(html);
        var body = HtmlDrop().Replace(html, " ");
        body = HtmlBlock().Replace(body, "\n");
        body = HtmlTag().Replace(body, " ");
        body = WebUtility.HtmlDecode(body);
        var title = titleMatch.Success ? WebUtility.HtmlDecode(titleMatch.Groups[1].Value).Trim() : null;
        return new ExtractedText { Text = body, Title = string.IsNullOrWhiteSpace(title) ? null : title };
    }

    [GeneratedRegex(@"<title[^>]*>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex HtmlTitle();

    [GeneratedRegex(@"<(script|style|head)\b.*?</\1\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex HtmlDrop();

    [GeneratedRegex(@"<(br|/p|/div|/li|/h[1-6]|/tr)\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex HtmlBlock();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex HtmlTag();

    // ---- Google Drive links -----------------------------------------------------------------------------------

    /// <summary>
    /// Google Drive for desktop (and ChromeOS) shows native Google files as small JSON files with the document id.
    /// The content itself is only on Google's servers, so only the link is read.
    /// </summary>
    private static ExtractedText GoogleLink(string path, FileKind kind)
    {
        var info = new FileInfo(path);
        if (info.Length is 0 or > 64 * 1024)
        {
            return ExtractedText.Empty;
        }

        using var json = JsonDocument.Parse(File.ReadAllText(path));
        var root = json.RootElement;
        if (root.TryGetProperty("url", out var url) && url.ValueKind == JsonValueKind.String && Uri.TryCreate(url.GetString(), UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps)
        {
            return new ExtractedText { Url = uri.ToString() };
        }

        if (root.TryGetProperty("doc_id", out var id) && id.ValueKind == JsonValueKind.String && GoogleId().IsMatch(id.GetString()!))
        {
            var app = kind switch
            {
                FileKind.GoogleSlides => "presentation",
                FileKind.GoogleSheet => "spreadsheets",
                _ => "document",
            };
            return new ExtractedText { Url = $"https://docs.google.com/{app}/d/{id.GetString()}/edit" };
        }

        return ExtractedText.Empty;
    }

    [GeneratedRegex("^[A-Za-z0-9_-]{10,100}$")]
    private static partial Regex GoogleId();

    private static readonly XmlReaderSettings SafeXml = new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
    };
}
