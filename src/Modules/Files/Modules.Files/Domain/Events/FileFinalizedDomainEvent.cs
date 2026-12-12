using GhaylAI.Framework.Core.Domain;
using GhaylAI.Modules.Files.Contracts.v1.DTOs;

namespace GhaylAI.Modules.Files.Domain.Events;

public sealed record FileFinalizedDomainEvent(
    Guid FileAssetId,
    string OwnerType,
    Guid? OwnerId,
    FileAssetStatus FinalStatus,
    Guid EventId,
    DateTimeOffset OccurredOnUtc) : DomainEvent(EventId, OccurredOnUtc);
