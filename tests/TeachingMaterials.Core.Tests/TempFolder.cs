using System.IO.Compression;
using System.Text;

namespace TeachingMaterials.Core.Tests;

/// <summary>A temporary folder with helpers that write small but real documents.</summary>
internal sealed class TempFolder : IDisposable
{
    public TempFolder()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "tm-tests-" + Guid.NewGuid().ToString("N")[..10]);
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string File(string relative, string content)
    {
        var full = Full(relative);
        System.IO.File.WriteAllText(full, content);
        return full;
    }

    public string Full(string relative)
    {
        var full = System.IO.Path.Combine(Path, relative.Replace('/', System.IO.Path.DirectorySeparatorChar));
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        return full;
    }

    /// <summary>A minimal .docx: one w:p per paragraph, optional dc:title.</summary>
    public string Docx(string relative, IEnumerable<string> paragraphs, string? title = null)
    {
        var body = new StringBuilder();
        foreach (var p in paragraphs)
        {
            body.Append("<w:p><w:pPr><w:tabs><w:tab w:val=\"left\" w:pos=\"720\"/></w:tabs></w:pPr><w:r><w:t xml:space=\"preserve\">")
                .Append(System.Security.SecurityElement.Escape(p)).Append("</w:t></w:r></w:p>");
        }

        return Zip(relative, new()
        {
            ["[Content_Types].xml"] = "<?xml version=\"1.0\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"/>",
            ["word/document.xml"] = $"<?xml version=\"1.0\"?><w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body>{body}</w:body></w:document>",
            ["docProps/core.xml"] = $"<?xml version=\"1.0\"?><cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\"><dc:title>{title}</dc:title></cp:coreProperties>",
            ["docProps/app.xml"] = "<?xml version=\"1.0\"?><Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/extended-properties\"><Pages>2</Pages></Properties>",
        });
    }

    /// <summary>A minimal .pptx with one slide per text.</summary>
    public string Pptx(string relative, IEnumerable<string> slides)
    {
        var parts = new Dictionary<string, string>();
        var i = 0;
        foreach (var slide in slides)
        {
            i++;
            parts[$"ppt/slides/slide{i}.xml"] = $"<?xml version=\"1.0\"?><p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"><p:cSld><p:spTree><p:sp><p:txBody><a:p><a:r><a:t>{System.Security.SecurityElement.Escape(slide)}</a:t></a:r></a:p></p:txBody></p:sp></p:spTree></p:cSld></p:sld>";
        }

        return Zip(relative, parts);
    }

    public string Odt(string relative, IEnumerable<string> paragraphs)
    {
        var body = string.Concat(paragraphs.Select(p => $"<text:p>{System.Security.SecurityElement.Escape(p)}</text:p>"));
        return Zip(relative, new()
        {
            ["mimetype"] = "application/vnd.oasis.opendocument.text",
            ["content.xml"] = $"<?xml version=\"1.0\"?><office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\"><office:body><office:text>{body}</office:text></office:body></office:document-content>",
        });
    }

    private string Zip(string relative, Dictionary<string, string> parts)
    {
        var full = Full(relative);
        using var stream = System.IO.File.Create(full);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create);
        foreach (var (name, content) in parts)
        {
            using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
            writer.Write(content);
        }

        return full;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
