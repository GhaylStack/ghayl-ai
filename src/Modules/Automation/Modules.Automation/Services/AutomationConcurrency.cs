namespace GhaylAI.Modules.Automation.Services;

/// <summary>Bounds simultaneous work within one API process; database revision checks also protect each connector.</summary>
public sealed class AutomationConcurrency : IDisposable
{
    private readonly SemaphoreSlim _runs = new(2);
    private readonly SemaphoreSlim _syncs = new(1);
    internal Task<bool> TryRunAsync(CancellationToken ct) => _runs.WaitAsync(0, ct);
    internal Task<bool> TrySyncAsync(CancellationToken ct) => _syncs.WaitAsync(0, ct);
    internal void ReleaseRun() => _runs.Release();
    internal void ReleaseSync() => _syncs.Release();
    public void Dispose()
    {
        _runs.Dispose();
        _syncs.Dispose();
    }
}
