using System.Diagnostics;
using System.Text;
using GhaylAI.Modules.Reporting.Contracts;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Playwright;

namespace GhaylAI.Modules.Reporting.Rendering;

public sealed class PrintReportRenderer : IReportRenderer
{
    public string Format => "print";
    public string MediaType => "text/html; charset=utf-8";
    public Task<byte[]> RenderAsync(ReportDocument document, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        return Task.FromResult(Encoding.UTF8.GetBytes(ReportContent.Html(document, cancellationToken)));
    }
}

public sealed partial class PdfReportRenderer(IOptions<ReportingOptions> options, ILogger<PdfReportRenderer> logger, ReportCapacity capacity, SharedChromium chromium) : IReportRenderer, IHtmlPdfPrinter
{
    public string Format => "pdf";
    public string MediaType => "application/pdf";

    public async Task<byte[]> RenderAsync(ReportDocument document, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        var html = ReportContent.Html(document, cancellationToken);
        return await PrintCoreAsync(html, false, cancellationToken).ConfigureAwait(false);
    }

    public async Task<byte[]> PrintAsync(string html, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(html);
        if (!await capacity.Slots.WaitAsync(0, cancellationToken).ConfigureAwait(false))
            throw ReportService.Error("busy", System.Net.HttpStatusCode.TooManyRequests);
        using var time = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        time.CancelAfter(TimeSpan.FromSeconds(options.Value.TimeoutSeconds));
        try
        {
            var bytes = await PrintCoreAsync(html, true, time.Token).ConfigureAwait(false);
            time.Token.ThrowIfCancellationRequested();
            if (bytes.Length > options.Value.MaxFileBytes) throw new ReportLimitException();
            return bytes;
        }
        catch (ReportLimitException) { throw ReportService.Error("large", System.Net.HttpStatusCode.RequestEntityTooLarge); }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw ReportService.Error("timeout", System.Net.HttpStatusCode.RequestTimeout);
        }
        finally { capacity.Slots.Release(); }
    }

    private async Task<byte[]> PrintCoreAsync(string html, bool addFonts, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (options.Value.PdfWorkerUrl is not null)
            return await RemotePdf.PrintAsync(options.Value, html, cancellationToken).ConfigureAwait(false);
        var browser = await chromium.GetBrowserAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await PrintInContextAsync(browser, html, addFonts, cancellationToken).ConfigureAwait(false);
        }
        catch (PlaywrightException) when (!browser.IsConnected && !cancellationToken.IsCancellationRequested)
        {
            // Printing has no persisted effect. Retry once in a fresh context after a process loss.
            var replacement = await chromium.GetBrowserAsync(cancellationToken).ConfigureAwait(false);
            return await PrintInContextAsync(replacement, html, addFonts, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<byte[]> PrintInContextAsync(IBrowser browser, string html, bool addFonts, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var context = await browser.NewContextAsync(new()
        {
            JavaScriptEnabled = false,
            Offline = true,
            ServiceWorkers = ServiceWorkerPolicy.Block,
            AcceptDownloads = false
        }).ConfigureAwait(false);
        var page = await context.NewPageAsync().ConfigureAwait(false);
        if (addFonts) html = html.Replace("</head>", "<style>" + ReportContent.FontCss.Value + "</style></head>", StringComparison.OrdinalIgnoreCase);
        string documentUrl = new UriBuilder(Uri.UriSchemeHttps, "print.invalid").Uri.AbsoluteUri;
        var served = false;
        await context.RouteAsync("**/*", route =>
        {
            if (served || route.Request.Url != documentUrl || route.Request.Frame != page.MainFrame || !route.Request.IsNavigationRequest)
                return route.AbortAsync();
            served = true;
            return route.FulfillAsync(new()
            {
                ContentType = "text/html; charset=utf-8",
                Headers = new Dictionary<string, string>
                {
                    ["Content-Security-Policy"] = "default-src 'none'; style-src 'unsafe-inline'; font-src data:; img-src data:; base-uri 'none'; form-action 'none'; frame-ancestors 'none'; sandbox allow-same-origin",
                    ["Cache-Control"] = "no-store"
                },
                Body = html
            });
        }).ConfigureAwait(false);
        var session = await browser.NewBrowserCDPSessionAsync().ConfigureAwait(false);
        using var monitor = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var memory = MonitorAsync(session, options.Value.MemoryMiB, monitor.Token);
        var print = PrintPageAsync(page, documentUrl);
        try
        {
            var finished = await Task.WhenAny(print, memory).WaitAsync(cancellationToken).ConfigureAwait(false);
            if (finished == memory) await memory.ConfigureAwait(false);
            return await print.ConfigureAwait(false);
        }
        finally
        {
            await monitor.CancelAsync().ConfigureAwait(false);
            try
            {
                await context.CloseAsync().ConfigureAwait(false);
            }
            catch (PlaywrightException) when (!browser.IsConnected) { /* Process loss also releases the context and session. */ }
            // Context closure interrupts an in-flight render on cancellation or memory pressure.
            try { await print.ConfigureAwait(false); }
            catch (PlaywrightException) when (monitor.IsCancellationRequested) { /* The winning operation supplies the result. */ }
            try { await memory.ConfigureAwait(false); }
            catch (OperationCanceledException) when (monitor.IsCancellationRequested) { /* The render finished, so its memory monitor was stopped. */ }
            finally
            {
                try { await session.DetachAsync().ConfigureAwait(false); }
                catch (PlaywrightException) when (!browser.IsConnected) { /* The disconnected browser released the session. */ }
            }
        }
    }

    private static async Task<byte[]> PrintPageAsync(IPage page, string documentUrl)
    {
        await page.GotoAsync(documentUrl, new() { WaitUntil = WaitUntilState.Load }).ConfigureAwait(false);
        // This fixed expression only waits for embedded fonts and never interpolates report data.
        await page.EvaluateAsync("document.fonts.ready.then(() => true)").ConfigureAwait(false);
        return await page.PdfAsync(new() { Format = "A4", PreferCSSPageSize = true, PrintBackground = true }).ConfigureAwait(false);
    }

    private static long BoundByContainerCharge(long processBytes, System.Text.Json.JsonElement processInfo)
    {
        var root = Path.DirectorySeparatorChar.ToString();
        var group = Path.Combine(root, "sys", "fs", "cgroup");
        try
        {
            // Only use the root of a bounded, private cgroup v2 namespace.
            if (!long.TryParse(File.ReadAllText(Path.Combine(group, "memory.max")), out _))
                return processBytes;
            // Membership is readable even when sandboxed workers restrict access to their own /proc files.
            var members = File.ReadAllLines(Path.Combine(group, "cgroup.procs")).ToHashSet(StringComparer.Ordinal);
            if (!members.Contains(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture)))
                return processBytes;
            if (!long.TryParse(File.ReadAllText(Path.Combine(group, "memory.current")), out var charged) || charged <= 0)
                return processBytes;

            // A worker can exit between CDP enumeration and reading cgroup.procs.
            // Count the RSS of any still-live process outside the sample separately.
            foreach (var entry in processInfo.GetProperty("processInfo").EnumerateArray())
            {
                int pid = entry.GetProperty("id").GetInt32();
                if (members.Contains(pid.ToString(System.Globalization.CultureInfo.InvariantCulture))) continue;
                try
                {
                    using var worker = Process.GetProcessById(pid);
                    charged += worker.WorkingSet64;
                }
                catch (ArgumentException) { /* The worker has already exited. */ }
            }
            return Math.Min(processBytes, charged);
        }
        catch (IOException) { return processBytes; }
        catch (UnauthorizedAccessException) { return processBytes; }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Report Chromium sampled peak {PeakBytes} bytes (limit {LimitMiB} MiB)")]
    private static partial void LogPeak(ILogger logger, long peakBytes, int limitMiB);

    private async Task MonitorAsync(ICDPSession session, int maxMiB, CancellationToken ct)
    {
        long peak = 0;
        try
        {
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                var info = await session.SendAsync("SystemInfo.getProcessInfo").ConfigureAwait(false);
                long bytes = 0;
                if (info.HasValue)
                {
                    foreach (var entry in info.Value.GetProperty("processInfo").EnumerateArray())
                    {
                        try
                        {
                            using var process = Process.GetProcessById(entry.GetProperty("id").GetInt32());
                            bytes += process.WorkingSet64;
                        }
                        catch (ArgumentException) { /* A Chromium worker exited after enumeration. */ }
                    }
                }
                // RSS counts Chromium's shared pages once per process. In an isolated cgroup,
                // the charge for the entire container is a conservative upper bound for this browser.
                if (bytes > maxMiB * 1024L * 1024L && OperatingSystem.IsLinux() && info.HasValue)
                    bytes = BoundByContainerCharge(bytes, info.Value);
                peak = Math.Max(peak, bytes);
                if (bytes > maxMiB * 1024L * 1024L) throw new ReportLimitException();
                await Task.Delay(150, ct).ConfigureAwait(false);
            }
        }
        finally
        {
            LogPeak(logger, peak, maxMiB);
        }
    }
}