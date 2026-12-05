using GhaylAI.Modules.Auditing.Contracts.Dtos;
using Mediator;

namespace GhaylAI.Modules.Auditing.Contracts.v1.GetAuditById;

public sealed record GetAuditByIdQuery(Guid Id) : IQuery<AuditDetailDto>;