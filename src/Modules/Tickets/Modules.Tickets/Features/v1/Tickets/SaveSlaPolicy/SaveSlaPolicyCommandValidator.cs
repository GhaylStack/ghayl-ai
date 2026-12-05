using FluentValidation;
using GhaylAI.Modules.Tickets.Contracts.v1.Tickets;

namespace GhaylAI.Modules.Tickets.Features.v1.Tickets.SaveSlaPolicy;

public sealed class SaveSlaPolicyCommandValidator : AbstractValidator<SaveSlaPolicyCommand>
{
    public SaveSlaPolicyCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(160);
        RuleFor(x => x.Category).NotEmpty().MaximumLength(80);
        RuleFor(x => x.Priority).IsInEnum();
        RuleFor(x => x.UnitId).NotEmpty();
        RuleFor(x => x.ExpectedVersion).GreaterThanOrEqualTo(0);
        RuleFor(x => x.FirstResponseMinutes).InclusiveBetween(1, 525600);
        RuleFor(x => x.ResolutionMinutes).InclusiveBetween(1, 525600);
    }
}
