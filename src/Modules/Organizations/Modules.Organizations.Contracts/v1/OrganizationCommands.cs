using Mediator;

namespace GhaylAI.Modules.Organizations.Contracts.v1;

public sealed record SaveUnitTypeCommand(
    Guid? Id,
    string Name,
    string? ArabicName) : ICommand<Guid>;

public sealed record CreateUnitCommand(
    Guid? ParentId,
    Guid TypeId,
    string Code,
    string Name,
    string? ArabicName,
    string? Description,
    int SortOrder) : ICommand<Guid>;

public sealed record UpdateUnitCommand(
    Guid Id,
    Guid TypeId,
    string Code,
    string Name,
    string? ArabicName,
    string? Description,
    int SortOrder) : ICommand<Guid>;

public sealed record MoveUnitCommand(
    Guid Id,
    Guid? ParentId) : ICommand<Guid>;

public sealed record SetUnitActivityCommand(
    Guid Id,
    bool IsActive) : ICommand<Guid>;

public sealed record AddMembershipCommand(
    Guid Id,
    Guid UserId,
    bool IsPrimary,
    DateTimeOffset ValidFromUtc,
    DateTimeOffset? ValidUntilUtc) : ICommand<Guid>;

public sealed record EndMembershipCommand(
    Guid Id,
    Guid RecordId) : ICommand<Guid>;

public sealed record AddScopeGrantCommand(
    Guid Id,
    Guid UserId,
    string Permission,
    bool IncludeDescendants,
    DateTimeOffset ValidFromUtc,
    DateTimeOffset? ValidUntilUtc) : ICommand<Guid>;

public sealed record RevokeScopeGrantCommand(
    Guid Id,
    Guid RecordId) : ICommand<Guid>;
