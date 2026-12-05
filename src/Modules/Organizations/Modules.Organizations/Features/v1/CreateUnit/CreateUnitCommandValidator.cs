using FluentValidation;
using GhaylAI.Modules.Organizations.Contracts.v1;
using GhaylAI.Modules.Organizations.Localization;
using Microsoft.Extensions.Localization;

namespace GhaylAI.Modules.Organizations.Features.v1.CreateUnit;

public sealed class CreateUnitCommandValidator : AbstractValidator<CreateUnitCommand>
{
    public CreateUnitCommandValidator(IStringLocalizer<OrganizationsResources> localizer)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(160).WithName(localizer["Organizations.Field.Name"]);
        RuleFor(x => x.Code).NotEmpty().MaximumLength(64).WithName(localizer["Organizations.Field.Code"]);
        RuleFor(x => x.ArabicName).MaximumLength(160).WithName(localizer["Organizations.Field.ArabicName"]);
        RuleFor(x => x.Description).MaximumLength(2000).WithName(localizer["Organizations.Field.Description"]);
        RuleFor(x => x.TypeId).NotEmpty().WithName(localizer["Organizations.Field.TypeId"]);
    }
}
