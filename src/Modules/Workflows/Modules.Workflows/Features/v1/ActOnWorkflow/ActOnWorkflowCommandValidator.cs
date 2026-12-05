using FluentValidation;
using GhaylAI.Modules.Workflows.Contracts.v1;

namespace GhaylAI.Modules.Workflows.Features.v1.ActOnWorkflow;

public sealed class ActOnWorkflowCommandValidator : AbstractValidator<ActOnWorkflowCommand>
{
    public ActOnWorkflowCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.ExpectedRevision).GreaterThan(0);
        RuleFor(x => x.Action).Must(a => a is "Submit" or "Cancel" or "Approve" or "Reject" or "Return");
        RuleFor(x => x.Comment).MaximumLength(2000);
    }
}
