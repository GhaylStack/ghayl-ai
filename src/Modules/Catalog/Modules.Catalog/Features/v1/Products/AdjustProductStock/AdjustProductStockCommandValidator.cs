using FluentValidation;
using GhaylAI.Modules.Catalog.Contracts.v1.Products;
using GhaylAI.Modules.Catalog.Localization;
using Microsoft.Extensions.Localization;

namespace GhaylAI.Modules.Catalog.Features.v1.Products.AdjustProductStock;

public sealed class AdjustProductStockCommandValidator : AbstractValidator<AdjustProductStockCommand>
{
    public AdjustProductStockCommandValidator(IStringLocalizer<CatalogResources> localizer)
    {
        RuleFor(x => x.ProductId).NotEmpty();
        RuleFor(x => x.Delta).NotEqual(0).WithMessage(_ => localizer["Validation.DeltaNonZero"]);
    }
}
