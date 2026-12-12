using System.IO.Compression;
using System.Text;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Knowledge;
using GhaylAI.Modules.Knowledge.Services;
using Microsoft.Extensions.Options;
using Shouldly;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;
using Xunit;

namespace Knowledge.Tests;

public sealed class ExtractionAndRetrievalTests
{
    [Fact]
    public void Arabic_normalization_matches_diacritics_hamza_and_both_digit_forms()
    {
        LexicalKnowledgeRetriever.Normalize("إِجَازَة ١٢ ۱۲").ShouldBe("اجازة 12 12");
        var terms = LexicalKnowledgeRetriever.Tokens("مدة الإجازة ١٢").ToHashSet(StringComparer.Ordinal);
        LexicalKnowledgeRetriever.Score(terms, "مدة الاجازة هي 12 يوم عمل", "لائحة الإجازة").ShouldBeGreaterThan(0);
    }

    [Fact]
    public void Unrelated_text_is_not_treated_as_evidence()
    {
        var terms = LexicalKnowledgeRetriever.Tokens("retention period records").ToHashSet(StringComparer.Ordinal);
        LexicalKnowledgeRetriever.Score(terms, "Employee travel allowance is 25 rials.", "Travel").ShouldBe(0);
    }

    [Fact]
    public async Task Docx_returns_paragraph_provenance_without_invented_pages()
    {
        using var archive = WordDocument("<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body><w:p><w:r><w:t>مدة الا</w:t></w:r><w:r><w:t>حتفاظ ٧ سنوات.</w:t></w:r></w:p></w:body></w:document>");
        var sections = await new DocumentExtractor(Options.Create(new KnowledgeOptions())).ExtractAsync(archive, "policy.docx", CancellationToken.None);
        sections.Single().Text.ShouldBe("مدة الاحتفاظ ٧ سنوات.");
        sections.Single().PageNumber.ShouldBeNull();
        sections.Single().Section.ShouldContain("paragraph 1");
    }

    [Fact]
    public async Task Docx_external_entities_are_rejected_without_resolution()
    {
        using var archive = WordDocument("<!DOCTYPE document [<!ENTITY external SYSTEM 'https://example.invalid/private'>]><w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body><w:p><w:r><w:t>&external;</w:t></w:r></w:p></w:body></w:document>");
        await Should.ThrowAsync<CustomException>(() => new DocumentExtractor(Options.Create(new KnowledgeOptions()))
            .ExtractAsync(archive, "policy.docx", CancellationToken.None));
    }

    [Fact]
    public async Task Text_pdf_retains_the_real_page_number()
    {
        using var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        builder.AddPage(595, 842);
        builder.AddPage(595, 842).AddText("Records retention is 7 years.", 12, new PdfPoint(50, 700), font);
        using var stream = new MemoryStream(builder.Build());
        var sections = await new DocumentExtractor(Options.Create(new KnowledgeOptions())).ExtractAsync(stream, "policy.PDF", CancellationToken.None);
        sections.Single().Text.ShouldContain("Records retention is 7 years.");
        sections.Single().PageNumber.ShouldBe(2);
    }

    [Fact]
    public async Task Image_only_pdf_is_rejected_as_requiring_OCR()
    {
        using var builder = new PdfDocumentBuilder();
        byte[] pixel = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGP4//8/AAX+Av4N70a4AAAAAElFTkSuQmCC");
        builder.AddPage(595, 842).AddPng(pixel, new PdfRectangle(10, 10, 100, 100));
        using var stream = new MemoryStream(builder.Build());
        var exception = await Should.ThrowAsync<CustomException>(() => new DocumentExtractor(Options.Create(new KnowledgeOptions()))
            .ExtractAsync(stream, "scan.pdf", CancellationToken.None));
        exception.Message.ShouldContain("OCR");
    }

    [Fact]
    public async Task Invalid_utf8_is_not_silently_replaced()
    {
        using var stream = new MemoryStream([0xff, 0x00, 0xff]);
        await Should.ThrowAsync<CustomException>(() => new DocumentExtractor(Options.Create(new KnowledgeOptions()))
            .ExtractAsync(stream, "policy.txt", CancellationToken.None));
    }

    [Fact]
    public async Task Upload_limit_is_checked_while_reading()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("This document exceeds the configured limit."));
        await Should.ThrowAsync<CustomException>(() => new DocumentExtractor(Options.Create(new KnowledgeOptions { MaxUploadBytes = 8 }))
            .ExtractAsync(stream, "policy.txt", CancellationToken.None));
    }

    [Fact]
    public async Task Markdown_structure_stays_with_its_body_and_keeps_section_provenance()
    {
        const string text = "# Purchase policy\n\n<a id=\"thresholds\"></a>\n\n## Quote requirements\n\nPurchases above 1500 require three quotes.";
        var sections = await ExtractMarkdownAsync(text);
        sections.ShouldHaveSingleItem();
        sections.Single().Text.ShouldBe(text);
        sections.Single().Section.ShouldBe("Quote requirements · paragraph 4");
        sections.Single().PageNumber.ShouldBeNull();
    }

    [Fact]
    public async Task Markdown_heading_only_document_is_preserved_instead_of_silently_emptied()
    {
        const string text = "# Policy index\n\n<a name='schedule'></a>\n\n## Schedule";
        var sections = await ExtractMarkdownAsync(text);
        sections.ShouldHaveSingleItem();
        sections.Single().Text.ShouldBe(text);
        sections.Single().Section.ShouldBe("Schedule · paragraph 3");
    }

    [Theory]
    [InlineData("# Evaluation\n\n| Criterion | Weight |\n|---|---:|\n| Price | 40% |\n| Quality | 60% |", "Evaluation")]
    [InlineData("## Instructions\nThe first instruction.\nThe second instruction.", "Instructions")]
    public async Task Markdown_multiline_tables_and_paragraphs_retain_their_source_text(string text, string heading)
    {
        var sections = await ExtractMarkdownAsync(text);
        sections.ShouldHaveSingleItem();
        sections.Single().Text.ShouldBe(text);
        sections.Single().Section.ShouldStartWith(heading);
    }

    [Fact]
    public async Task Markdown_fenced_code_does_not_change_section_or_consume_literal_anchors_as_structure()
    {
        const string text = "# Guide\n\n```markdown\n\n# This is code\n\n<a id=\"literal\"></a>\n\n```\n\nOperational rule.";
        var sections = await ExtractMarkdownAsync(text);
        string.Join("\n\n", sections.Select(section => section.Text)).ShouldBe(text);
        sections.All(section => section.Section.StartsWith("Guide ·", StringComparison.Ordinal)).ShouldBeTrue();
        sections.Any(section => section.Text == "<a id=\"literal\"></a>").ShouldBeTrue();
    }

    [Fact]
    public async Task Markdown_metadata_values_and_nonempty_links_are_not_discarded()
    {
        const string text = "# Policy\n\nDocument ID: ABC-1\n\nEffective: 2026-12-01\n\n<a href=\"https://example.invalid\">Reference label</a>\n\nActual policy rule.";
        var sections = await ExtractMarkdownAsync(text);
        string.Join("\n\n", sections.Select(section => section.Text)).ShouldBe(text);
        sections.Count.ShouldBe(4);
        sections[0].Text.ShouldContain("Document ID: ABC-1");
        sections[1].Text.ShouldBe("Effective: 2026-12-01");
        sections[2].Text.ShouldContain("Reference label");
    }

    private static async Task<IReadOnlyList<ExtractedSection>> ExtractMarkdownAsync(string text)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
        return await new DocumentExtractor(Options.Create(new KnowledgeOptions())).ExtractAsync(stream, "policy.md", CancellationToken.None);
    }

    private static MemoryStream WordDocument(string xml)
    {
        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry("word/document.xml");
            using var writer = new StreamWriter(entry.Open());
            writer.Write(xml);
        }
        stream.Position = 0;
        return stream;
    }
}

