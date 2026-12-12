using System.Runtime.CompilerServices;
using GhaylAI.Framework.Shared.Constants;
using GhaylAI.Framework.Shared.Multitenancy;
using GhaylAI.Modules.Identity.Contracts.DTOs;
using GhaylAI.Modules.Identity.Contracts.v1.Permissions.GetPermissionCatalog;
using Finbuckle.MultiTenant.Abstractions;
using Mediator;

namespace GhaylAI.Modules.Identity.Features.v1.Permissions.GetPermissionCatalog;

public sealed class GetPermissionCatalogQueryHandler(
    IMultiTenantContextAccessor<AppTenantInfo> tenantAccessor)
    : IQueryHandler<GetPermissionCatalogQuery, IReadOnlyList<PermissionCatalogEntryDto>>
{
    // Cache only immutable descriptions. Resolve the caller's tenant on every request.
    // A late registration publishes a new list and the old entry can be collected.
    private static readonly ConditionalWeakTable<IReadOnlyList<GhaylPermission>, Catalog> Catalogs = new();

    private sealed class Catalog(IReadOnlyList<GhaylPermission> source)
    {
        public IReadOnlyList<PermissionCatalogEntryDto> Admin { get; } = Build(source, false);
        public IReadOnlyList<PermissionCatalogEntryDto> Root { get; } = Build(source, true);

        private static System.Collections.ObjectModel.ReadOnlyCollection<PermissionCatalogEntryDto> Build(IReadOnlyList<GhaylPermission> all, bool root) =>
            Array.AsReadOnly(all.Where(p => root || !p.IsRoot).OrderBy(p => p.IsRoot)
                .Select(p => new PermissionCatalogEntryDto(p.Name, p.Description, p.Resource, p.Action, p.IsBasic, p.IsRoot))
                .ToArray());
    }

    public ValueTask<IReadOnlyList<PermissionCatalogEntryDto>> Handle(
        GetPermissionCatalogQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var tenantId = tenantAccessor.MultiTenantContext.TenantInfo?.Id;
        bool isRoot = string.Equals(tenantId, MultitenancyConstants.Root.Id, StringComparison.Ordinal);

        Catalog catalog = Catalogs.GetValue(PermissionConstants.All, static source => new Catalog(source));
        return ValueTask.FromResult(isRoot ? catalog.Root : catalog.Admin);
    }
}
