using Mediator;

namespace GhaylAI.Modules.Organizations.Contracts.v1;

public sealed record ListUnitTypesQuery() : IQuery<List<UnitTypeDto>>;

public sealed record SearchUnitsQuery(string? Search, Guid? TypeId, bool? IsActive, int PageNumber = 1, int PageSize = 50) : IQuery<UnitPage>;

public sealed record GetUnitTreeQuery() : IQuery<List<UnitDto>>;

public sealed record GetUnitQuery(Guid Id) : IQuery<UnitDto>;

public sealed record GetMembershipsQuery(Guid Id) : IQuery<List<MemberDto>>;

public sealed record GetScopeGrantsQuery(Guid Id) : IQuery<List<GrantDto>>;

public sealed record GetUnitHistoryQuery(Guid Id) : IQuery<List<ChangeDto>>;
