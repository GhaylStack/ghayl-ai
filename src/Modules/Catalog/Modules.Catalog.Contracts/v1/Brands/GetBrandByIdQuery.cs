using GhaylAI.Modules.Catalog.Contracts.Dtos;
using Mediator;

namespace GhaylAI.Modules.Catalog.Contracts.v1.Brands;

public sealed record GetBrandByIdQuery(Guid BrandId) : IQuery<BrandDto>;
