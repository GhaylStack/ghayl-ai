using Finbuckle.MultiTenant;
using Finbuckle.MultiTenant.Abstractions;
using GhaylAI.Framework.Eventing.Abstractions;
using GhaylAI.Framework.Shared.Multitenancy;
using GhaylAI.Modules.Notifications.Data;
using GhaylAI.Modules.Workflows.Contracts.Events;
using GhaylAI.Modules.Workflows.Contracts.v1;
using Integration.Tests.Infrastructure;
using Integration.Tests.Infrastructure.Extensions;
using P = GhaylAI.Modules.Workflows.Contracts.WorkflowPermissions;

namespace Integration.Tests.Tests.Workflows;

[Collection(GhaylCollectionDefinition.Name)]
public sealed partial class WorkflowTests(GhaylWebApplicationFactory factory)
{
    private const string Base = "/api/v1/workflows";
    private readonly AuthHelper _auth = new(factory);
    private readonly OrganizationScenario _scenario = new(factory);

    [Fact]
    public async Task Pinned_multistep_version_serializes_competing_decisions_and_preserves_the_journal()
    {
        using var admin = await _auth.CreateRootAdminClientAsync();
        Guid unit = await NewUnitAsync(admin);
        Guid actor = await ActorAsync(admin);
        var path = await PathAsync(admin, unit, actor, count: 2);
        Guid id = await DraftAsync(admin, path);
        var original = await DetailsAsync(admin, id);
        await PathAsync(admin, unit, actor, count: 1, family: original.Definition.FamilyId);
        (await ActAsync(admin, id, 1, "Submit")).EnsureSuccessStatusCode();
        var competing = await Task.WhenAll(ActAsync(admin, id, 3, "Approve"), ActAsync(admin, id, 3, "Approve"));
        competing.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(1);
        competing.Count(r => r.StatusCode == HttpStatusCode.Conflict).ShouldBe(1);
        (await ActAsync(admin, id, 4, "Approve")).EnsureSuccessStatusCode();
        (await ActAsync(admin, id, 4, "Approve")).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ActAsync(admin, id, 5, "Cancel")).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var done = await DetailsAsync(admin, id);
        done.Request.Status.ShouldBe("Approved");
        done.Definition.Id.ShouldBe(path);
        done.Definition.Steps.Count.ShouldBe(2);
        done.History.Select(h => h.Status).ShouldBe(["Draft", "Submitted", "Pending", "Pending", "Approved"]);
        done.History.Select(h => h.Revision).ShouldBe([1, 2, 3, 4, 5]);
        done.History.All(h => h.ActorId == actor && h.At != default && h.GrantorId is null).ShouldBeTrue();
        done.History[^1].Comment.ShouldBe("Reviewed");
    }

    [Theory]
    [InlineData("Reject", "Rejected")]
    [InlineData("Cancel", "Cancelled")]
    [InlineData("Return", "Returned")]
    public async Task Request_dispositions_enforce_terminal_and_resubmission_rules(string action, string status)
    {
        using var admin = await _auth.CreateRootAdminClientAsync();
        var id = await DraftAsync(admin, await PathAsync(admin, await NewUnitAsync(admin), await ActorAsync(admin)));
        (await ActAsync(admin, id, 1, "Submit")).EnsureSuccessStatusCode();
        (await ActAsync(admin, id, 3, action)).EnsureSuccessStatusCode();
        (await DetailsAsync(admin, id)).Request.Status.ShouldBe(status);
        var submit = await ActAsync(admin, id, 4, "Submit");
        submit.StatusCode.ShouldBe(action == "Return" ? HttpStatusCode.OK : HttpStatusCode.Conflict);
        if (action == "Return") (await DetailsAsync(admin, id)).Request.Step.ShouldBe(0);
    }

    [Fact]
    public async Task Self_approval_is_denied_and_foreign_tenant_cannot_read_or_act_by_identifier()
    {
        using var admin = await _auth.CreateRootAdminClientAsync();
        var path = await PathAsync(admin, await NewUnitAsync(admin), await ActorAsync(admin), preventSelf: true);
        var id = await DraftAsync(admin, path);
        (await ActAsync(admin, id, 1, "Submit")).EnsureSuccessStatusCode();
        (await ActAsync(admin, id, 3, "Approve")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var tenant = "wf" + Guid.NewGuid().ToString("N")[..10];
        string email = tenant + "@example.com";
        (await admin.PostAsJsonAsync(TestConstants.TenantsBasePath, new { id = tenant, name = tenant, adminEmail = email,
            adminPassword = TestConstants.DefaultPassword, issuer = tenant })).EnsureSuccessStatusCode();
        await TenantProvisioningWait.WaitForProvisioningAsync(admin, tenant);
        using var other = await _auth.CreateAuthenticatedClientAsync(email, TestConstants.DefaultPassword, tenant);
        (await other.GetAsync($"{Base}/requests/{id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await ActAsync(other, id, 3, "Approve")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await other.PostAsJsonAsync($"{Base}/requests", new { versionId = path, subject = "Foreign" })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await other.GetFromJsonAsync<List<DefinitionVersionDto>>($"{Base}/definitions"))!.ShouldBeEmpty();
    }

    [Fact]
    public async Task Delegation_rechecks_grantor_role_dates_revocation_and_unit_moves_for_every_action()
    {
        using var admin = await _auth.CreateRootAdminClientAsync();
        var type = await OrganizationScenario.TypeAsync(admin);
        var root = await OrganizationScenario.UnitAsync(admin, type);
        var unit = await OrganizationScenario.UnitAsync(admin, type, root);
        var outside = await OrganizationScenario.UnitAsync(admin, type);
        var (grantor, email) = await _scenario.CreateUserAsync(admin, P.Approve, P.Delegate);
        var (recipient, recipientEmail) = await _scenario.CreateUserAsync(admin);
        using var from = await _auth.CreateAuthenticatedClientAsync(email, TestConstants.DefaultPassword);
        using var to = await _auth.CreateAuthenticatedClientAsync(recipientEmail, TestConstants.DefaultPassword);
        foreach (var permission in new[] { P.Approve, P.Delegate })
            await ScopeAsync(admin, root, grantor, permission);
        var path = await PathAsync(admin, unit, grantor);
        var request = await DraftAsync(admin, path);
        (await ActAsync(admin, request, 1, "Submit")).EnsureSuccessStatusCode();
        var now = DateTimeOffset.UtcNow;
        async Task<HttpResponseMessage> Grant(DateTimeOffset start, DateTimeOffset end) =>
            await from.PostAsJsonAsync($"{Base}/delegations", new GrantWorkflowDelegationCommand(unit, recipient, P.Approve, start, end));
        (await ActAsync(to, request, 3, "Approve")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await to.PostAsJsonAsync($"{Base}/delegations", new GrantWorkflowDelegationCommand(unit, grantor, P.Approve,
            now.AddMinutes(-1), now.AddDays(1)))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await Grant(now.AddDays(-2), now.AddDays(-1))).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var scheduled = await (await Grant(now.AddDays(1), now.AddDays(2))).DeserializeAsync<Guid>();
        (await ActAsync(to, request, 3, "Approve", scheduled)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        async Task<Guid> ActiveGrant() => await (await Grant(now.AddMinutes(-1), now.AddDays(1))).DeserializeAsync<Guid>();
        var expires = DateTimeOffset.UtcNow.AddSeconds(3);
        var shortGrant = await (await Grant(now.AddMinutes(-1), expires)).DeserializeAsync<Guid>();
        var remaining = expires - DateTimeOffset.UtcNow;
        if (remaining > TimeSpan.Zero) await Task.Delay(remaining + TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken);
        (await ActAsync(to, request, 3, "Approve", shortGrant)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var revoked = await ActiveGrant();
        (await from.PostAsJsonAsync($"{Base}/delegations/revoke", new { id = revoked })).EnsureSuccessStatusCode();
        (await ActAsync(to, request, 3, "Approve", revoked)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var live = await ActiveGrant();
        (await OrganizationScenario.MoveAsync(admin, unit, outside)).EnsureSuccessStatusCode();
        (await ActAsync(to, request, 3, "Approve", live)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await OrganizationScenario.MoveAsync(admin, unit, root)).EnsureSuccessStatusCode();
        (await to.GetFromJsonAsync<List<WorkflowRequestDto>>($"{Base}/tasks"))!.ShouldContain(r => r.Id == request);
        (await to.PostAsJsonAsync($"{Base}/delegations", new GrantWorkflowDelegationCommand(unit, grantor, P.Approve,
            now.AddMinutes(-1), now.AddDays(1)))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await ActAsync(to, request, 3, "Approve", live)).EnsureSuccessStatusCode();
        var decision = (await DetailsAsync(to, request)).History[^1];
        decision.ActorId.ShouldBe(recipient);
        decision.GrantorId.ShouldBe(grantor);
        decision.DelegationId.ShouldBe(live);
        Guid second = await DraftAsync(admin, path);
        (await ActAsync(admin, second, 1, "Submit")).EnsureSuccessStatusCode();
        await _scenario.RemoveTestRoleAsync(grantor);
        (await ActAsync(to, second, 3, "Approve", live)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Repeated_delivery_has_one_persisted_notification_for_the_event()
    {
        using var admin = await _auth.CreateRootAdminClientAsync();
        var id = Guid.CreateVersion7();
        var message = new WorkflowNotificationEvent(id, DateTime.UtcNow, "root", id.ToString(), "Workflows",
            Guid.CreateVersion7(), await ActorAsync(admin), "Approve", 4);
        using var tenantScope = factory.Services.CreateScope();
        var tenant = await tenantScope.ServiceProvider.GetRequiredService<IMultiTenantStore<AppTenantInfo>>().GetAsync("root");
        async Task Deliver()
        {
            using var scope = factory.Services.CreateScope();
            scope.ServiceProvider.GetRequiredService<IMultiTenantContextSetter>().MultiTenantContext = new MultiTenantContext<AppTenantInfo>(tenant);
            await scope.ServiceProvider.GetRequiredService<IIntegrationEventHandler<WorkflowNotificationEvent>>().HandleAsync(message);
        }
        await Task.WhenAll(Deliver(), Deliver());
        await Deliver();
        using var read = factory.Services.CreateScope();
        read.ServiceProvider.GetRequiredService<IMultiTenantContextSetter>().MultiTenantContext = new MultiTenantContext<AppTenantInfo>(tenant);
        (await read.ServiceProvider.GetRequiredService<NotificationsDbContext>().Notifications.CountAsync(n => n.Id == id)).ShouldBe(1);
    }

    private static async Task ScopeAsync(HttpClient admin, Guid unit, Guid user, string permission) =>
        await OrganizationScenario.PostIdAsync(admin, $"units/{unit}/grants", new { id = unit, userId = user, permission,
            includeDescendants = true, validFromUtc = DateTimeOffset.UtcNow.AddHours(-1) });

    private static async Task<Guid> NewUnitAsync(HttpClient admin) =>
        await OrganizationScenario.UnitAsync(admin, await OrganizationScenario.TypeAsync(admin));
    private static async Task<Guid> ActorAsync(HttpClient client) =>
        Guid.Parse((await client.GetFromJsonAsync<UserDto>($"{TestConstants.IdentityBasePath}/profile"))!.Id);
    private static async Task<Guid> PathAsync(HttpClient admin, Guid unit, Guid actor, int count = 1, bool preventSelf = false, Guid? family = null)
    {
        var steps = Enumerable.Range(1, count).Select(i => new ApprovalStep($"Review {i}", "User", actor)).ToArray();
        var version = await PostAsync(admin, "definitions", new SaveWorkflowVersionCommand(family, unit, "Internal approval", preventSelf, steps));
        await PostAsync(admin, "definitions/activate", new { id = version });
        return version;
    }
    private static Task<Guid> DraftAsync(HttpClient admin, Guid version) =>
        PostAsync(admin, "requests", new CreateWorkflowRequestCommand(version, "Synthetic request", "Example", "D-123"));
    private static Task<HttpResponseMessage> ActAsync(HttpClient client, Guid id, int revision, string action, Guid? delegation = null) =>
        client.PostAsJsonAsync($"{Base}/requests/act", new ActOnWorkflowCommand(id, revision, action, "Reviewed", delegation));
    private static async Task<WorkflowDetailsDto> DetailsAsync(HttpClient client, Guid id) =>
        (await client.GetFromJsonAsync<WorkflowDetailsDto>($"{Base}/requests/{id}"))!;
    private static async Task<Guid> PostAsync(HttpClient client, string path, object payload)
    {
        using var response = await client.PostAsJsonAsync($"{Base}/{path}", payload);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.DeserializeAsync<Guid>();
    }
}
