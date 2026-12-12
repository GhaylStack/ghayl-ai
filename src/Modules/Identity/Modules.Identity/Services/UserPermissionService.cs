using Finbuckle.MultiTenant;
using Finbuckle.MultiTenant.Abstractions;
using GhaylAI.Framework.Caching;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Framework.Shared.Constants;
using GhaylAI.Framework.Shared.Identity.Claims;
using GhaylAI.Framework.Shared.Multitenancy;
using GhaylAI.Modules.Identity.Caching;
using GhaylAI.Modules.Identity.Contracts.Services;
using GhaylAI.Modules.Identity.Data;
using GhaylAI.Modules.Identity.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;

namespace GhaylAI.Modules.Identity.Services;

internal sealed class UserPermissionService(
    UserManager<GhaylUser> userManager,
    RoleManager<GhaylRole> roleManager,
    IdentityDbContext db,
    HybridCache cache,
    IMultiTenantContextAccessor<AppTenantInfo> tenantAccessor,
    IHttpContextAccessor httpContextAccessor,
    IServiceScopeFactory scopeFactory) : IUserPermissionService
{
    // Hoisted to avoid per-call allocations. Small payload (< 4 KB after base64), so compression
    // CPU beats the marginal network savings — disable it for this hot path.
    private static readonly HybridCacheEntryOptions EntryOptions = new()
    {
        Expiration = TimeSpan.FromHours(1),
        LocalCacheExpiration = TimeSpan.FromMinutes(2),
        Flags = HybridCacheEntryFlags.DisableCompression,
    };

    private static readonly string[] Tags = [CacheKeys.Tags.Permissions];

    public async Task<List<string>?> GetPermissionsAsync(string userId, CancellationToken cancellationToken)
    {
        var set = await GetOrLoadAsync(userId, cancellationToken).ConfigureAwait(false);

        // Copy to a new List<string> to preserve the public contract; ~50 ns is negligible vs the
        // JSON deserialization we'd otherwise pay per L1 hit without the [ImmutableObject] optimization.
        return [.. set.Values];
    }

    public async Task<bool> HasPermissionAsync(string userId, string permission, CancellationToken cancellationToken = default)
    {
        // Fast path: use the cached PermissionSet directly to avoid materializing a List<string>
        // just to check a single permission. Shares the cache entry with GetPermissionsAsync.
        var set = await GetOrLoadAsync(userId, cancellationToken).ConfigureAwait(false);
        return set.Contains(permission);
    }

    public async Task InvalidatePermissionCacheAsync(string userId, CancellationToken cancellationToken)
    {
        // Role and group mutations operate on the resolved tenant, including administrative overrides.
        await cache.RemoveAsync(CacheKeys.UserPermissions(ResolvedTenantId(), userId), cancellationToken).ConfigureAwait(false);
        await cache.RemoveAsync(CacheKeys.UserPermissions(userId), cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> HasCurrentPermissionAsync(string userId, string permission, CancellationToken cancellationToken)
    {
        string resolvedTenant = ResolvedTenantId();
        string ownerTenant = CallerTenantOtherThanResolved(userId, resolvedTenant) ?? resolvedTenant;
        // Load the effective direct and group grants using a fresh tenant-scoped Identity context.
        // The context and cached grants used before long-running work may be stale.
        var state = new FactoryState(userManager, roleManager, db, ownerTenant, scopeFactory, userId, RequireActive: true);
        var current = await LoadPermissionsAsync(state, cancellationToken).ConfigureAwait(false);
        return current.Contains(permission);
    }

    private ValueTask<PermissionSet> GetOrLoadAsync(string userId, CancellationToken cancellationToken)
    {
        // Stateless factory overload — the factory is a static method group, so the runtime
        // reuses a cached delegate and no closure is allocated per call (including L1 hits).
        var resolvedTenant = ResolvedTenantId();
        var homeTenant = CallerTenantOtherThanResolved(userId, resolvedTenant);
        var state = new FactoryState(userManager, roleManager, db, homeTenant, scopeFactory, userId);

        return cache.GetOrCreateAsync(
            CacheKeys.UserPermissions(homeTenant ?? resolvedTenant, userId),
            state,
            LoadPermissionsAsync,
            options: EntryOptions,
            tags: Tags,
            cancellationToken: cancellationToken);
    }

    private string ResolvedTenantId()
    {
        if (db.ResolvedTenantId is not { Length: > 0 } tenant ||
            !string.Equals(tenantAccessor.MultiTenantContext.TenantInfo?.Id, tenant, StringComparison.Ordinal))
            throw new UnauthorizedException();
        return tenant;
    }

    // When a root operator targets another tenant, the caller's own permissions belong
    // to the tenant of the effective token subject. Cache and load from that same identity.
    private string? CallerTenantOtherThanResolved(string userId, string resolvedTenant)
    {
        var caller = httpContextAccessor.HttpContext?.User;
        if (caller?.Identity?.IsAuthenticated != true
            || !string.Equals(caller.GetUserId(), userId, StringComparison.Ordinal)
            || caller.GetTenant() is not { Length: > 0 } claimTenant)
        {
            return null;
        }

        return string.Equals(claimTenant, resolvedTenant, StringComparison.Ordinal)
            ? null
            : claimTenant;
    }

    private static async ValueTask<PermissionSet> LoadPermissionsAsync(FactoryState s, CancellationToken ct)
    {
        if (s.HomeTenantId is not { } homeTenantId)
        {
            return await LoadInCurrentTenantAsync(s.UserManager, s.RoleManager, s.Db, s.UserId, s.RequireActive, ct).ConfigureAwait(false);
        }

        await using var scope = s.ScopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var homeTenant = await services.GetRequiredService<IMultiTenantStore<AppTenantInfo>>()
            .GetAsync(homeTenantId).ConfigureAwait(false)
            ?? throw new UnauthorizedException();
        services.GetRequiredService<IMultiTenantContextSetter>()
            .MultiTenantContext = new MultiTenantContext<AppTenantInfo>(homeTenant);

        return await LoadInCurrentTenantAsync(
            services.GetRequiredService<UserManager<GhaylUser>>(),
            services.GetRequiredService<RoleManager<GhaylRole>>(),
            services.GetRequiredService<IdentityDbContext>(),
            s.UserId,
            s.RequireActive,
            ct).ConfigureAwait(false);
    }

    private static async Task<PermissionSet> LoadInCurrentTenantAsync(
        UserManager<GhaylUser> userManager,
        RoleManager<GhaylRole> roleManager,
        IdentityDbContext db,
        string userId,
        bool requireActive,
        CancellationToken ct)
    {
        var user = await userManager.FindByIdAsync(userId).ConfigureAwait(false);
        _ = user ?? throw new UnauthorizedException();
        if (requireActive && !user.IsActive) return PermissionSet.Empty;

        var userRoles = await userManager.GetRolesAsync(user).ConfigureAwait(false);

        var directRoleIds = await roleManager.Roles
            .Where(r => userRoles.Contains(r.Name!))
            .Select(r => r.Id)
            .ToListAsync(ct).ConfigureAwait(false);

        // Group-derived roles confer permissions too — the JWT already unions them
        // (IdentityService.AddRoleClaimsAsync) and every group mutation invalidates this
        // cache entry, so the effective set must include roles reachable via UserGroups.
        var groupRoleIds = await db.GroupRoles
            .Where(gr => db.UserGroups
                .Where(ug => ug.UserId == userId)
                .Select(ug => ug.GroupId)
                .Contains(gr.GroupId))
            .Select(gr => gr.RoleId)
            .Distinct()
            .ToListAsync(ct).ConfigureAwait(false);

        var roleIds = directRoleIds.Union(groupRoleIds, StringComparer.Ordinal).ToList();

        if (roleIds.Count == 0)
        {
            return PermissionSet.Empty;
        }

        // Single query across all role IDs — cheaper than the old N+1 loop.
        var perms = await db.RoleClaims
            .Where(rc => roleIds.Contains(rc.RoleId) && rc.ClaimType == ClaimConstants.Permission)
            .Select(rc => rc.ClaimValue!)
            .Distinct()
            .ToListAsync(ct).ConfigureAwait(false);

        return perms.Count == 0
            ? PermissionSet.Empty
            : new PermissionSet([.. perms]);
    }

    // Struct state flows through HybridCache's TState parameter — avoids closure allocation.
    private readonly record struct FactoryState(
        UserManager<GhaylUser> UserManager,
        RoleManager<GhaylRole> RoleManager,
        IdentityDbContext Db,
        string? HomeTenantId,
        IServiceScopeFactory ScopeFactory,
        string UserId,
        bool RequireActive = false);
}
