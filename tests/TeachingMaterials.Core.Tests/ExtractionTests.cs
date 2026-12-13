using TeachingMaterials.Core.Extraction;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace TeachingMaterials.Core.Tests;

public sealed class ExtractionTests
{
    [Fact]
    public void Docx_paragraphs_and_title()
    {
        using var folder = new TempFolder();
        var path = folder.Docx("a.docx", ["Past simple", "Yesterday I went to school."], title: "Unit 3 test");
        var result = TextExtractor.Extract(path);
        Assert.Contains("Past simple\n", result.Text.Replace("\r", "", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Contains("Yesterday I went to school.", result.Text, StringComparison.Ordinal);
        Assert.Equal("Unit 3 test", result.Title);
        Assert.Equal(2, result.PageCount);
    }

    [Fact]
    public void Pptx_slides_in_order()
    {
        using var folder = new TempFolder();
        var path = folder.Pptx("p.pptx", Enumerable.Range(1, 11).Select(i => $"Slide number {i}"));
        var text = TextExtractor.Extract(path).Text;
        Assert.True(text.IndexOf("Slide number 2", StringComparison.Ordinal) < text.IndexOf("Slide number 10", StringComparison.Ordinal));
    }

    [Fact]
    public void Odt_text()
    {
        using var folder = new TempFolder();
        var path = folder.Odt("o.odt", ["Hello", "World"]);
        Assert.Contains("World", TextExtractor.Extract(path).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Rtf_text()
    {
        using var folder = new TempFolder();
        var path = folder.File("r.rtf", @"{\rtf1\ansi{\fonttbl{\f0 Arial;}}{\*\generator Test;}\f0 Caf\'e9 menu\par Second line \u269?x\par}");
        var text = TextExtractor.Extract(path).Text;
        Assert.Contains("Café menu", text, StringComparison.Ordinal);
        Assert.Contains("Second line č", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Arial", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Test;", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Html_text_without_scripts()
    {
        var result = TextExtractor.Html("<html><head><title>Quiz</title><script>var x=1;</script></head><body><p>Fish &amp; chips</p></body></html>");
        Assert.Equal("Quiz", result.Title);
        Assert.Contains("Fish & chips", result.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("var x", result.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Pdf_text()
    {
        using var folder = new TempFolder();
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        var page = builder.AddPage(UglyToad.PdfPig.Content.PageSize.A4);
        page.AddText("Animals bingo for kids", 12, new UglyToad.PdfPig.Core.PdfPoint(50, 700), font);
        var path = folder.Full("b.pdf");
        File.WriteAllBytes(path, builder.Build());
        var result = TextExtractor.Extract(path);
        Assert.Contains("Animals bingo", result.Text, StringComparison.Ordinal);
        Assert.Equal(1, result.PageCount);
    }

    [Fact]
    public void Google_doc_link()
    {
        using var folder = new TempFolder();
        var path = folder.File("g.gdoc", """{"":"WARNING!","doc_id":"1AbCdEfGhIjKlMnOpQrStUv","email":"x"}""");
        Assert.Equal("https://docs.google.com/document/d/1AbCdEfGhIjKlMnOpQrStUv/edit", TextExtractor.Extract(path).Url);
    }

    [Fact]
    public void Damaged_docx_throws_extraction_exception()
    {
        using var folder = new TempFolder();
        var path = folder.File("bad.docx", "not a zip");
        Assert.Throws<ExtractionException>(() => TextExtractor.Extract(path));
    }

    [Fact]
    public void Text_files_in_utf8_and_latin1()
    {
        using var folder = new TempFolder();
        var utf8 = folder.File("u.txt", "Žluťoučký kůň");
        Assert.Equal("Žluťoučký kůň", TextExtractor.Extract(utf8).Text);
        var latin = folder.Full("l.txt");
        File.WriteAllBytes(latin, [0x43, 0x61, 0x66, 0xE9]);
        Assert.Equal("Café", TextExtractor.Extract(latin).Text);
    }
}
