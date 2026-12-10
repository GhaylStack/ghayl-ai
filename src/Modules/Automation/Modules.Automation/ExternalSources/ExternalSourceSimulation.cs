using System.Text.Json;

namespace GhaylAI.Modules.Automation.ExternalSources;

/// <summary>Applies explicitly approved fixture pages. It has no network transport or production registration.</summary>
public sealed class ExternalSourceSimulation
{
    private const int MaxPages = 8;
    private const int MaxChanges = 128;
    private const int MaxDocuments = 512;
    private const int MaxJsonLength = 262_144;
    private const int MaxTextLength = 65_536;

    private readonly IExternalSourceFixtureTransport transport;
    private readonly Dictionary<ExternalSourceProvider, IExternalSourceAdapter> adapters;
    private readonly Dictionary<ExternalSourceScope, SourceState> sources;

    public ExternalSourceSimulation(IExternalSourceFixtureTransport transport,
        IEnumerable<IExternalSourceAdapter> adapters, IEnumerable<ExternalSourceScope> approvedScopes)
    {
        ArgumentNullException.ThrowIfNull(transport);
        ArgumentNullException.ThrowIfNull(adapters);
        ArgumentNullException.ThrowIfNull(approvedScopes);
        this.transport = transport;
        this.adapters = adapters.ToDictionary(adapter => adapter.Provider);
        sources = new();
        foreach (var scope in approvedScopes)
        {
            if (scope is null || !ValidMetadata(scope.TenantId, 128) || !ValidMetadata(scope.ResourceId, 256) ||
                !this.adapters.ContainsKey(scope.Provider))
                throw new ArgumentException("Every simulated source requires an explicit tenant, resource, and adapter.", nameof(approvedScopes));
            sources.Add(scope, new SourceState());
        }
    }

    public async Task<ExternalSourceSyncStatus> SyncAsync(string tenantId, ExternalSourceScope scope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (!string.Equals(tenantId, scope.TenantId, StringComparison.Ordinal) || !sources.TryGetValue(scope, out var state))
            return ExternalSourceSyncStatus.Denied;

        await state.Mutex.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            state.Available = false;
            return await ApplyPagesAsync(scope, state, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            state.Mutex.Release();
        }
    }

    public async Task<ExternalSourceDocument?> ReadAsync(string tenantId, ExternalSourceScope scope, string itemId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(itemId);
        if (!string.Equals(tenantId, scope.TenantId, StringComparison.Ordinal) || !sources.TryGetValue(scope, out var state))
            return null;

        await state.Mutex.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return state.Available ? state.Documents.GetValueOrDefault(itemId) : null;
        }
        finally
        {
            state.Mutex.Release();
        }
    }

    private async Task<ExternalSourceSyncStatus> ApplyPagesAsync(ExternalSourceScope scope, SourceState state, CancellationToken ct)
    {
        var pending = new Dictionary<string, ExternalSourceDocument>(state.Documents, StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        string? cursor = state.Checkpoint;
        if (cursor is not null)
            visited.Add(cursor);

        for (int pageIndex = 0; pageIndex < MaxPages; pageIndex++)
        {
            ct.ThrowIfCancellationRequested();
            ExternalSourceFixtureResponse response;
            try
            {
                response = await transport.ReadAsync(new ExternalSourceRequest(scope, cursor), ct).ConfigureAwait(false);
            }
            catch (Exception error) when (error is IOException or TimeoutException or HttpRequestException)
            {
                return ExternalSourceSyncStatus.Unavailable;
            }

            if (response is null || response.Scope != scope)
                return ExternalSourceSyncStatus.InvalidResponse;
            if (response.StatusCode != 200)
                return NonSuccess(response.StatusCode);
            if (response.Json is null || response.Json.Length > MaxJsonLength || response.ReadableText is null)
                return ExternalSourceSyncStatus.InvalidResponse;

            ExternalSourcePage page;
            try
            {
                page = adapters[scope.Provider].ParsePage(response.Json);
            }
            catch (Exception error) when (error is JsonException or InvalidDataException)
            {
                return ExternalSourceSyncStatus.InvalidResponse;
            }

            if (!ApplyChanges(page, response.ReadableText, pending))
                return ExternalSourceSyncStatus.InvalidResponse;

            if (page.NextCursor is { } next)
            {
                if (page.Checkpoint is not null || !ValidMetadata(next, 4_096) || !visited.Add(next))
                    return ExternalSourceSyncStatus.InvalidResponse;
                cursor = next;
                continue;
            }

            if (!ValidMetadata(page.Checkpoint, 4_096))
                return ExternalSourceSyncStatus.InvalidResponse;
            ct.ThrowIfCancellationRequested();
            state.Documents = pending;
            state.Checkpoint = page.Checkpoint;
            state.Available = true;
            return ExternalSourceSyncStatus.Synchronized;
        }

        return ExternalSourceSyncStatus.InvalidResponse;
    }

    private static bool ApplyChanges(ExternalSourcePage page, IReadOnlyDictionary<string, string> readableText,
        Dictionary<string, ExternalSourceDocument> documents)
    {
        if (page?.Changes is not { Count: <= MaxChanges })
            return false;
        var readable = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (id, text) in readableText)
        {
            if (readable.Count == MaxChanges || !ValidMetadata(id, 256) || text is null || text.Length > MaxTextLength ||
                !readable.TryAdd(id, text))
                return false;
        }

        foreach (var change in page.Changes)
        {
            if (change is null || !ValidMetadata(change.Id, 256))
                return false;
            if (change.Removed || !readable.TryGetValue(change.Id, out var text))
            {
                documents.Remove(change.Id);
                continue;
            }

            if (!ValidMetadata(change.Name, 512) || !ValidMetadata(change.Revision, 512))
                return false;
            documents[change.Id] = new ExternalSourceDocument(change.Id, change.Name!, change.Revision!, text);
            if (documents.Count > MaxDocuments)
                return false;
        }

        return true;
    }

    private static bool ValidMetadata(string? value, int maxLength) =>
        value is not null && value.Length <= maxLength && !string.IsNullOrWhiteSpace(value) && !value.Any(char.IsControl);

    private static ExternalSourceSyncStatus NonSuccess(int statusCode) => statusCode switch
    {
        401 => ExternalSourceSyncStatus.AuthorizationExpired,
        403 => ExternalSourceSyncStatus.Denied,
        410 => ExternalSourceSyncStatus.CheckpointExpired,
        408 or 429 or >= 500 and <= 599 => ExternalSourceSyncStatus.Unavailable,
        _ => ExternalSourceSyncStatus.InvalidResponse,
    };

    private sealed class SourceState
    {
        public SemaphoreSlim Mutex { get; } = new(1, 1);
        public Dictionary<string, ExternalSourceDocument> Documents { get; set; } = new(StringComparer.Ordinal);
        public string? Checkpoint { get; set; }
        public bool Available { get; set; }
    }
}
