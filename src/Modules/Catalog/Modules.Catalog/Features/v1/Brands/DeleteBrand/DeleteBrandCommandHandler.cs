using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Catalog.Contracts.v1.Brands;
using GhaylAI.Modules.Catalog.Data;
using GhaylAI.Modules.Catalog.Localization;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Catalog.Features.v1.Brands.DeleteBrand;

public sealed class DeleteBrandCommandHandler(CatalogDbContext dbContext)
    : ICommandHandler<DeleteBrandCommand, Unit>
{
    public async ValueTask<Unit> Handle(DeleteBrandCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var brand = await dbContext.Brands
            .FirstOrDefaultAsync(b => b.Id == command.BrandId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new NotFoundException($"Brand {command.BrandId} not found.")
                .Localized<CatalogResources>("Catalog.BrandNotFound", command.BrandId);

        dbContext.Brands.Remove(brand);
        await dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }
}
