using GhaylAI.Modules.Knowledge.Contracts;

namespace GhaylAI.Modules.Automation.Contracts;

public sealed record WorkflowStep(string Name, string Task, string Prompt, Guid CollectionId,
    Guid? DocumentId = null, bool UsePreviousDocument = false, string Language = "ar", string? RetrievalMode = null,
    Guid? NodeId = null, IReadOnlyList<Guid>? DependsOn = null, Guid? SourceNodeId = null, WorkflowCondition? When = null);
public sealed record WorkflowCondition(Guid NodeId, string Outcome);
public sealed record WorkflowRequest(string Name, IReadOnlyList<WorkflowStep> Steps, int? Revision = null);
public sealed record WorkflowDto(Guid Id, string Name, int Revision, DateTimeOffset UpdatedOnUtc, IReadOnlyList<WorkflowStep> Steps);
public sealed record WorkflowPreviewDto(Guid WorkflowId, int WorkflowRevision, bool IsGraph, IReadOnlyList<WorkflowPreviewStepDto> Steps,
    string PreviewFingerprint = "");
public sealed record WorkflowPreviewStepDto(int Ordinal, Guid? NodeId, string Task, string Language, string? RetrievalMode,
    Guid CollectionId, Guid? DocumentId, int? ObservedDocumentVersion, bool UsePreviousDocument,
    IReadOnlyList<Guid> DependsOn, Guid? SourceNodeId, WorkflowCondition? When);
public sealed record WorkflowRunDto(Guid Id, Guid WorkflowId, string WorkflowName, int WorkflowRevision, string Status,
    DateTimeOffset StartedOnUtc, DateTimeOffset? CompletedOnUtc, IReadOnlyList<WorkflowStepResultDto> Steps,
    bool RequiresReconciliation = false);
public sealed record WorkflowStepResultDto(int Ordinal, string Name, string Task, string Status, string? ErrorCode,
    string Answer, IReadOnlyList<CitationDto> Citations, bool AccessRevoked, Guid? ConversationId,
    Guid? NodeId = null, bool RequiresReconciliation = false);
public sealed record SourceDto(string Id, string Label);
public sealed record ConnectorRequest(string Name, string SourceId, Guid CollectionId, int? Revision = null);
public sealed record ConnectorDto(Guid Id, string Name, string SourceId, Guid CollectionId, int Revision,
    DateTimeOffset? LastSyncedOnUtc, string LastStatus);
public sealed record ConnectorSyncDto(Guid Id, Guid ConnectorId, string Status, DateTimeOffset StartedOnUtc,
    DateTimeOffset? CompletedOnUtc, int Imported, int Updated, int Unchanged, int Missing, string? ErrorCode, string? FailedRelativePath = null);
public sealed record SourceReference(Guid DocumentId, int DocumentVersion, Guid ChunkId);
