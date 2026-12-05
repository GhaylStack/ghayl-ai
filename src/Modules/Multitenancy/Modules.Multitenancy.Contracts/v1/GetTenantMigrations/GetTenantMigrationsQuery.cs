using GhaylAI.Modules.Multitenancy.Contracts.Dtos;
using Mediator;

namespace GhaylAI.Modules.Multitenancy.Contracts.v1.GetTenantMigrations;

public sealed record GetTenantMigrationsQuery : IQuery<IReadOnlyCollection<TenantMigrationStatusDto>>;