using FluentValidation;
using GhaylAI.Modules.Multitenancy.Contracts.v1.ChangeTenantActivation;

namespace GhaylAI.Modules.Multitenancy.Features.v1.ChangeTenantActivation;

internal sealed class ChangeTenantActivationCommandValidator : AbstractValidator<ChangeTenantActivationCommand>
{
    public ChangeTenantActivationCommandValidator() =>
       RuleFor(t => t.TenantId)
           .NotEmpty();
}