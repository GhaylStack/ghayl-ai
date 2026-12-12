using Mediator;

namespace GhaylAI.Modules.Workflows.Contracts.v1;

public sealed record WorkflowUnitDto(Guid Id, string Name, string? ArabicName);
public sealed record ListWorkflowUnitsQuery(string Permission) : IQuery<IReadOnlyList<WorkflowUnitDto>>;

public sealed record ApprovalStep(string Name, string AssigneeKind, Guid TargetId);
public sealed record DefinitionVersionDto(Guid Id, Guid FamilyId, int Version, Guid UnitId, string Name,
    bool PreventSelfApproval, bool Active, IReadOnlyList<ApprovalStep> Steps);
public sealed record WorkflowRequestDto(Guid Id, Guid VersionId, Guid UnitId, Guid RequesterId, string Subject,
    string? SourceType, string? SourceId, string Status, int Step, int Revision);
public sealed record WorkflowDecisionDto(int Revision, string Action, string Status, int Step, Guid ActorId,
    Guid? GrantorId, Guid? DelegationId, string? Comment, DateTimeOffset At);
public sealed record WorkflowDetailsDto(WorkflowRequestDto Request, DefinitionVersionDto Definition,
    IReadOnlyList<WorkflowDecisionDto> History, IReadOnlyList<Guid> Attachments, bool CanDecide, bool CanEdit);
public sealed record WorkflowDelegationDto(Guid Id, Guid UnitId, Guid GrantorId, Guid DelegateId, string Permission,
    DateTimeOffset StartsAt, DateTimeOffset EndsAt, DateTimeOffset? RevokedAt);

public sealed record SaveWorkflowVersionCommand(Guid? FamilyId, Guid UnitId, string Name,
    bool PreventSelfApproval, IReadOnlyList<ApprovalStep> Steps) : ICommand<Guid>;
public sealed record ActivateWorkflowVersionCommand(Guid Id) : ICommand<Guid>;
public sealed record CreateWorkflowRequestCommand(Guid VersionId, string Subject, string? SourceType, string? SourceId) : ICommand<Guid>;
public sealed record ActOnWorkflowCommand(Guid Id, int ExpectedRevision, string Action, string? Comment, Guid? DelegationId) : ICommand<Guid>;
public sealed record GrantWorkflowDelegationCommand(Guid UnitId, Guid DelegateId, string Permission,
    DateTimeOffset StartsAt, DateTimeOffset EndsAt) : ICommand<Guid>;
public sealed record RevokeWorkflowDelegationCommand(Guid Id) : ICommand<Guid>;
public sealed record AttachWorkflowFileCommand(Guid Id, Guid FileId) : ICommand<Guid>;
public sealed record ListWorkflowDefinitionsQuery : IQuery<IReadOnlyList<DefinitionVersionDto>>;
public sealed record ListMyWorkflowRequestsQuery : IQuery<IReadOnlyList<WorkflowRequestDto>>;
public sealed record ListWorkflowTasksQuery : IQuery<IReadOnlyList<WorkflowRequestDto>>;
public sealed record GetWorkflowRequestQuery(Guid Id) : IQuery<WorkflowDetailsDto>;
public sealed record ListWorkflowDelegationsQuery : IQuery<IReadOnlyList<WorkflowDelegationDto>>;
