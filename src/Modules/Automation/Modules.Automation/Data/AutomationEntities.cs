using GhaylAI.Modules.Auditing.Contracts;

namespace GhaylAI.Modules.Automation.Data;

public sealed class AutomationWorkflow : IAuditExempt
{
    public Guid Id { get; internal set; } = Guid.CreateVersion7();
    public string TenantId { get; internal set; } = string.Empty;
    public Guid OwnerId { get; internal set; }
    public string Name { get; internal set; } = string.Empty;
    public int Revision { get; internal set; } = 1;
    public string StepsJson { get; internal set; } = "[]";
    public DateTimeOffset UpdatedOnUtc { get; internal set; }
}

public sealed class AutomationRun : IAuditExempt
{
    public Guid Id { get; internal set; } = Guid.CreateVersion7();
    public string TenantId { get; internal set; } = string.Empty;
    public Guid OwnerId { get; internal set; }
    public Guid WorkflowId { get; internal set; }
    public string WorkflowName { get; internal set; } = string.Empty;
    public int WorkflowRevision { get; internal set; }
    public string Status { get; internal set; } = "running";
    // Results contain identifiers and status only. Generated text stays in Knowledge's revocable history.
    public string ResultsJson { get; internal set; } = "[]";
    public DateTimeOffset StartedOnUtc { get; internal set; }
    public DateTimeOffset? CompletedOnUtc { get; internal set; }
}

public sealed class LocalConnector : IAuditExempt
{
    public Guid Id { get; internal set; } = Guid.CreateVersion7();
    public string TenantId { get; internal set; } = string.Empty;
    public Guid OwnerId { get; internal set; }
    public string Name { get; internal set; } = string.Empty;
    public string SourceId { get; internal set; } = string.Empty;
    public Guid CollectionId { get; internal set; }
    public int Revision { get; internal set; } = 1;
    public DateTimeOffset? LastSyncedOnUtc { get; internal set; }
    public string LastStatus { get; internal set; } = "never";
}

public sealed class ConnectorFile : IAuditExempt
{
    public Guid Id { get; internal set; } = Guid.CreateVersion7();
    public string TenantId { get; internal set; } = string.Empty;
    public Guid ConnectorId { get; internal set; }
    public string RelativePath { get; internal set; } = string.Empty;
    public string ContentHash { get; internal set; } = string.Empty;
    public Guid DocumentId { get; internal set; }
    public int DocumentVersion { get; internal set; }
}

public sealed class ConnectorSync : IAuditExempt
{
    public Guid Id { get; internal set; } = Guid.CreateVersion7();
    public string TenantId { get; internal set; } = string.Empty;
    public Guid ConnectorId { get; internal set; }
    public string Status { get; internal set; } = "running";
    public DateTimeOffset StartedOnUtc { get; internal set; }
    public DateTimeOffset? CompletedOnUtc { get; internal set; }
    public int Imported { get; internal set; }
    public int Updated { get; internal set; }
    public int Unchanged { get; internal set; }
    public int Missing { get; internal set; }
    public string? ErrorCode { get; internal set; }
    public string? FailedRelativePath { get; internal set; }
}
