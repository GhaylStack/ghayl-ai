using FluentValidation;
using GhaylAI.Modules.Workflows.Contracts.v1;

namespace GhaylAI.Modules.Workflows.Features.v1.CreateWorkflowRequest;

public sealed class CreateWorkflowRequestCommandValidator : AbstractValidator<CreateWorkflowRequestCommand>
{
    public CreateWorkflowRequestCommandValidator()
    {
        RuleFor(x => x.VersionId).NotEmpty();
        RuleFor(x => x.Subject).NotEmpty().MaximumLength(240);
        RuleFor(x => x.SourceType).MaximumLength(80);
        RuleFor(x => x.SourceId).MaximumLength(180);
        RuleFor(x => x).Must(x => string.IsNullOrWhiteSpace(x.SourceType) == string.IsNullOrWhiteSpace(x.SourceId));
    }
}
