using System.Buffers.Binary;
using System.Net;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Knowledge;
using GhaylAI.Modules.Knowledge.Services;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace Knowledge.Tests;

public sealed class OcrServiceTests
{
    internal static byte[] PixelPng() => Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGP4//8/AAX+Av4N70a4AAAAAElFTkSuQmCC");

    [Fact]
    public async Task Disabled_OCR_does_not_probe_or_claim_image_support()
    {
        var runner = new FakeOcrRunner();
        using var service = new LocalOcrService(Options.Create(new KnowledgeOptions()), runner);
        var status = await service.GetCapabilitiesAsync(CancellationToken.None);
        status.Enabled.ShouldBeFalse();
        status.ImagesAvailable.ShouldBeFalse();
        status.ScannedPdfAvailable.ShouldBeFalse();
        status.Reason.ShouldBe("ocr_disabled");
        runner.Commands.ShouldBeEmpty();
    }

    [Fact]
    public async Task Missing_Arabic_data_is_reported_without_claiming_Arabic_OCR()
    {
        var runner = new FakeOcrRunner { LanguageOutput = "List of available languages (1):\neng\n" };
        using var service = new LocalOcrService(Settings(), runner);
        var status = await service.GetCapabilitiesAsync(CancellationToken.None);
        status.ImagesAvailable.ShouldBeFalse();
        status.ScannedPdfAvailable.ShouldBeFalse();
        status.Languages.ShouldBe(new[] { "eng" });
        status.Reason.ShouldBe("language_data_missing");
        var failure = await Should.ThrowAsync<CustomException>(() => service.ExtractImageAsync(PixelPng(), ".png", CancellationToken.None));
        failure.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
    }

    [Fact]
    public async Task A_missing_PDF_renderer_keeps_real_image_OCR_available()
    {
        var runner = new FakeOcrRunner { RendererAvailable = false };
        using var service = new LocalOcrService(Settings(), runner);
        var status = await service.GetCapabilitiesAsync(CancellationToken.None);
        status.ImagesAvailable.ShouldBeTrue();
        status.ScannedPdfAvailable.ShouldBeFalse();
        status.Reason.ShouldBe("pdf_renderer_unavailable");
        (await service.ExtractImageAsync(PixelPng(), ".PNG", CancellationToken.None)).ShouldBe("Recognized source text.");
        runner.Workspaces.All(path => !Directory.Exists(path)).ShouldBeTrue();
    }

    [Fact]
    public async Task Invalid_configuration_is_reported_before_running_tools()
    {
        var settings = Settings();
        settings.Value.Ocr.Languages = ["ara+eng; touch file"];
        var runner = new FakeOcrRunner();
        using var service = new LocalOcrService(settings, runner);
        (await service.GetCapabilitiesAsync(CancellationToken.None)).Reason.ShouldBe("invalid_configuration");
        runner.Commands.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(6001, 1)]
    [InlineData(5000, 5000)]
    [InlineData(0, 1)]
    public async Task Oversized_or_empty_image_dimensions_are_rejected_before_recognition(int width, int height)
    {
        byte[] image = PixelPng();
        BinaryPrimitives.WriteInt32BigEndian(image.AsSpan(16, 4), width);
        BinaryPrimitives.WriteInt32BigEndian(image.AsSpan(20, 4), height);
        var runner = new FakeOcrRunner();
        using var service = new LocalOcrService(Settings(), runner);
        await Should.ThrowAsync<CustomException>(() => service.ExtractImageAsync(image, ".png", CancellationToken.None));
        runner.RecognitionCount.ShouldBe(0);
        runner.Workspaces.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(".png")]
    [InlineData(".jpeg")]
    public async Task Text_disguised_as_an_image_never_reaches_a_native_decoder(string extension)
    {
        var runner = new FakeOcrRunner();
        using var service = new LocalOcrService(Settings(), runner);
        await Should.ThrowAsync<CustomException>(() => service.ExtractImageAsync("not an image"u8.ToArray(), extension, CancellationToken.None));
        runner.RecognitionCount.ShouldBe(0);
    }

    [Fact]
    public void JPEG_dimensions_are_read_before_any_native_decode()
    {
        byte[] image = [0xff, 0xd8, 0xff, 0xc0, 0x00, 0x08, 0x08, 0x01, 0x00, 0x02, 0x00, 0x01];
        OcrImageInspector.Inspect(image, ".jpg", new OcrOptions()).ShouldBe(new OcrImageSize(512, 256));
        BinaryPrimitives.WriteUInt16BigEndian(image.AsSpan(9, 2), 7000);
        Should.Throw<CustomException>(() => OcrImageInspector.Inspect(image, ".jpg", new OcrOptions()));
    }

    [Fact]
    public async Task Recognition_uses_generated_paths_separate_arguments_and_private_temporary_storage()
    {
        var runner = new FakeOcrRunner();
        var settings = Settings();
        using var service = new LocalOcrService(settings, runner);
        using var input = new MemoryStream(PixelPng());
        var result = await new DocumentExtractor(settings, service).ExtractAsync(input, "private;$(touch secret).png", CancellationToken.None);
        result.Single().PageNumber.ShouldBe(1);
        result.Single().Section.ShouldContain("OCR (ara+eng)");
        var command = runner.Commands.Single(c => c.Arguments.Contains("stdout"));
        command.Arguments.ShouldContain("ara+eng");
        command.Arguments.ShouldNotContain("private;$(touch secret).png");
        Path.GetFileName(command.Arguments[0]).ShouldBe("image.png");
        runner.Workspaces.All(path => !Directory.Exists(path)).ShouldBeTrue();
        if (!OperatingSystem.IsWindows()) runner.WorkspaceModes.ShouldAllBe(mode => (mode & UnixFileMode.OtherRead) == 0 && (mode & UnixFileMode.GroupRead) == 0);
    }

    [Fact]
    public async Task Native_error_output_is_not_returned_as_document_text_or_error_detail()
    {
        var runner = new FakeOcrRunner { RecognitionExitCode = 1, Error = "PRIVATE-DOCUMENT-CONTENT" };
        using var service = new LocalOcrService(Settings(), runner);
        var error = await Should.ThrowAsync<CustomException>(() => service.ExtractImageAsync(PixelPng(), ".png", CancellationToken.None));
        error.Message.ShouldNotContain("PRIVATE-DOCUMENT-CONTENT");
        runner.Workspaces.All(path => !Directory.Exists(path)).ShouldBeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("123456789012345678901")]
    public async Task Empty_or_excessive_OCR_text_is_rejected_and_temporary_files_are_removed(string recognized)
    {
        var runner = new FakeOcrRunner { Recognized = recognized };
        var settings = Settings();
        settings.Value.MaxExtractedCharacters = 20;
        using var service = new LocalOcrService(settings, runner);
        await Should.ThrowAsync<CustomException>(() => service.ExtractImageAsync(PixelPng(), ".png", CancellationToken.None));
        runner.Workspaces.All(path => !Directory.Exists(path)).ShouldBeTrue();
    }

    [Fact]
    public async Task PDF_page_and_cumulative_text_bounds_are_enforced()
    {
        var runner = new FakeOcrRunner { Recognized = "seven77" };
        var settings = Settings();
        settings.Value.Ocr.MaxPages = 1;
        using var service = new LocalOcrService(settings, runner);
        await Should.ThrowAsync<CustomException>(() => service.ExtractPdfPagesAsync("%PDF-test"u8.ToArray(),
            [new(1, 500, 700), new(2, 500, 700)], CancellationToken.None));
        runner.Workspaces.ShouldBeEmpty();

        settings.Value.Ocr.MaxPages = 2;
        settings.Value.MaxExtractedCharacters = 12;
        await Should.ThrowAsync<CustomException>(() => service.ExtractPdfPagesAsync("%PDF-test"u8.ToArray(),
            [new(1, 500, 700), new(2, 500, 700)], CancellationToken.None));
        runner.RecognitionCount.ShouldBe(2);
        runner.Workspaces.All(path => !Directory.Exists(path)).ShouldBeTrue();
    }

    [Fact]
    public async Task Caller_cancellation_releases_the_job_and_removes_its_files()
    {
        using var cancelled = new CancellationTokenSource();
        var runner = new FakeOcrRunner
        {
            DuringRecognition = async ct =>
            {
                await cancelled.CancelAsync();
                ct.ThrowIfCancellationRequested();
            },
        };
        using var service = new LocalOcrService(Settings(), runner);
        await Should.ThrowAsync<OperationCanceledException>(() => service.ExtractImageAsync(PixelPng(), ".png", cancelled.Token));
        runner.Workspaces.All(path => !Directory.Exists(path)).ShouldBeTrue();
        runner.DuringRecognition = null;
        (await service.ExtractImageAsync(PixelPng(), ".png", CancellationToken.None)).ShouldNotBeEmpty();
    }

    [Fact]
    public async Task Page_deadline_covers_rendering_and_recognition_together()
    {
        var runner = new FakeOcrRunner
        {
            DuringRendering = ct => Task.Delay(700, ct),
            DuringRecognition = ct => Task.Delay(700, ct),
        };
        var settings = Settings();
        settings.Value.Ocr.PageTimeoutSeconds = 1;
        using var service = new LocalOcrService(settings, runner);
        var error = await Should.ThrowAsync<CustomException>(() => service.ExtractPdfPagesAsync(
            "%PDF-test"u8.ToArray(), [new(1, 500, 700)], CancellationToken.None));
        error.Message.ShouldContain("timed out");
        runner.Workspaces.All(path => !Directory.Exists(path)).ShouldBeTrue();
    }

    internal static IOptions<KnowledgeOptions> Settings() => Options.Create(new KnowledgeOptions
    {
        Ocr = new OcrOptions { Enabled = true, TesseractPath = "tesseract", PdfToPpmPath = "pdftoppm" },
    });

    internal sealed class FakeOcrRunner : IOcrProcessRunner
    {
        public string LanguageOutput { get; set; } = "List of available languages (2):\nara\neng\n";
        public bool RendererAvailable { get; set; } = true;
        public string Recognized { get; set; } = "Recognized source text.";
        public int RecognitionExitCode { get; set; }
        public string Error { get; set; } = string.Empty;
        public Func<CancellationToken, Task>? DuringRecognition { get; set; }
        public Func<CancellationToken, Task>? DuringRendering { get; set; }
        public List<OcrCommand> Commands { get; } = [];
        public HashSet<string> Workspaces { get; } = [];
        public List<UnixFileMode> WorkspaceModes { get; } = [];
        public int RecognitionCount { get; private set; }

        public async Task<OcrCommandResult> RunAsync(OcrCommand command, CancellationToken ct)
        {
            Commands.Add(command);
            if (command.Arguments.Contains("--list-langs")) return new(0, LanguageOutput, string.Empty);
            if (command.Arguments.Contains("-v")) return new(RendererAvailable ? 0 : 1, string.Empty, string.Empty);
            Workspaces.Add(command.WorkingDirectory);
            if (!OperatingSystem.IsWindows()) WorkspaceModes.Add(File.GetUnixFileMode(command.WorkingDirectory));
            if (command.OutputFile is not null)
            {
                if (DuringRendering is not null) await DuringRendering(ct);
                await File.WriteAllBytesAsync(command.OutputFile, PixelPng(), ct);
                return new(0, string.Empty, string.Empty);
            }
            RecognitionCount++;
            if (DuringRecognition is not null) await DuringRecognition(ct);
            return new(RecognitionExitCode, Recognized, Error);
        }
    }
}
