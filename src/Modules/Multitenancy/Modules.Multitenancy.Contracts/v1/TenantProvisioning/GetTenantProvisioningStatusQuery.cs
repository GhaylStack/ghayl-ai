using GhaylAI.Modules.Multitenancy.Contracts.Dtos;
using Mediator;

namespace GhaylAI.Modules.Multitenancy.Contracts.v1.TenantProvisioning;

public sealed record GetTenantProvisioningStatusQuery(string TenantId) : IQuery<TenantProvisioningStatusDto>;