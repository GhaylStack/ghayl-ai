using System.Globalization;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Knowledge.Contracts;
using Microsoft.Extensions.Options;

namespace GhaylAI.Modules.Knowledge.Services;

public sealed record OcrPdfPage(int Number, double WidthPoints, double HeightPoints);
public sealed record OcrPageText(int PageNumber, string Text);

public interface ILocalOcrService
{
    Task<OcrCapabilityDto> GetCapabilitiesAsync(CancellationToken ct);
    Task<string> ExtractImageAsync(ReadOnlyMemory<byte> image, string extension, CancellationToken ct);
    Task<IReadOnlyList<OcrPageText>> ExtractPdfPagesAsync(ReadOnlyMemory<byte> pdf, IReadOnlyList<OcrPdfPage> pages, CancellationToken ct);
}

internal sealed class LocalOcrService(IOptions<KnowledgeOptions> options, IOcrProcessRunner runner) : ILocalOcrService, IDisposable
{
    private readonly SemaphoreSlim _jobs = new(Math.Clamp(options.Value.Ocr.MaxConcurrentJobs, 1, 4));
    private readonly SemaphoreSlim _probe = new(1);
    private OcrCapabilityDto? _capabilities;
    private DateTimeOffset _capabilitiesUntil;

    public async Task<OcrCapabilityDto> GetCapabilitiesAsync(CancellationToken ct)
    {
        var settings = options.Value.Ocr;
        if (!settings.Enabled) return new(false, false, false, [], "ocr_disabled");
        if (!ValidSettings(settings)) return new(true, false, false, [], "invalid_configuration");
        await _probe.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_capabilities is not null && DateTimeOffset.UtcNow < _capabilitiesUntil) return _capabilities;
            _capabilities = await ProbeAsync(settings, ct).ConfigureAwait(false);
            _capabilitiesUntil = DateTimeOffset.UtcNow.AddSeconds(30);
            return _capabilities;
        }
        finally { _probe.Release(); }
    }

    public async Task<string> ExtractImageAsync(ReadOnlyMemory<byte> image, string extension, CancellationToken ct)
    {
        var settings = await RequireAvailableAsync(pdf: false, ct).ConfigureAwait(false);
        if (extension.ToUpperInvariant() is not (".PNG" or ".JPG" or ".JPEG"))
            throw KnowledgeValidation.Invalid("The uploaded image is not a supported PNG or JPEG.");
        ValidateInputLength(image.Length);
        _ = OcrImageInspector.Inspect(image.Span, extension, settings);
        return await InWorkspaceAsync(async (workspace, token) =>
        {
            string input = Path.Combine(workspace, extension.Equals(".png", StringComparison.OrdinalIgnoreCase) ? "image.png" : "image.jpg");
            await File.WriteAllBytesAsync(input, image.ToArray(), token).ConfigureAwait(false);
            return await RecognizeAsync(input, workspace, options.Value.MaxExtractedCharacters, settings, token).ConfigureAwait(false);
        }, settings, ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<OcrPageText>> ExtractPdfPagesAsync(ReadOnlyMemory<byte> pdf,
        IReadOnlyList<OcrPdfPage> pages, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(pages);
        var settings = await RequireAvailableAsync(pdf: true, ct).ConfigureAwait(false);
        ValidateInputLength(pdf.Length);
        if (pages.Count == 0 || pages.Count > settings.MaxPages || pages.Select(p => p.Number).Distinct().Count() != pages.Count)
            throw KnowledgeValidation.Invalid("The PDF exceeds the configured OCR page limit.");
        foreach (var page in pages) _ = RasterSize(page, settings);
        return await InWorkspaceAsync<IReadOnlyList<OcrPageText>>(async (workspace, token) =>
        {
            string input = Path.Combine(workspace, "input.pdf");
            await File.WriteAllBytesAsync(input, pdf.ToArray(), token).ConfigureAwait(false);
            var result = new List<OcrPageText>(pages.Count);
            int remaining = options.Value.MaxExtractedCharacters;
            foreach (var page in pages)
            {
                token.ThrowIfCancellationRequested();
                if (remaining <= 0) throw KnowledgeValidation.Invalid("Local OCR output exceeds the configured extraction limit.");
                string text = await RecognizePdfPageAsync(input, workspace, page, remaining, settings, token).ConfigureAwait(false);
                remaining -= text.Length;
                result.Add(new(page.Number, text));
            }
            return result;
        }, settings, ct).ConfigureAwait(false);
    }

    private async Task<OcrCapabilityDto> ProbeAsync(OcrOptions settings, CancellationToken ct)
    {
        OcrCommandResult languages;
        try
        {
            var arguments = new List<string> { "--list-langs" };
            AddTessdata(arguments, settings);
            languages = await runner.RunAsync(new(settings.TesseractPath, arguments, Path.GetTempPath(), 16_384,
                TimeSpan.FromSeconds(5)), ct).ConfigureAwait(false);
        }
        catch (CustomException) { return new(true, false, false, [], "tesseract_unavailable"); }
        if (languages.ExitCode != 0) return new(true, false, false, [], "tesseract_unavailable");
        var installed = languages.StandardOutput.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .ToHashSet(StringComparer.Ordinal);
        string[] available = settings.Languages.Where(installed.Contains).ToArray();
        if (available.Length != settings.Languages.Length) return new(true, false, false, available, "language_data_missing");
        try
        {
            var renderer = await runner.RunAsync(new(settings.PdfToPpmPath, ["-v"], Path.GetTempPath(), 4096,
                TimeSpan.FromSeconds(5)), ct).ConfigureAwait(false);
            if (renderer.ExitCode == 0) return new(true, true, true, available, null);
        }
        catch (CustomException) { /* Image OCR remains available without the PDF renderer. */ }
        return new(true, true, false, available, "pdf_renderer_unavailable");
    }

    private async Task<OcrOptions> RequireAvailableAsync(bool pdf, CancellationToken ct)
    {
        var capability = await GetCapabilitiesAsync(ct).ConfigureAwait(false);
        if (!capability.Enabled)
            throw KnowledgeValidation.Invalid("Local OCR is disabled. Enable it to upload images or scanned PDF pages.");
        if (!capability.ImagesAvailable || (pdf && !capability.ScannedPdfAvailable))
            throw KnowledgeValidation.Unavailable("Local OCR is unavailable. Check the configured tools and language data in the service status.");
        return options.Value.Ocr;
    }

    private async Task<string> RenderPageAsync(string input, string workspace, OcrPdfPage page, OcrOptions settings, CancellationToken ct)
    {
        string prefix = Path.Combine(workspace, "page");
        string image = prefix + ".png";
        string number = page.Number.ToString(CultureInfo.InvariantCulture);
        var result = await runner.RunAsync(new(settings.PdfToPpmPath,
            ["-f", number, "-l", number, "-singlefile", "-r", settings.Dpi.ToString(CultureInfo.InvariantCulture),
                "-scale-to", RasterSize(page, settings).ToString(CultureInfo.InvariantCulture), "-png", input, prefix],
            workspace, 4096, TimeSpan.FromSeconds(settings.PageTimeoutSeconds), image, settings.MaxRasterBytes), ct).ConfigureAwait(false);
        var file = new FileInfo(image);
        if (result.ExitCode != 0 || !file.Exists)
            throw KnowledgeValidation.Invalid("The PDF page could not be rendered for local OCR.");
        if (file.Length > settings.MaxRasterBytes)
            throw KnowledgeValidation.Invalid("The rendered OCR page exceeds the configured file limit.");
        byte[] bytes = await File.ReadAllBytesAsync(image, ct).ConfigureAwait(false);
        _ = OcrImageInspector.Inspect(bytes, ".png", settings);
        return image;
    }

    private async Task<string> RecognizePdfPageAsync(string input, string workspace, OcrPdfPage page, int maximum,
        OcrOptions settings, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(settings.PageTimeoutSeconds));
        string? image = null;
        try
        {
            image = await RenderPageAsync(input, workspace, page, settings, timeout.Token).ConfigureAwait(false);
            return await RecognizeAsync(image, workspace, maximum, settings, timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw KnowledgeValidation.Unavailable("Local OCR timed out. Try fewer pages or a smaller image.");
        }
        finally
        {
            if (image is not null) File.Delete(image);
        }
    }

    private async Task<string> RecognizeAsync(string input, string workspace, int maximum, OcrOptions settings, CancellationToken ct)
    {
        var arguments = new List<string> { input, "stdout", "-l", string.Join('+', settings.Languages), "--oem", "1", "--psm", "3" };
        AddTessdata(arguments, settings);
        var result = await runner.RunAsync(new(settings.TesseractPath, arguments, workspace, maximum,
            TimeSpan.FromSeconds(settings.PageTimeoutSeconds)), ct).ConfigureAwait(false);
        if (result.ExitCode != 0) throw KnowledgeValidation.Invalid("The image could not be read by local OCR.");
        string text = result.StandardOutput.Replace("\f", string.Empty, StringComparison.Ordinal).Trim();
        if (string.IsNullOrWhiteSpace(text)) throw KnowledgeValidation.Invalid("Local OCR found no readable text on a scanned page or image.");
        if (text.Length > maximum) throw KnowledgeValidation.Invalid("Local OCR output exceeds the configured extraction limit.");
        return text;
    }

    private async Task<T> InWorkspaceAsync<T>(Func<string, CancellationToken, Task<T>> action, OcrOptions settings, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(settings.TimeoutSeconds));
        bool entered = false;
        string? workspace = null;
        try
        {
            await _jobs.WaitAsync(timeout.Token).ConfigureAwait(false);
            entered = true;
            workspace = Path.Combine(Path.GetTempPath(), "ghayl-ocr-" + Guid.NewGuid().ToString("N"));
            if (OperatingSystem.IsWindows()) Directory.CreateDirectory(workspace);
            else Directory.CreateDirectory(workspace, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            return await action(workspace, timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw KnowledgeValidation.Unavailable("Local OCR timed out. Try fewer pages or a smaller image.");
        }
        catch (IOException)
        {
            throw KnowledgeValidation.Unavailable("Local OCR temporary storage is unavailable.");
        }
        finally
        {
            try
            {
                if (workspace is not null && Directory.Exists(workspace)) Directory.Delete(workspace, recursive: true);
            }
            finally
            {
                if (entered) _jobs.Release();
            }
        }
    }

    private void ValidateInputLength(int length)
    {
        if (length == 0 || length > options.Value.MaxUploadBytes)
            throw KnowledgeValidation.Invalid("The document exceeds the upload size limit.");
    }

    private static int RasterSize(OcrPdfPage page, OcrOptions settings)
    {
        if (page.Number <= 0 || !double.IsFinite(page.WidthPoints) || !double.IsFinite(page.HeightPoints) ||
            page.WidthPoints is <= 0 or > 14_400 || page.HeightPoints is <= 0 or > 14_400)
            throw KnowledgeValidation.Invalid("The PDF page dimensions are invalid or exceed the OCR limit.");
        double width = page.WidthPoints * settings.Dpi / 72;
        double height = page.HeightPoints * settings.Dpi / 72;
        double scale = Math.Min(1, Math.Min(settings.MaxImageDimension / Math.Max(width, height),
            Math.Sqrt(settings.MaxImagePixels / (width * height))));
        return Math.Max(1, (int)Math.Floor(Math.Max(width, height) * scale) - 1);
    }

    private static void AddTessdata(List<string> arguments, OcrOptions settings)
    {
        if (string.IsNullOrWhiteSpace(settings.TessdataDirectory)) return;
        arguments.Add("--tessdata-dir");
        arguments.Add(settings.TessdataDirectory);
    }

    private static bool ValidSettings(OcrOptions settings) =>
        !string.IsNullOrWhiteSpace(settings.TesseractPath) && !string.IsNullOrWhiteSpace(settings.PdfToPpmPath) &&
        settings.Languages is { Length: >= 1 and <= 2 } && settings.Languages.All(language => language is "ara" or "eng") &&
        settings.Languages.Distinct(StringComparer.Ordinal).Count() == settings.Languages.Length &&
        settings.MaxPages is >= 1 and <= 100 && settings.Dpi is >= 72 and <= 300 &&
        settings.MaxImageDimension is >= 256 and <= 10_000 && settings.MaxImagePixels is >= 65_536 and <= 50_000_000 &&
        settings.MaxRasterBytes is >= 1024 and <= 64 * 1024 * 1024 && settings.TimeoutSeconds is >= 1 and <= 600 &&
        settings.PageTimeoutSeconds >= 1 && settings.PageTimeoutSeconds <= settings.TimeoutSeconds && settings.MaxConcurrentJobs is >= 1 and <= 4;

    public void Dispose()
    {
        _jobs.Dispose();
        _probe.Dispose();
    }
}
