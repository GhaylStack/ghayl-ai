using GhaylAI.Modules.Tickets.Contracts.Dtos;
using Mediator;

namespace GhaylAI.Modules.Tickets.Contracts.v1.Tickets;

public sealed record SaveSlaPolicyCommand(string Category, TicketPriority Priority, string Name, int ExpectedVersion,
    bool Active, int FirstResponseMinutes, int ResolutionMinutes, Guid UnitId, bool Escalate, Guid? FallbackUserId) : ICommand<Guid>;
public sealed record ListSlaPoliciesQuery : IQuery<IReadOnlyList<SlaPolicyDto>>;
public sealed record GetSlaMetricsQuery : IQuery<SlaMetricsDto>;
public sealed record GetSlaHistoryQuery(Guid TicketId) : IQuery<IReadOnlyList<SlaHistoryDto>>;

public sealed record SlaUnitDto(Guid Id, string Name, string? ArabicName);
public sealed record ListSlaUnitsQuery : IQuery<IReadOnlyList<SlaUnitDto>>;
