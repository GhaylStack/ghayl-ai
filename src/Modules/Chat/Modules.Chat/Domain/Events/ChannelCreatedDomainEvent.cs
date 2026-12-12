using GhaylAI.Framework.Core.Domain;
using GhaylAI.Modules.Chat.Contracts.v1.DTOs;

namespace GhaylAI.Modules.Chat.Domain.Events;

public sealed record ChannelCreatedDomainEvent(
    Guid ChannelId,
    ChannelType Type,
    string? Name,
    string CreatedByUserId,
    Guid EventId,
    DateTimeOffset OccurredOnUtc) : DomainEvent(EventId, OccurredOnUtc);
