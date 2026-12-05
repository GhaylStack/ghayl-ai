using GhaylAI.Modules.Knowledge;
using GhaylAI.Modules.Knowledge.Services;
using Microsoft.Extensions.Options;
using Shouldly;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;
using Xunit;

namespace Knowledge.Tests;

/// <summary>Opt-in integration checks execute real Tesseract/Poppler, without a model server or external OCR service.</summary>
public sealed class OcrNativeTests
{
    public static bool NativeEnabled => Environment.GetEnvironmentVariable("GHAYL_OCR_NATIVE_TESTS") == "1";

    [Theory(SkipUnless = nameof(NativeEnabled), Skip = "Set GHAYL_OCR_NATIVE_TESTS=1 with ara+eng and pdftoppm installed.")]
    [InlineData("arabic.png", "مدة الاحتفاظ بالسجلات سبع سنوات", 3)]
    [InlineData("english.jpg", "Records retention is seven years.", 0)]
    public async Task Actual_Arabic_PNG_and_English_JPEG_are_recognized(string fileName, string expected, int maximumEdits)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        ArgumentNullException.ThrowIfNull(expected);
        var settings = NativeSettings();
        using var service = new LocalOcrService(settings, new OcrProcessRunner());
        var capabilities = await service.GetCapabilitiesAsync(CancellationToken.None);
        capabilities.ImagesAvailable.ShouldBeTrue(capabilities.Reason);
        using var image = File.OpenRead(Fixture(fileName));
        var sections = await new DocumentExtractor(settings, service).ExtractAsync(image, fileName, CancellationToken.None);
        sections.ShouldHaveSingleItem();
        sections[0].PageNumber.ShouldBe(1);
        sections[0].Section.ShouldContain("OCR");
        EditDistance(expected, sections[0].Text).ShouldBeLessThanOrEqualTo(maximumEdits,
            "Native OCR has a small character tolerance for the synthetic Arabic font; this is not a general accuracy benchmark.");
        if (fileName == "arabic.png") sections[0].Text.ShouldContain("سبع");
    }

    [Fact(SkipUnless = nameof(NativeEnabled), Skip = "Set GHAYL_OCR_NATIVE_TESTS=1 with ara+eng and pdftoppm installed.")]
    public async Task Actual_scanned_PDF_page_is_rendered_and_keeps_its_original_page_number()
    {
        var settings = NativeSettings();
        using var service = new LocalOcrService(settings, new OcrProcessRunner());
        (await service.GetCapabilitiesAsync(CancellationToken.None)).ScannedPdfAvailable.ShouldBeTrue();
        using var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        builder.AddPage(800, 300);
        builder.AddPage(800, 300).AddText("Existing searchable text remains intact.", 12, new PdfPoint(30, 200), font);
        builder.AddPage(800, 300).AddPng(await File.ReadAllBytesAsync(Fixture("arabic.png")), new PdfRectangle(20, 70, 780, 222));
        using var input = new MemoryStream(builder.Build());
        var sections = await new DocumentExtractor(settings, service).ExtractAsync(input, "mixed-scan.pdf", CancellationToken.None);
        sections.Count.ShouldBe(2);
        sections[0].PageNumber.ShouldBe(2);
        sections[0].Text.ShouldBe("Existing searchable text remains intact.");
        sections[0].Section.ShouldNotContain("OCR");
        sections[1].PageNumber.ShouldBe(3);
        sections[1].Text.ShouldContain("الاحتفاظ");
        sections[1].Section.ShouldContain("OCR (ara+eng)");
    }

    private static IOptions<KnowledgeOptions> NativeSettings() => Options.Create(new KnowledgeOptions
    {
        Ocr = new OcrOptions
        {
            Enabled = true,
            TessdataDirectory = Environment.GetEnvironmentVariable("GHAYL_OCR_TESSDATA"),
            TesseractPath = Environment.GetEnvironmentVariable("GHAYL_OCR_TESSERACT") ?? "tesseract",
            PdfToPpmPath = Environment.GetEnvironmentVariable("GHAYL_OCR_PDFTOPPM") ?? "pdftoppm",
        },
    });

    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", "Ocr", name);

    private static int EditDistance(string expected, string actual)
    {
        var previous = Enumerable.Range(0, actual.Length + 1).ToArray();
        for (int i = 1; i <= expected.Length; i++)
        {
            var current = new int[actual.Length + 1];
            current[0] = i;
            for (int j = 1; j <= actual.Length; j++)
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1),
                    previous[j - 1] + (expected[i - 1] == actual[j - 1] ? 0 : 1));
            previous = current;
        }
        return previous[actual.Length];
    }
}
