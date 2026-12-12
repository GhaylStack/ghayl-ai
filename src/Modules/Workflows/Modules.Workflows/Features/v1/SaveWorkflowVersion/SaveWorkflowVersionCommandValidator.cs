using FluentValidation;
using GhaylAI.Modules.Workflows.Contracts.v1;

namespace GhaylAI.Modules.Workflows.Features.v1.SaveWorkflowVersion;

public sealed class SaveWorkflowVersionCommandValidator : AbstractValidator<SaveWorkflowVersionCommand>
{
    public SaveWorkflowVersionCommandValidator()
    {
        RuleFor(x => x.UnitId).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(160);
        RuleFor(x => x.Steps).NotEmpty().Must(s => s is { Count: <= 64 });
        RuleForEach(x => x.Steps).NotNull().ChildRules(step =>
        {
            step.RuleFor(x => x.Name).NotEmpty().MaximumLength(160);
            step.RuleFor(x => x.AssigneeKind).Must(k => k is "User" or "Unit" or "Role");
            step.RuleFor(x => x.TargetId).NotEmpty();
        });
    }
}
