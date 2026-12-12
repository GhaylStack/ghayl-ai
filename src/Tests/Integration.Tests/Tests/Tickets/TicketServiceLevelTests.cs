using Finbuckle.MultiTenant;
using Finbuckle.MultiTenant.Abstractions;
using GhaylAI.Framework.Eventing.Abstractions;
using GhaylAI.Framework.Eventing.Inbox;
using GhaylAI.Framework.Eventing.Outbox;
using GhaylAI.Framework.Eventing.Persistence;
using GhaylAI.Framework.Shared.Multitenancy;
using GhaylAI.Modules.Notifications.Data;
using GhaylAI.Modules.Notifications.IntegrationEventHandlers;
using GhaylAI.Modules.Tickets.Contracts.Dtos;
using GhaylAI.Modules.Tickets.Contracts.Events;
using GhaylAI.Modules.Tickets.Sla;
using Integration.Tests.Infrastructure;
using Integration.Tests.Infrastructure.Extensions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TicketDto = GhaylAI.Modules.Tickets.Contracts.Dtos.TicketDto;
using P = GhaylAI.Modules.Tickets.Contracts.Authorization.TicketsPermissions.Tickets;

namespace Integration.Tests.Tests.Tickets;

[Collection(GhaylCollectionDefinition.Name)]
public sealed class TicketServiceLevelTests(GhaylWebApplicationFactory factory)
{
    private const string Base = "/api/v1/tickets";
    private readonly AuthHelper _auth = new(factory);
    private readonly OrganizationScenario _org = new(factory);

    private sealed class ManualClock : TimeProvider
    {
        public DateTimeOffset Instant { get; set; } = new(2035, 1, 10, 8, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Instant;
    }

    private sealed class Availability { public bool Online { get; set; } }

    private sealed class RecoverableDelivery(Availability availability, TicketSlaBreachedEventHandler consumer)
        : IIntegrationEventHandler<TicketSlaBreachedEvent>
    {
        public Task HandleAsync(TicketSlaBreachedEvent message, CancellationToken ct = default) =>
            availability.Online ? consumer.HandleAsync(message, ct) : throw new IOException("Synthetic notification outage");
    }

    private WebApplicationFactory<Program> Host(ManualClock clock, Availability? availability = null) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddScoped(sp => ActivatorUtilities.CreateInstance<TicketServiceLevels>(sp, clock));
            if (availability is null) return;
            services.RemoveAll<IIntegrationEventHandler<TicketSlaBreachedEvent>>();
            services.AddSingleton(availability);
            services.AddScoped<TicketSlaBreachedEventHandler>();
            services.AddScoped<IIntegrationEventHandler<TicketSlaBreachedEvent>, RecoverableDelivery>();
        }));

    private async Task<HttpClient> ClientAsync(WebApplicationFactory<Program> host, string? email = null)
    {
        var token = await _auth.GetTokenAsync(email ?? TestConstants.RootAdminEmail, TestConstants.DefaultPassword);
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        client.DefaultRequestHeaders.Add("tenant", "root");
        return client;
    }

    private static async Task<Guid> PostAsync(HttpClient client, string path, object body)
    {
        using var response = await client.PostAsJsonAsync(Base + path, body);
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        return await response.DeserializeAsync<Guid>();
    }

    private static Task<Guid> PolicyAsync(HttpClient client, string category, Guid unit, int expected = 0, Guid? fallback = null) =>
        PostAsync(client, "/sla/policies", new { category, unitId = unit, priority = "Medium", name = "Service window",
            expectedVersion = expected, active = true, firstResponseMinutes = 10 + expected, resolutionMinutes = 20 + expected,
            escalate = true, fallbackUserId = fallback });

    private static Task<Guid> TicketAsync(HttpClient client, string? category, Guid? assignee = null) =>
        PostAsync(client, "", new { title = "Synthetic service request", category, assignedToUserId = assignee });

    private static async Task<TicketDto> ReadAsync(HttpClient client, Guid id) =>
        await (await client.GetAsync($"{Base}/{id}")).DeserializeAsync<TicketDto>();

    private static async Task<List<SlaHistoryDto>> HistoryAsync(HttpClient client, Guid id) =>
        (await client.GetFromJsonAsync<List<SlaHistoryDto>>($"{Base}/{id}/sla/history"))!;

    private static async Task<T> WithinTenantAsync<T>(IServiceProvider provider, Func<IServiceProvider, Task<T>> operation)
    {
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;
        var tenant = await services.GetRequiredService<IMultiTenantStore<AppTenantInfo>>().GetAsync("root");
        services.GetRequiredService<IMultiTenantContextSetter>().MultiTenantContext = new MultiTenantContext<AppTenantInfo>(tenant);
        return await operation(services);
    }

    private static Task<int> ScanAsync(IServiceProvider provider) =>
        WithinTenantAsync(provider, s => s.GetRequiredService<TicketSlaScanner>().ScanAsync());

    private static Task<Guid> MembershipAsync(HttpClient admin, Guid unit, Guid user) =>
        OrganizationScenario.PostIdAsync(admin, $"units/{unit}/memberships", new { id = unit, userId = user,
            validFromUtc = DateTimeOffset.UtcNow.AddDays(-1), isPrimary = false });

    private static Task<Guid> GrantAsync(HttpClient admin, Guid unit, Guid user, string permission) =>
        OrganizationScenario.PostIdAsync(admin, $"units/{unit}/grants", new { id = unit, userId = user, permission,
            validFromUtc = DateTimeOffset.UtcNow.AddDays(-1), includeDescendants = true });

    [Fact]
    public async Task Ticket_attachments_follow_the_current_organization_scope()
    {
        using var admin = await _auth.CreateRootAdminClientAsync();
        var type = await OrganizationScenario.TypeAsync(admin);
        var parent = await OrganizationScenario.UnitAsync(admin, type);
        var outside = await OrganizationScenario.UnitAsync(admin, type);
        var unit = await OrganizationScenario.UnitAsync(admin, type, parent);
        var (staff, email) = await _org.CreateUserAsync(admin, P.View, P.Comment, P.Respond, "Permissions.Files.Upload");
        using var scoped = await _auth.CreateAuthenticatedClientAsync(email, TestConstants.DefaultPassword);
        await GrantAsync(admin, parent, staff, P.View);
        await GrantAsync(admin, parent, staff, P.Respond);
        await MembershipAsync(admin, unit, staff);
        string category = Guid.NewGuid().ToString("N");
        await PolicyAsync(admin, category, unit);
        var ticket = await TicketAsync(admin, category, staff);
        var upload = new { ownerType = "Ticket", ownerId = ticket, fileName = "note.txt",
            contentType = "text/plain", sizeBytes = 4, visibility = "Private", category = "Document" };
        using var signed = await scoped.PostAsJsonAsync("/api/v1/files/upload-url", upload);
        signed.EnsureSuccessStatusCode();
        var grant = await signed.DeserializeAsync<GhaylAI.Modules.Files.Contracts.v1.DTOs.PresignedUploadResponse>();
        using var content = new StringContent("note");
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/plain");
        using var storage = new HttpClient();
        using var uploaded = await storage.PutAsync(grant.UploadUrl, content);
        uploaded.EnsureSuccessStatusCode();
        using var finalized = await scoped.PostAsync($"/api/v1/files/{grant.FileAssetId}/finalize", null);
        finalized.EnsureSuccessStatusCode();
        using var permitted = await scoped.GetAsync($"/api/v1/files/{grant.FileAssetId}/url");
        permitted.EnsureSuccessStatusCode();
        using var moved = await OrganizationScenario.MoveAsync(admin, unit, outside);
        moved.EnsureSuccessStatusCode();
        using var denied = await scoped.GetAsync($"/api/v1/files/{grant.FileAssetId}/url");
        denied.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var cannotAttach = await scoped.PostAsJsonAsync("/api/v1/files/upload-url", upload);
        cannotAttach.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData(-1, "Met")]
    [InlineData(0, "Met")]
    [InlineData(1, "Breached")]
    public async Task Response_and_resolution_use_inclusive_pinned_deadlines(int offsetSeconds, string status)
    {
        var clock = new ManualClock();
        await using var host = Host(clock);
        using var admin = await ClientAsync(host);
        var unit = await OrganizationScenario.UnitAsync(admin, await OrganizationScenario.TypeAsync(admin));
        var (staff, email) = await _org.CreateUserAsync(admin, P.View, P.Respond, P.Comment);
        await GrantAsync(admin, unit, staff, P.View);
        using var staffClient = await ClientAsync(host, email);
        var category = Guid.NewGuid().ToString("N");
        var policy = await PolicyAsync(admin, category, unit);
        var id = await TicketAsync(admin, category);
        var origin = clock.Instant;
        await PostAsync(admin, $"/{id}/comments", new { body = "Reporter follow-up" });
        await PostAsync(staffClient, $"/{id}/comments", new { body = "Before duty assignment" });
        (await ReadAsync(admin, id)).Sla!.Targets.Single(t => t.Kind == "FirstResponse").ActualAtUtc.ShouldBeNull();
        await MembershipAsync(admin, unit, staff);
        await GrantAsync(admin, unit, staff, P.Respond);
        await PolicyAsync(admin, category, unit, expected: 1);
        (await admin.PutAsJsonAsync($"{Base}/{id}", new { title = "Priority changed", priority = "High" })).EnsureSuccessStatusCode();
        clock.Instant = origin.AddMinutes(10).AddSeconds(offsetSeconds);
        await PostAsync(staffClient, $"/{id}/comments", new { body = "Staff response" });
        await PostAsync(staffClient, $"/{id}/comments", new { body = "Second response" });
        clock.Instant = origin.AddMinutes(20).AddSeconds(offsetSeconds);
        await PostAsync(admin, $"/{id}/resolve", new { resolutionNote = "Restored" });
        var sla = (await ReadAsync(admin, id)).Sla!;
        sla.PolicyId.ShouldBe(policy);
        sla.Version.ShouldBe(1);
        sla.Targets.All(t => t.Status == status).ShouldBeTrue();
        var first = sla.Targets.Single(t => t.Kind == "FirstResponse");
        first.DueAtUtc.ShouldBe(origin.AddMinutes(10).UtcDateTime);
        first.ActualAtUtc.ShouldBe(first.DueAtUtc.AddSeconds(offsetSeconds));
        var resolution = sla.Targets.Single(t => t.Kind == "Resolution");
        resolution.ActualAtUtc.ShouldBe(resolution.DueAtUtc.AddSeconds(offsetSeconds));
        (await HistoryAsync(admin, id)).Count(h => h.Action == "Responded").ShouldBe(1);
        (await ReadAsync(admin, await TicketAsync(admin, category))).Sla!.Version.ShouldBe(2);
        (await ReadAsync(admin, await TicketAsync(admin, null))).Sla.ShouldBeNull();
        await PostAsync(admin, $"/{id}/close", new { });
        (await admin.PostAsJsonAsync($"{Base}/{id}/comments", new { body = "Closed" })).IsSuccessStatusCode.ShouldBeFalse();
        clock.Instant = origin.AddHours(1);
        await PostAsync(admin, $"/{id}/reopen", new { });
        var resumed = (await ReadAsync(admin, id)).Sla!.Targets.Single(t => t.Kind == "Resolution");
        resumed.DueAtUtc.ShouldBe(resolution.DueAtUtc);
        resumed.ActualAtUtc.ShouldBeNull();
        resumed.Status.ShouldBe("Breached");
        (await admin.DeleteAsync($"{Base}/{id}")).EnsureSuccessStatusCode();
        (await admin.GetAsync($"{Base}/{id}/sla/history")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        await PostAsync(admin, $"/{id}/restore", new { });
        var history = await HistoryAsync(admin, id);
        history.ShouldContain(h => h.Action == "Resolved" && h.AtUtc == resolution.ActualAtUtc);
        history.ShouldContain(h => h.Action == "Reopened");
    }

    [Fact]
    public async Task Workers_retry_missing_recipient_then_deliver_once_after_notification_outage()
    {
        var clock = new ManualClock { Instant = new(2034, 1, 1, 12, 0, 0, TimeSpan.Zero) };
        var availability = new Availability();
        await using var host = Host(clock, availability);
        using var admin = await ClientAsync(host);
        var unit = await OrganizationScenario.UnitAsync(admin, await OrganizationScenario.TypeAsync(admin));
        var (staff, email) = await _org.CreateUserAsync(admin, P.View, P.Respond);
        await GrantAsync(admin, unit, staff, P.View);
        await MembershipAsync(admin, unit, staff);
        var grant = await GrantAsync(admin, unit, staff, P.Respond);
        var category = Guid.NewGuid().ToString("N");
        await PolicyAsync(admin, category, unit, fallback: staff);
        var id = await TicketAsync(admin, category);
        (await admin.PostAsync($"/api/v1/organizations/units/{unit}/grants/{grant}/revoke", null)).EnsureSuccessStatusCode();
        clock.Instant = clock.Instant.AddMinutes(10);
        await ScanAsync(host.Services);
        (await HistoryAsync(admin, id)).ShouldNotContain(h => h.Action == "Breached");
        clock.Instant = clock.Instant.AddSeconds(1);
        await Task.WhenAll(ScanAsync(host.Services), ScanAsync(host.Services));
        var waiting = await HistoryAsync(admin, id);
        waiting.Count(h => h.Action == "Breached").ShouldBe(1);
        waiting.Count(h => h.Action == "AwaitingRecipient").ShouldBe(1);
        await GrantAsync(admin, unit, staff, P.Respond);
        clock.Instant = clock.Instant.AddMinutes(6);
        await Task.WhenAll(ScanAsync(host.Services), ScanAsync(host.Services));
        var escalated = await HistoryAsync(admin, id);
        escalated.Count(h => h.Action == "Breached").ShouldBe(1);
        escalated.Single(h => h.Action == "Escalated").RecipientId.ShouldBe(staff);
        var message = await WithinTenantAsync(host.Services, async services =>
        {
            var db = services.GetRequiredService<EventingDbContext>();
            var row = await db.Set<OutboxMessage>().SingleAsync(m => m.CorrelationId == id.ToString());
            return (TicketSlaBreachedEvent)services.GetRequiredService<IEventSerializer>().Deserialize(row.Payload, row.Type)!;
        });
        var bus = host.Services.GetRequiredService<IEventBus>();
        await Should.ThrowAsync<IOException>(() => bus.PublishAsync(message));
        async Task<int> CountNotifications() => await WithinTenantAsync(host.Services,
            s => s.GetRequiredService<NotificationsDbContext>().Notifications.CountAsync(n => n.Id == message.Id));
        (await CountNotifications()).ShouldBe(0);
        availability.Online = true;
        await bus.PublishAsync(message);
        await bus.PublishAsync(message);
        Task<bool> ReplayConsumerAsync() => WithinTenantAsync(host.Services, async services =>
        {
            await services.GetRequiredService<TicketSlaBreachedEventHandler>().HandleAsync(message);
            return true;
        });
        await Task.WhenAll(ReplayConsumerAsync(), ReplayConsumerAsync());
        (await CountNotifications()).ShouldBe(1);
        (await WithinTenantAsync(host.Services, s => s.GetRequiredService<EventingDbContext>().Set<InboxMessage>()
            .CountAsync(m => m.Id == message.Id && m.HandlerName.Contains(nameof(RecoverableDelivery))))).ShouldBe(1);
        using var responder = await ClientAsync(host, email);
        (await responder.GetAsync(Base + "/sla/policies")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Moving_a_unit_hides_its_tickets_and_routes_escalation_to_the_current_eligible_assignee()
    {
        var clock = new ManualClock { Instant = new(2033, 1, 1, 12, 0, 0, TimeSpan.Zero) };
        await using var host = Host(clock);
        using var admin = await ClientAsync(host);
        var type = await OrganizationScenario.TypeAsync(admin);
        var parent = await OrganizationScenario.UnitAsync(admin, type);
        var outside = await OrganizationScenario.UnitAsync(admin, type);
        var unit = await OrganizationScenario.UnitAsync(admin, type, parent);
        var (staff, email) = await _org.CreateUserAsync(admin, P.View, P.Respond, P.Assign);
        using var scoped = await ClientAsync(host, email);
        await GrantAsync(admin, parent, staff, P.View);
        await GrantAsync(admin, parent, staff, P.Respond);
        await MembershipAsync(admin, unit, staff);
        var fallback = Guid.Parse((await admin.GetFromJsonAsync<UserDto>($"{TestConstants.IdentityBasePath}/profile"))!.Id);
        await MembershipAsync(admin, unit, fallback);
        var category = Guid.NewGuid().ToString("N");
        await PolicyAsync(admin, category, unit, fallback: fallback);
        var id = await TicketAsync(admin, category, staff);
        (await scoped.GetAsync($"{Base}/{id}")).EnsureSuccessStatusCode();
        (await OrganizationScenario.MoveAsync(admin, unit, outside)).EnsureSuccessStatusCode();
        (await scoped.GetAsync($"{Base}/{id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await scoped.GetAsync($"{Base}/{id}/sla/history")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await scoped.PostAsJsonAsync($"{Base}/{id}/assign", new { assigneeUserId = staff })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await scoped.GetFromJsonAsync<SlaMetricsDto>($"{Base}/sla/metrics"))!.Covered.ShouldBe(0);
        clock.Instant = clock.Instant.AddMinutes(11);
        await ScanAsync(host.Services);
        (await HistoryAsync(admin, id)).Single(h => h.Action == "Escalated").RecipientId.ShouldBe(fallback);
        (await OrganizationScenario.MoveAsync(admin, unit, parent)).EnsureSuccessStatusCode();
        await PostAsync(admin, $"/{id}/assign", new { assigneeUserId = fallback });
        await PostAsync(admin, $"/{id}/assign", new { assigneeUserId = staff });
        clock.Instant = clock.Instant.AddMinutes(10);
        await ScanAsync(host.Services);
        (await HistoryAsync(admin, id)).Single(h => h.Action == "Escalated" && h.Target == "Resolution").RecipientId.ShouldBe(staff);

        var tenant = "sla" + Guid.NewGuid().ToString("N")[..9];
        var tenantEmail = tenant + "@example.com";
        (await admin.PostAsJsonAsync(TestConstants.TenantsBasePath, new { id = tenant, name = tenant, adminEmail = tenantEmail,
            adminPassword = TestConstants.DefaultPassword, issuer = tenant })).EnsureSuccessStatusCode();
        await TenantProvisioningWait.WaitForProvisioningAsync(admin, tenant);
        using var other = await _auth.CreateAuthenticatedClientAsync(tenantEmail, TestConstants.DefaultPassword, tenant);
        (await other.GetAsync($"{Base}/{id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await other.GetAsync($"{Base}/{id}/sla/history")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await other.GetFromJsonAsync<SlaMetricsDto>($"{Base}/sla/metrics"))!.Covered.ShouldBe(0);
        (await (await other.GetAsync($"{Base}/sla/policies")).DeserializeAsync<List<SlaPolicyDto>>()).ShouldBeEmpty();
        (await ReadAsync(other, await TicketAsync(other, category))).Sla.ShouldBeNull();
    }
}
