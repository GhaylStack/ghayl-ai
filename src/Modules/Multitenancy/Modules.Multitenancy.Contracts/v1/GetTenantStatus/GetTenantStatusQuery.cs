using GhaylAI.Modules.Multitenancy.Contracts.Dtos;
using Mediator;

namespace GhaylAI.Modules.Multitenancy.Contracts.v1.GetTenantStatus;

public sealed record GetTenantStatusQuery(string TenantId) : IQuery<TenantStatusDto>;