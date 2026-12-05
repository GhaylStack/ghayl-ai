using Microsoft.Extensions.Options;
using Microsoft.Playwright;

namespace GhaylAI.Modules.Reporting.Rendering;

/// <summary>Owns the browser process for one API instance. Request contexts belong to the caller.</summary>
public sealed class SharedChromium(IOptions<ReportingOptions> options) : IAsyncDisposable, IDisposable
{
    private readonly Lock _gate = new();
    private IPlaywright? _driver;
    private Task<IBrowser>? _launch;
    private IBrowser? _browser;
    private bool _disposed;

    internal Task<IBrowser> GetBrowserAsync(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            cancellationToken.ThrowIfCancellationRequested();
            if (_launch is null || _launch.IsFaulted || _launch.IsCanceled ||
                (_launch.IsCompletedSuccessfully && _browser is not { IsConnected: true }))
                _launch = StartAsync();

            // Cancelling one request must leave an in-progress shared launch available to the next.
            return _launch.WaitAsync(cancellationToken);
        }
    }

    private async Task<IBrowser> StartAsync()
    {
        _driver?.Dispose();
        _driver = await Playwright.CreateAsync().ConfigureAwait(false);
        _browser = await _driver.Chromium.LaunchAsync(new()
        {
            Channel = "chromium",
            ChromiumSandbox = true,
            Timeout = options.Value.TimeoutSeconds * 1000
        }).ConfigureAwait(false);
        return _browser;
    }

    public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();

    public async ValueTask DisposeAsync()
    {
        Task<IBrowser>? launch;
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            launch = _launch;
        }

        try
        {
            if (launch is null) return;
            IBrowser browser;
            try { browser = await launch.ConfigureAwait(false); }
            catch (PlaywrightException) when (launch.IsFaulted) { return; }
            if (browser.IsConnected) await browser.CloseAsync().ConfigureAwait(false);
        }
        finally
        {
            _driver?.Dispose();
        }
    }
}
