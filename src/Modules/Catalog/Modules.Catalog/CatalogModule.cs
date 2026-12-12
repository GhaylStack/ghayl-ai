using Asp.Versioning;
using GhaylAI.Framework.Eventing;
using GhaylAI.Framework.Persistence;
using GhaylAI.Framework.Shared.Constants;
using GhaylAI.Framework.Web.Modules;
using GhaylAI.Modules.Catalog.Authorization;
using GhaylAI.Modules.Catalog.Contracts.Authorization;
using GhaylAI.Modules.Catalog.Data;
using GhaylAI.Modules.Files.Contracts;
using GhaylAI.Modules.Catalog.Features.v1.Brands.CreateBrand;
using GhaylAI.Modules.Catalog.Features.v1.Brands.DeleteBrand;
using GhaylAI.Modules.Catalog.Features.v1.Brands.GetBrandById;
using GhaylAI.Modules.Catalog.Features.v1.Brands.ListTrashedBrands;
using GhaylAI.Modules.Catalog.Features.v1.Brands.RestoreBrand;
using GhaylAI.Modules.Catalog.Features.v1.Brands.SearchBrands;
using GhaylAI.Modules.Catalog.Features.v1.Brands.UpdateBrand;
using GhaylAI.Modules.Catalog.Features.v1.Categories.CreateCategory;
using GhaylAI.Modules.Catalog.Features.v1.Categories.DeleteCategory;
using GhaylAI.Modules.Catalog.Features.v1.Categories.GetCategoryById;
using GhaylAI.Modules.Catalog.Features.v1.Categories.GetCategoryTree;
using GhaylAI.Modules.Catalog.Features.v1.Categories.ListTrashedCategories;
using GhaylAI.Modules.Catalog.Features.v1.Categories.RestoreCategory;
using GhaylAI.Modules.Catalog.Features.v1.Categories.SearchCategories;
using GhaylAI.Modules.Catalog.Features.v1.Categories.UpdateCategory;
using GhaylAI.Modules.Catalog.Features.v1.Products.AddProductImage;
using GhaylAI.Modules.Catalog.Features.v1.Products.AdjustProductStock;
using GhaylAI.Modules.Catalog.Features.v1.Products.ChangeProductPrice;
using GhaylAI.Modules.Catalog.Features.v1.Products.CreateProduct;
using GhaylAI.Modules.Catalog.Features.v1.Products.DeleteProduct;
using GhaylAI.Modules.Catalog.Features.v1.Products.GetProductById;
using GhaylAI.Modules.Catalog.Features.v1.Products.ListTrashedProducts;
using GhaylAI.Modules.Catalog.Features.v1.Products.RemoveProductImage;
using GhaylAI.Modules.Catalog.Features.v1.Products.ReorderProductImages;
using GhaylAI.Modules.Catalog.Features.v1.Products.RestoreProduct;
using GhaylAI.Modules.Catalog.Features.v1.Products.SearchProducts;
using GhaylAI.Modules.Catalog.Features.v1.Products.SetProductThumbnail;
using GhaylAI.Modules.Catalog.Features.v1.Products.UpdateProduct;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;

[assembly: GhaylModule(typeof(GhaylAI.Modules.Catalog.CatalogModule), 600)]

namespace GhaylAI.Modules.Catalog;

public sealed class CatalogModule : IModule
{
    public void ConfigureServices(IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        PermissionConstants.Register(CatalogPermissions.All);

        builder.Services.AddHeroDbContext<CatalogDbContext>();
        builder.Services.AddScoped<IDbInitializer, CatalogDbInitializer>();

        // OwnerType=Product policy for Files module attachments (product images).
        builder.Services.AddScoped<IFileAccessPolicy, ProductFileAccessPolicy>();

        // Keeps persisted product-image URLs pointing at their FileAsset when Files moves its object.
        builder.Services.AddIntegrationEventHandlers(typeof(CatalogModule).Assembly);

        builder.Services.AddHealthChecks()
            .AddDbContextCheck<CatalogDbContext>(
                name: "db:catalog",
                failureStatus: HealthStatus.Unhealthy);
    }

    public void ConfigureMiddleware(IApplicationBuilder app)
    {
        // No custom middleware needed
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var versionSet = endpoints.NewApiVersionSet()
            .HasApiVersion(new ApiVersion(1))
            .ReportApiVersions()
            .Build();

        var group = endpoints
            .MapGroup("api/v{version:apiVersion}/catalog")
            .WithTags("Catalog")
            .WithApiVersionSet(versionSet)
            .RequireAuthorization();

        // Trash routes registered first so the literal `/trash` segment wins
        // over the catch-all `/{id:guid}`.
        group.MapListTrashedBrandsEndpoint();
        group.MapRestoreBrandEndpoint();
        group.MapCreateBrandEndpoint();
        group.MapUpdateBrandEndpoint();
        group.MapDeleteBrandEndpoint();
        group.MapGetBrandByIdEndpoint();
        group.MapSearchBrandsEndpoint();

        // Category /tree and /trash must be registered before /{categoryId:guid}
        // so the literal routes win.
        group.MapGetCategoryTreeEndpoint();
        group.MapListTrashedCategoriesEndpoint();
        group.MapRestoreCategoryEndpoint();
        group.MapCreateCategoryEndpoint();
        group.MapUpdateCategoryEndpoint();
        group.MapDeleteCategoryEndpoint();
        group.MapGetCategoryByIdEndpoint();
        group.MapSearchCategoriesEndpoint();

        group.MapListTrashedProductsEndpoint();
        group.MapRestoreProductEndpoint();
        group.MapCreateProductEndpoint();
        group.MapUpdateProductEndpoint();
        group.MapDeleteProductEndpoint();
        group.MapChangeProductPriceEndpoint();
        group.MapAdjustProductStockEndpoint();

        // Product images — collection sub-resource under /products/{id}/images.
        group.MapAddProductImageEndpoint();
        group.MapRemoveProductImageEndpoint();
        group.MapSetProductThumbnailEndpoint();
        group.MapReorderProductImagesEndpoint();

        group.MapGetProductByIdEndpoint();
        group.MapSearchProductsEndpoint();
    }
}
