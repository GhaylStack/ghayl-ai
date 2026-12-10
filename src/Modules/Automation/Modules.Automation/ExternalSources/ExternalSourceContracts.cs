namespace GhaylAI.Modules.Automation.ExternalSources;

public enum ExternalSourceProvider
{
    SharePoint,
    GoogleDrive,
    Mail,
    ErpFixture,
}

public sealed record ExternalSourceChange(string Id, string? Name, string? Revision, bool Removed);

public sealed record ExternalSourcePage(IReadOnlyList<ExternalSourceChange> Changes, string? NextCursor, string? Checkpoint);

public interface IExternalSourceAdapter
{
    ExternalSourceProvider Provider { get; }
    ExternalSourcePage ParsePage(string json);
}

public sealed record ExternalSourceScope(ExternalSourceProvider Provider, string TenantId, string ResourceId);

public sealed record ExternalSourceRequest(ExternalSourceScope Scope, string? Cursor);

public sealed record ExternalSourceFixtureResponse(
    ExternalSourceScope Scope,
    int StatusCode,
    string Json,
    IReadOnlyDictionary<string, string> ReadableText);

/// <summary>Supplies offline fixture pages and the text explicitly readable in that fixture.</summary>
public interface IExternalSourceFixtureTransport
{
    ValueTask<ExternalSourceFixtureResponse> ReadAsync(ExternalSourceRequest request, CancellationToken cancellationToken);
}

public enum ExternalSourceSyncStatus
{
    Synchronized,
    Denied,
    AuthorizationExpired,
    CheckpointExpired,
    Unavailable,
    InvalidResponse,
}

public sealed record ExternalSourceDocument(string Id, string Name, string Revision, string Text);
