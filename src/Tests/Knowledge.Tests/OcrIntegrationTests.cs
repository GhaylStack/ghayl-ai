using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Knowledge.Services;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Shouldly;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;
using Xunit;

namespace Knowledge.Tests;

public sealed class OcrIntegrationTests
{
    [Fact]
    public async Task Mixed_PDF_retains_embedded_text_and_original_OCR_page_numbers()
    {
        using var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        builder.AddPage(595, 842);
        builder.AddPage(595, 842).AddText("Embedded text remains unchanged.", 12, new PdfPoint(30, 700), font);
        builder.AddPage(595, 842).AddPng(OcrServiceTests.PixelPng(), new PdfRectangle(10, 10, 100, 100));
        var runner = new OcrServiceTests.FakeOcrRunner { Recognized = "النص المستخرج من الصفحة الثالثة" };
        var settings = OcrServiceTests.Settings();
        using var service = new LocalOcrService(settings, runner);
        using var input = new MemoryStream(builder.Build());
        var sections = await new DocumentExtractor(settings, service).ExtractAsync(input, "mixed.pdf", CancellationToken.None);
        sections.Count.ShouldBe(2);
        sections[0].PageNumber.ShouldBe(2);
        sections[0].Text.ShouldBe("Embedded text remains unchanged.");
        sections[0].Section.ShouldNotContain("OCR");
        sections[1].PageNumber.ShouldBe(3);
        sections[1].Text.ShouldBe("النص المستخرج من الصفحة الثالثة");
        sections[1].Section.ShouldContain("OCR");
        var render = runner.Commands.Single(c => c.OutputFile is not null);
        render.Arguments.Take(4).ShouldBe(new[] { "-f", "3", "-l", "3" });
        runner.RecognitionCount.ShouldBe(1);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("duplicate")]
    [InlineData("embedded")]
    [InlineData("blank")]
    public async Task Mixed_PDF_rejects_incomplete_or_misattributed_OCR_pages(string result)
    {
        OcrPageText first = new(2, "Second page");
        IReadOnlyList<OcrPageText> pages = result switch
        {
            "missing" => [first],
            "duplicate" => [first, new(2, "Third page")],
            "embedded" => [first, new(1, "Third page")],
            "blank" => [first, new(3, "  ")],
            _ => throw new ArgumentOutOfRangeException(nameof(result)),
        };

        var error = await Should.ThrowAsync<CustomException>(() => ExtractMixedPagesAsync(pages));
        error.StatusCode.ShouldBe(result == "blank"
            ? System.Net.HttpStatusCode.BadRequest : System.Net.HttpStatusCode.ServiceUnavailable);
    }

    [Fact]
    public async Task Mixed_PDF_orders_complete_OCR_results_by_original_page()
    {
        var sections = await ExtractMixedPagesAsync([new(3, "الصفحة الثالثة"), new(2, "Second page")]);
        sections.Count.ShouldBe(3);
        sections[0].PageNumber.ShouldBe(1);
        sections[0].Text.ShouldBe("Embedded");
        sections[1].PageNumber.ShouldBe(2);
        sections[1].Text.ShouldBe("Second page");
        sections[2].PageNumber.ShouldBe(3);
        sections[2].Text.ShouldBe("الصفحة الثالثة");
    }

    private static async Task<IReadOnlyList<ExtractedSection>> ExtractMixedPagesAsync(IReadOnlyList<OcrPageText> pages)
    {
        using var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        builder.AddPage(595, 842).AddText("Embedded", 12, new PdfPoint(30, 700), font);
        for (int i = 0; i < 2; i++)
            builder.AddPage(595, 842).AddPng(OcrServiceTests.PixelPng(), new PdfRectangle(10, 10, 100, 100));

        var service = Substitute.For<ILocalOcrService>();
        service.ExtractPdfPagesAsync(Arg.Any<ReadOnlyMemory<byte>>(), Arg.Any<IReadOnlyList<OcrPdfPage>>(),
            Arg.Any<CancellationToken>()).Returns(Task.FromResult(pages));
        using var input = new MemoryStream(builder.Build());
        return await new DocumentExtractor(OcrServiceTests.Settings(), service)
            .ExtractAsync(input, "mixed.pdf", TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("tenant-a")]
    [InlineData("tenant-b")]
    public async Task Unauthorized_and_cross_tenant_uploads_are_rejected_before_OCR(string tenant)
    {
        using var database = new KnowledgeTestDatabase();
        Guid owner = Guid.NewGuid();
        Guid collection;
        await using (var seed = database.Create("tenant-a"))
            collection = await KnowledgeTestDatabase.SeedAsync(seed, owner, "Existing private document.");
        await using var db = database.Create(tenant);
        var runner = new OcrServiceTests.FakeOcrRunner();
        var settings = OcrServiceTests.Settings();
        using var service = new LocalOcrService(settings, runner);
        Guid actor = tenant == "tenant-a" ? Guid.NewGuid() : owner;
        var documents = new KnowledgeDocuments(db, new KnowledgeAccess(db, KnowledgeTestDatabase.Caller(tenant, actor)),
            new DocumentExtractor(settings, service), TimeProvider.System);
        using var input = new MemoryStream(OcrServiceTests.PixelPng());
        await Should.ThrowAsync<NotFoundException>(() => documents.UploadAsync(collection, input, "scan.png", "Scan", null, CancellationToken.None));
        runner.Commands.ShouldBeEmpty();
    }

    [Fact]
    public async Task Access_is_rechecked_after_OCR_before_document_or_chunk_persistence()
    {
        using var database = new KnowledgeTestDatabase();
        Guid owner = Guid.NewGuid();
        Guid collection;
        await using (var seed = database.Create("tenant-a"))
            collection = await KnowledgeTestDatabase.SeedAsync(seed, owner, "Existing private document.");
        await using var db = database.Create("tenant-a");
        var runner = new OcrServiceTests.FakeOcrRunner
        {
            DuringRecognition = async ct =>
            {
                await using var admin = database.Create("tenant-a");
                await KnowledgeTestDatabase.Collections(admin, owner).DeleteAsync(collection, ct);
            },
        };
        var settings = OcrServiceTests.Settings();
        using var service = new LocalOcrService(settings, runner);
        var documents = new KnowledgeDocuments(db, new KnowledgeAccess(db, KnowledgeTestDatabase.Caller("tenant-a", owner)),
            new DocumentExtractor(settings, service), TimeProvider.System);
        using var input = new MemoryStream(OcrServiceTests.PixelPng());
        await Should.ThrowAsync<NotFoundException>(() => documents.UploadAsync(collection, input, "scan.png", "Scan", null, CancellationToken.None));
        (await db.Documents.CountAsync()).ShouldBe(0);
        (await db.Chunks.CountAsync()).ShouldBe(0);
        runner.Workspaces.All(path => !Directory.Exists(path)).ShouldBeTrue();
    }

    [Fact]
    public async Task Image_upload_persists_MIME_and_OCR_provenance_under_existing_permissions()
    {
        using var database = new KnowledgeTestDatabase();
        Guid owner = Guid.NewGuid();
        await using var db = database.Create("tenant-a");
        Guid collection = await KnowledgeTestDatabase.SeedAsync(db, owner, "Existing document.");
        var settings = OcrServiceTests.Settings();
        using var service = new LocalOcrService(settings, new OcrServiceTests.FakeOcrRunner());
        var documents = new KnowledgeDocuments(db, new KnowledgeAccess(db, KnowledgeTestDatabase.Caller("tenant-a", owner)),
            new DocumentExtractor(settings, service), TimeProvider.System);
        using var input = new MemoryStream(OcrServiceTests.PixelPng());
        var created = await documents.UploadAsync(collection, input, "scan.PNG", "Scan", null, CancellationToken.None);
        created.ContentType.ShouldBe("image/png");
        var read = await documents.ReadAsync(created.Id, created.Version, CancellationToken.None);
        read.Sections.Single().PageNumber.ShouldBe(1);
        read.Sections.Single().Section.ShouldContain("OCR");
        await Should.ThrowAsync<NotFoundException>(() => KnowledgeTestDatabase.Documents(db, Guid.NewGuid())
            .ReadAsync(created.Id, null, CancellationToken.None));
    }
}
