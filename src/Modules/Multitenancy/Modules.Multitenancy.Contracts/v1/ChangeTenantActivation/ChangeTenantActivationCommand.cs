using GhaylAI.Modules.Multitenancy.Contracts.Dtos;
using Mediator;

namespace GhaylAI.Modules.Multitenancy.Contracts.v1.ChangeTenantActivation;

public sealed record ChangeTenantActivationCommand(string TenantId, bool IsActive)
    : ICommand<TenantLifecycleResultDto>;