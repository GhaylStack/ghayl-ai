using GhaylAI.Framework.Shared.Persistence;
using GhaylAI.Modules.Catalog.Contracts.Dtos;
using Mediator;

namespace GhaylAI.Modules.Catalog.Contracts.v1.Categories;

public sealed record ListTrashedCategoriesQuery(int PageNumber = 1, int PageSize = 20)
    : IQuery<PagedResponse<CategoryDto>>;
