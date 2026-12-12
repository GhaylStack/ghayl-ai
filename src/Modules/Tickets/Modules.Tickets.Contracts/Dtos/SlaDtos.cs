namespace GhaylAI.Modules.Tickets.Contracts.Dtos;

public sealed record SlaPolicyDto(Guid Id, string Category, TicketPriority Priority, string Name, int Version,
    bool Current, bool Active, int FirstResponseMinutes, int ResolutionMinutes, Guid UnitId, bool Escalate,
    Guid? FallbackUserId, Guid ChangedBy, DateTime ChangedAtUtc);
public sealed record SlaTargetDto(string Kind, DateTime DueAtUtc, DateTime? ActualAtUtc, string Status,
    DateTime? BreachedAtUtc, string Escalation, Guid? RecipientId);
public sealed record TicketSlaDto(Guid PolicyId, int Version, Guid UnitId, IReadOnlyList<SlaTargetDto> Targets);
public sealed record SlaHistoryDto(string Action, string? Target, DateTime AtUtc, Guid? ActorId, Guid? RecipientId);
public sealed record SlaMetricsDto(int Covered, int Uncovered, int ResponsesMet, int ResponsesBreached,
    int ResolutionsMet, int ResolutionsBreached, int Escalated, int AwaitingRecipient, DateTime AsOfUtc);
