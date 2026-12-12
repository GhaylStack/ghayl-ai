using Finbuckle.MultiTenant;
using Finbuckle.MultiTenant.Abstractions;
using GhaylAI.Framework.Shared.Multitenancy;
using GhaylAI.Modules.Identity.Domain;
using GhaylAI.Modules.Organizations.Contracts.Authorization;
using GhaylAI.Modules.Organizations.Contracts.v1;
using Integration.Tests.Infrastructure;
using Integration.Tests.Infrastructure.Extensions;
using Microsoft.AspNetCore.Identity;
using GhaylAI.Framework.Shared.Constants;
using GhaylAI.Modules.Identity.Contracts.Services;
using System.Security.Claims;

namespace Integration.Tests.Infrastructure;

internal sealed class OrganizationScenario(GhaylWebApplicationFactory factory)
{
    private const string Base = "/api/v1/organizations";
    internal async Task<(Guid Id, string Email)> CreateUserAsync(HttpClient admin, params string[] additionalPermissions)
    {
        string name = "org" + Guid.NewGuid().ToString("N")[..10];
        string email = name + "@example.com";
        var response = await admin.PostAsJsonAsync($"{TestConstants.IdentityBasePath}/register", new
        {
            firstName = name, lastName = "Member", userName = name, email,
            password = TestConstants.DefaultPassword, confirmPassword = TestConstants.DefaultPassword
        });
        response.EnsureSuccessStatusCode();
        string id = (await response.DeserializeAsync<RegisterResult>()).UserId;
        using var scope = factory.Services.CreateScope();
        var tenant = await scope.ServiceProvider.GetRequiredService<IMultiTenantStore<AppTenantInfo>>().GetAsync("root");
        scope.ServiceProvider.GetRequiredService<IMultiTenantContextSetter>().MultiTenantContext = new MultiTenantContext<AppTenantInfo>(tenant);
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<GhaylUser>>();
        var user = await manager.FindByIdAsync(id);
        user!.EmailConfirmed = true;
        (await manager.UpdateAsync(user)).Succeeded.ShouldBeTrue();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<GhaylRole>>();
        var role = new GhaylRole($"org-editor-{id}");
        (await roles.CreateAsync(role)).Succeeded.ShouldBeTrue();
        (await roles.AddClaimAsync(role, new Claim(ClaimConstants.Permission, OrganizationsPermissions.ManageHierarchy))).Succeeded.ShouldBeTrue();
        foreach (string permission in additionalPermissions)
        {
            (await roles.AddClaimAsync(role, new Claim(ClaimConstants.Permission, permission))).Succeeded.ShouldBeTrue();
        }
        (await manager.AddToRoleAsync(user, role.Name!)).Succeeded.ShouldBeTrue();
        return (Guid.Parse(id), email);
    }

    internal async Task RemoveTestRoleAsync(Guid userId)
    {
        using var scope = factory.Services.CreateScope();
        var tenant = await scope.ServiceProvider.GetRequiredService<IMultiTenantStore<AppTenantInfo>>().GetAsync("root");
        scope.ServiceProvider.GetRequiredService<IMultiTenantContextSetter>().MultiTenantContext = new MultiTenantContext<AppTenantInfo>(tenant);
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<GhaylUser>>();
        var user = await manager.FindByIdAsync(userId.ToString());
        (await manager.RemoveFromRoleAsync(user!, $"org-editor-{userId}")).Succeeded.ShouldBeTrue();
        await scope.ServiceProvider.GetRequiredService<IUserPermissionService>().InvalidatePermissionCacheAsync(userId.ToString(), CancellationToken.None);
    }

    internal static Task<Guid> TypeAsync(HttpClient client) =>
        PostIdAsync(client, "types", new { name = $"Type-{Guid.NewGuid():N}" });

    internal static Task<Guid> UnitAsync(HttpClient client, Guid typeId, Guid? parentId = null) =>
        PostIdAsync(client, "units", new { typeId, parentId, name = "Unit", code = Guid.NewGuid().ToString("N") });

    internal static Task<HttpResponseMessage> MoveAsync(HttpClient client, Guid id, Guid parentId) =>
        client.PutAsJsonAsync($"{Base}/units/{id}/parent", new { id, parentId });

    internal static async Task<Guid> PostIdAsync(HttpClient client, string path, object payload)
    {
        using var result = await client.PostAsJsonAsync($"{Base}/{path}", payload);
        result.StatusCode.ShouldBe(HttpStatusCode.OK, await result.Content.ReadAsStringAsync());
        return await result.DeserializeAsync<Guid>();
    }
}
