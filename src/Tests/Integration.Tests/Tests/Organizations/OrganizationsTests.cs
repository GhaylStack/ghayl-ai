using static Integration.Tests.Infrastructure.OrganizationScenario;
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

namespace Integration.Tests.Tests.Organizations;

[Collection(GhaylCollectionDefinition.Name)]
public sealed class OrganizationsTests(GhaylWebApplicationFactory factory)
{
    private const string Base = "/api/v1/organizations";
    private readonly OrganizationScenario _scenario = new(factory);
    private readonly AuthHelper _auth = new(factory);

    [Fact]
    public async Task Reciprocal_moves_serialize_and_preserve_a_valid_tree()
    {
        using var client = await _auth.CreateRootAdminClientAsync();
        var type = await TypeAsync(client);
        var a = await UnitAsync(client, type);
        var b = await UnitAsync(client, type);
        var both = await Task.WhenAll(MoveAsync(client, a, b), MoveAsync(client, b, a));
        both.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(1);
        both.Count(r => r.StatusCode == HttpStatusCode.Conflict).ShouldBe(1);
        (await MoveAsync(client, a, a)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var parent = both[0].IsSuccessStatusCode ? b : a;
        (await client.PutAsJsonAsync($"{Base}/units/{parent}/activity", new { id = parent, isActive = false }))
            .StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Effective_scope_is_specific_live_and_filtered_before_pagination()
    {
        using var admin = await _auth.CreateRootAdminClientAsync();
        var type = await TypeAsync(admin);
        var root = await UnitAsync(admin, type);
        var child = await UnitAsync(admin, type, root);
        var other = await UnitAsync(admin, type);
        var (userId, email) = await _scenario.CreateUserAsync(admin);
        using var user = await _auth.CreateAuthenticatedClientAsync(email, TestConstants.DefaultPassword);
        var now = DateTimeOffset.UtcNow;

        var member = new { id = child, userId, isPrimary = true, validFromUtc = now.AddDays(-1) };
        await PostIdAsync(admin, $"units/{child}/memberships", member);
        (await admin.PostAsJsonAsync($"{Base}/units/{other}/memberships", member)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await admin.PutAsJsonAsync($"{Base}/units/{child}/activity", new { id = child, isActive = false }))
            .StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await user.GetAsync($"{Base}/units/{child}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        async Task<Guid> Grant(bool descendants, DateTimeOffset? end = null) =>
            await PostIdAsync(admin, $"units/{root}/grants", new { id = root, userId, permission = OrganizationsPermissions.View,
                includeDescendants = descendants, validFromUtc = now.AddDays(-2), validUntilUtc = end });
        await Grant(true, now.AddDays(-1));
        (await user.GetAsync($"{Base}/units/{root}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var direct = await Grant(false);
        (await user.GetAsync($"{Base}/units/{root}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await user.GetAsync($"{Base}/units/{child}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await admin.PostAsync($"{Base}/units/{root}/grants/{direct}/revoke", null)).EnsureSuccessStatusCode();
        var inherited = await Grant(true);
        var leaf = await UnitAsync(admin, type, child);
        (await admin.PutAsJsonAsync($"{Base}/units/{leaf}/activity", new { id = leaf, isActive = false }))
            .StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await user.GetAsync($"{Base}/units/{child}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await user.GetAsync($"{Base}/units/{child}/memberships")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var update = new { id = child, typeId = type, code = "edited", name = "Edited unit" };
        (await user.PutAsJsonAsync($"{Base}/units/{child}", update)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        await PostIdAsync(admin, $"units/{child}/grants", new { id = child, userId, permission = OrganizationsPermissions.ManageHierarchy,
            validFromUtc = now.AddMinutes(-1) });
        (await user.PutAsJsonAsync($"{Base}/units/{child}", update)).EnsureSuccessStatusCode();
        await _scenario.RemoveTestRoleAsync(userId);
        (await user.PutAsJsonAsync($"{Base}/units/{child}", update)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await user.PutAsJsonAsync($"{Base}/units/{root}/parent", new { id = root, parentId = other }))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var page = await user.GetFromJsonAsync<UnitPage>($"{Base}/units?pageNumber=2&pageSize=1");
        page!.TotalCount.ShouldBe(3);
        page.Items.Count.ShouldBe(1);
        (await MoveAsync(admin, child, other)).EnsureSuccessStatusCode();
        (await user.GetAsync($"{Base}/units/{child}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await admin.GetFromJsonAsync<List<MemberDto>>($"{Base}/units/{child}/memberships"))!.Single().UserId.ShouldBe(userId);
        (await admin.PostAsync($"{Base}/units/{root}/grants/{inherited}/revoke", null)).EnsureSuccessStatusCode();
        (await user.GetFromJsonAsync<UnitPage>($"{Base}/units?pageNumber=1&pageSize=10"))!.TotalCount.ShouldBe(0);

        var self = (await admin.GetFromJsonAsync<UserDto>($"{TestConstants.IdentityBasePath}/profile"))!.Id;
        var grantUrl = $"{Base}/units/{root}/grants";
        (await admin.PostAsJsonAsync(grantUrl, new { id = root, userId = self, permission = OrganizationsPermissions.View,
            validFromUtc = now })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await admin.PostAsJsonAsync(grantUrl, new { id = root, userId, permission = OrganizationsPermissions.AccessAll,
            validFromUtc = now })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Other_tenant_cannot_read_edit_move_or_assign_a_foreign_user()
    {
        using var admin = await _auth.CreateRootAdminClientAsync();
        var rootType = await TypeAsync(admin);
        var foreign = await UnitAsync(admin, rootType);
        var tenantId = $"org-{Guid.NewGuid():N}"[..15];
        var email = $"{tenantId}@example.com";
        (await admin.PostAsJsonAsync(TestConstants.TenantsBasePath, new { id = tenantId, name = tenantId,
            adminEmail = email, adminPassword = TestConstants.DefaultPassword, issuer = tenantId })).EnsureSuccessStatusCode();
        await TenantProvisioningWait.WaitForProvisioningAsync(admin, tenantId);
        using var other = await _auth.CreateAuthenticatedClientAsync(email, TestConstants.DefaultPassword, tenantId);
        var own = await UnitAsync(other, await TypeAsync(other));
        (await other.GetAsync($"{Base}/units/{foreign}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await MoveAsync(other, own, foreign)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await other.PutAsJsonAsync($"{Base}/units/{foreign}/activity", new { id = foreign, isActive = false }))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var profile = await admin.GetFromJsonAsync<UserDto>($"{TestConstants.IdentityBasePath}/profile");
        (await other.PostAsJsonAsync($"{Base}/units/{own}/memberships", new { id = own, userId = profile!.Id,
            isPrimary = true, validFromUtc = DateTimeOffset.UtcNow })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        admin.DefaultRequestHeaders.Remove("tenant");
        admin.DefaultRequestHeaders.Add("tenant", tenantId);
        (await admin.GetAsync($"{Base}/units/{own}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Primary_periods_are_serialized_and_deactivation_retains_assignment_history()
    {
        using var admin = await _auth.CreateRootAdminClientAsync();
        var type = await TypeAsync(admin);
        var a = await UnitAsync(admin, type);
        var b = await UnitAsync(admin, type);
        var (userId, _) = await _scenario.CreateUserAsync(admin);
        var now = DateTimeOffset.UtcNow;
        async Task<HttpResponseMessage> Assign(Guid unit, bool primary, DateTimeOffset from, DateTimeOffset? until) =>
            await admin.PostAsJsonAsync($"{Base}/units/{unit}/memberships", new { id = unit, userId, isPrimary = primary,
                validFromUtc = from, validUntilUtc = until });

        var results = await Task.WhenAll(Assign(a, true, now, now.AddDays(2)), Assign(b, true, now, now.AddDays(2)));
        results.Count(x => x.StatusCode == HttpStatusCode.OK).ShouldBe(1);
        results.Count(x => x.StatusCode == HttpStatusCode.Conflict).ShouldBe(1);
        var assigned = results[0].IsSuccessStatusCode ? a : b;
        var other = assigned == a ? b : a;
        (await Assign(other, false, now, now.AddDays(1))).EnsureSuccessStatusCode();
        (await Assign(assigned, false, now, now.AddDays(1))).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await Assign(other, true, now.AddDays(2), null)).EnsureSuccessStatusCode();
        var recordId = await results.Single(x => x.IsSuccessStatusCode).DeserializeAsync<Guid>();
        (await admin.PostAsync($"{Base}/units/{assigned}/memberships/{recordId}/end", null)).EnsureSuccessStatusCode();
        var state = $"{Base}/units/{assigned}/activity";
        (await admin.PutAsJsonAsync(state, new { id = assigned, isActive = false })).EnsureSuccessStatusCode();
        (await admin.PutAsJsonAsync(state, new { id = assigned, isActive = true })).EnsureSuccessStatusCode();
        var history = await admin.GetFromJsonAsync<List<ChangeDto>>($"{Base}/units/{assigned}/history");
        history!.Select(x => x.Action).ShouldContain("MemberEnded");
        history!.Select(x => x.Action).ShouldContain("Activated");
        var members = await admin.GetFromJsonAsync<List<MemberDto>>($"{Base}/units/{assigned}/memberships");
        members!.Single().EndedOnUtc.ShouldNotBeNull();
    }

    [Fact]
    public async Task Tenant_wide_functional_permissions_still_require_Admin_for_moves_and_delegation()
    {
        using var admin = await _auth.CreateRootAdminClientAsync();
        var type = await TypeAsync(admin);
        var unit = await UnitAsync(admin, type);
        var parent = await UnitAsync(admin, type);
        var (_, email) = await _scenario.CreateUserAsync(admin, OrganizationsPermissions.AccessAll, OrganizationsPermissions.ManageGrants);
        using var operatorClient = await _auth.CreateAuthenticatedClientAsync(email, TestConstants.DefaultPassword);
        (await operatorClient.GetAsync($"{Base}/units/{unit}")).EnsureSuccessStatusCode();
        (await MoveAsync(operatorClient, unit, parent)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var target = await admin.GetFromJsonAsync<UserDto>($"{TestConstants.IdentityBasePath}/profile");
        var grant = new { id = unit, userId = target!.Id, permission = OrganizationsPermissions.View, validFromUtc = DateTimeOffset.UtcNow };
        (await operatorClient.PostAsJsonAsync($"{Base}/units/{unit}/grants", grant)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

}
