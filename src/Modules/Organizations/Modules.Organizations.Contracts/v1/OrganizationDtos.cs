namespace GhaylAI.Modules.Organizations.Contracts.v1;

public sealed record UnitTypeDto(
    Guid Id,
    string Name,
    string? ArabicName);

public sealed record UnitDto(
    Guid Id,
    Guid? ParentId,
    Guid TypeId,
    string Code,
    string Name,
    string? ArabicName,
    string? Description,
    bool IsActive,
    int SortOrder);

public sealed record MemberDto(
    Guid Id,
    Guid UserId,
    bool IsPrimary,
    DateTimeOffset ValidFromUtc,
    DateTimeOffset? ValidUntilUtc,
    DateTimeOffset? EndedOnUtc);

public sealed record GrantDto(
    Guid Id,
    Guid UserId,
    string Permission,
    bool IncludeDescendants,
    DateTimeOffset ValidFromUtc,
    DateTimeOffset? ValidUntilUtc,
    DateTimeOffset? RevokedOnUtc);

public sealed record ChangeDto(
    Guid Id,
    string Action,
    Guid? SubjectId,
    Guid? PreviousParentId,
    Guid? NewParentId,
    DateTimeOffset CreatedOnUtc,
    string? CreatedBy);

public sealed record UnitPage(
    IReadOnlyList<UnitDto> Items,
    int TotalCount);
