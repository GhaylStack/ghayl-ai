using GhaylAI.Framework.Core.Domain;
using GhaylAI.Modules.Tickets.Contracts.Dtos;

namespace GhaylAI.Modules.Tickets.Domain.Events;

public sealed record TicketStatusChangedDomainEvent(
    Guid TicketId,
    TicketStatus PreviousStatus,
    TicketStatus NewStatus,
    Guid EventId,
    DateTimeOffset OccurredOnUtc) : DomainEvent(EventId, OccurredOnUtc);
