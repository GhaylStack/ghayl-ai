using FluentValidation;
using GhaylAI.Modules.Workflows.Contracts.v1;
using P = GhaylAI.Modules.Workflows.Contracts.WorkflowPermissions;

namespace GhaylAI.Modules.Workflows.Features.v1.GrantWorkflowDelegation;

public sealed class GrantWorkflowDelegationCommandValidator : AbstractValidator<GrantWorkflowDelegationCommand>
{
    public GrantWorkflowDelegationCommandValidator()
    {
        RuleFor(x => x.UnitId).NotEmpty();
        RuleFor(x => x.DelegateId).NotEmpty();
        RuleFor(x => x.Permission).Equal(P.Approve);
        RuleFor(x => x.StartsAt).NotEmpty();
        RuleFor(x => x.EndsAt).GreaterThan(x => x.StartsAt);
    }
}
