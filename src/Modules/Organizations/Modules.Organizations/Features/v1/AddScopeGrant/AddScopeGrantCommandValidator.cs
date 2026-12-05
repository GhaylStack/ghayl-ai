using FluentValidation;
using GhaylAI.Modules.Organizations.Contracts.v1;
using GhaylAI.Modules.Organizations.Localization;
using Microsoft.Extensions.Localization;

namespace GhaylAI.Modules.Organizations.Features.v1.AddScopeGrant;

public sealed class AddScopeGrantCommandValidator : AbstractValidator<AddScopeGrantCommand>
{
    public AddScopeGrantCommandValidator(IStringLocalizer<OrganizationsResources> localizer)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        RuleFor(x => x.Permission).NotEmpty().MaximumLength(160).WithName(localizer["Organizations.Field.Permission"]);
        RuleFor(x => x.Id).NotEmpty().WithName(localizer["Organizations.Field.Id"]);
        RuleFor(x => x.UserId).NotEmpty().WithName(localizer["Organizations.Field.UserId"]);
        RuleFor(x => x.ValidFromUtc).NotEmpty().WithName(localizer["Organizations.Field.ValidFromUtc"]);
        RuleFor(x => x.ValidUntilUtc).Must((x, end) => end is null || end > x.ValidFromUtc)
            .WithMessage(_ => localizer["Organizations.Period"]);
    }
}
