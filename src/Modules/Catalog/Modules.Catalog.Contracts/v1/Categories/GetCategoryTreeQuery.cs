using GhaylAI.Modules.Catalog.Contracts.Dtos;
using Mediator;

namespace GhaylAI.Modules.Catalog.Contracts.v1.Categories;

public sealed record GetCategoryTreeQuery : IQuery<IReadOnlyList<CategoryTreeNodeDto>>;
