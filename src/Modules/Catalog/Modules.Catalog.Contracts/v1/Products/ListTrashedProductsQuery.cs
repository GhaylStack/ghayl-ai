using GhaylAI.Framework.Shared.Persistence;
using GhaylAI.Modules.Catalog.Contracts.Dtos;
using Mediator;

namespace GhaylAI.Modules.Catalog.Contracts.v1.Products;

public sealed record ListTrashedProductsQuery(int PageNumber = 1, int PageSize = 20)
    : IQuery<PagedResponse<ProductDto>>;
