using GhaylAI.Modules.Catalog.Contracts.Dtos;
using Mediator;

namespace GhaylAI.Modules.Catalog.Contracts.v1.Products;

public sealed record GetProductByIdQuery(Guid ProductId) : IQuery<ProductDto>;
