using GhaylAI.Framework.Mailing.Services;
using GhaylAI.Modules.Multitenancy.Data;
using GhaylAI.Modules.Multitenancy.Domain;
using GhaylAI.Modules.Multitenancy.Services;
using Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Integration.Tests.Tests.Multitenancy;

/// <summary>
/// Coverage for the daily tenant-expiry notification pipeline: the scan job records a dedup notice and
/// publishes the matching event (which emails the tenant admin), and re-running the scan does not
/// re-notify the same state for the same validity period. Also covers the invoice-issued email.
/// </summary>
[Collection(GhaylCollectionDefinition.Name)]
public sealed class TenantExpiryScanJobTests : IDisposable
{
    private const string BillingBasePath = "/api/v1/billing";
    private const string ExpirationKey = "TenantLifecycle:EnforceExpiration";

    private readonly GhaylWebApplicationFactory _factory;
    private readonly AuthHelper _auth;
    private readonly IConfiguration _configuration;
    private readonly string? _previousEnforcement;

    public TenantExpiryScanJobTests(GhaylWebApplicationFactory factory)
    {
        _factory = factory;
        _auth = new AuthHelper(factory);
        _configuration = factory.Services.GetRequiredService<IConfiguration>();
        _previousEnforcement = _configuration[ExpirationKey];
        _configuration[ExpirationKey] = "true";
    }

    public void Dispose()
    {
        _configuration[ExpirationKey] = _previousEnforcement;
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task FreeMode_ScanJob_Should_Not_Record_Or_Email_Expiration_Notices()
    {
        using var rootClient = await _auth.CreateRootAdminClientAsync();
        var unique = Guid.NewGuid().ToString("N")[..8];
        var tenantId = $"free-scan-{unique}";
        var adminEmail = $"free-scan-{unique}@tenant.com";
        var planKey = await CreatePlanAsync(rootClient, $"free-scan-{unique}", 0m);
        await CreateTenantAsync(rootClient, tenantId, adminEmail, planKey);
        using var adjusted = await rootClient.PostAsJsonAsync(
            $"{TestConstants.TenantsBasePath}/{tenantId}/adjust-validity",
            new { tenantId, validUpto = DateTime.UtcNow.AddDays(-30) });
        adjusted.StatusCode.ShouldBe(HttpStatusCode.OK);
        await OutboxDrain.DrainAsync(_factory.Services);
        await OutboxDrain.DrainAsync(_factory.Services);

        _configuration[ExpirationKey] = "false";
        var mail = (NoOpMailService)_factory.Services.GetRequiredService<IMailService>();
        mail.Clear();
        await RunScanAsync();
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TenantDbContext>();
        (await db.TenantExpiryNotices.CountAsync(x => x.TenantId == tenantId)).ShouldBe(0);
        mail.Sent.ShouldNotContain(m => m.To.Contains(adminEmail),
            "free mode must not send subscription-expiration or renewal emails");
    }

    [Fact]
    public async Task ScanJob_Should_Record_GraceNotice_Dedup_And_Email()
    {
        using var rootClient = await _auth.CreateRootAdminClientAsync();
        var unique = Guid.NewGuid().ToString("N")[..8];
        var tenantId = $"scan-{unique}";
        var adminEmail = $"scan-{unique}@tenant.com";
        var planKey = await CreatePlanAsync(rootClient, $"scan-m-{unique}", 10m);
        await CreateTenantAsync(rootClient, tenantId, adminEmail, planKey);

        // Lapse into the grace period (1 day past ValidUpto).
        var adjust = await rootClient.PostAsJsonAsync(
            $"{TestConstants.TenantsBasePath}/{tenantId}/adjust-validity",
            new { tenantId, validUpto = DateTime.UtcNow.AddDays(-1) });
        adjust.StatusCode.ShouldBe(HttpStatusCode.OK, await adjust.Content.ReadAsStringAsync());

        var mail = (NoOpMailService)_factory.Services.GetRequiredService<IMailService>();
        mail.Clear();

        await RunScanAsync();
        (await CountNoticesAsync(tenantId, TenantExpiryNoticeTypes.EnteredGrace))
            .ShouldBe(1, "the first scan must record one grace notice");

        // Dedup: a second scan must not re-notify the same state for the same validity period.
        await RunScanAsync();
        (await CountNoticesAsync(tenantId, TenantExpiryNoticeTypes.EnteredGrace))
            .ShouldBe(1, "the scan must not re-notify the same state for the same validity period");

        mail.Sent.ShouldContain(
            m => m.To.Contains(adminEmail) && m.Subject.Contains("grace", StringComparison.OrdinalIgnoreCase),
            "the grace notice must email the tenant admin");
    }

    [Fact]
    public async Task InvoiceIssued_Should_Email_TenantAdmin_OnPaidPlan()
    {
        using var rootClient = await _auth.CreateRootAdminClientAsync();
        var unique = Guid.NewGuid().ToString("N")[..8];
        var tenantId = $"inv-{unique}";
        var adminEmail = $"inv-{unique}@tenant.com";
        var planKey = await CreatePlanAsync(rootClient, $"inv-m-{unique}", 19m);

        var mail = (NoOpMailService)_factory.Services.GetRequiredService<IMailService>();
        mail.Clear();

        // Creating a tenant on a paid plan issues the subscription invoice, which emails the admin.
        // Both hops are outbox-driven now — TenantSubscribed, then InvoiceIssued — so this takes
        // two dispatch cycles rather than happening inside the create request.
        await CreateTenantAsync(rootClient, tenantId, adminEmail, planKey);
        await OutboxDrain.DrainAsync(_factory.Services);
        await OutboxDrain.DrainAsync(_factory.Services);

        mail.Sent.ShouldContain(
            m => m.To.Contains(adminEmail) && m.Subject.Contains("Invoice", StringComparison.OrdinalIgnoreCase),
            "issuing the subscription invoice must email the tenant admin");
    }

    private async Task RunScanAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var job = scope.ServiceProvider.GetRequiredService<TenantExpiryScanJob>();
        await job.RunAsync(CancellationToken.None);

        // The job records its notice via the outbox; the email handler runs on dispatch.
        await OutboxDrain.DrainAsync(_factory.Services);
    }

    private async Task<int> CountNoticesAsync(string tenantId, string noticeType)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TenantDbContext>();
        return await db.TenantExpiryNotices.CountAsync(x => x.TenantId == tenantId && x.NoticeType == noticeType);
    }

    private static async Task<string> CreatePlanAsync(HttpClient client, string key, decimal monthlyBasePrice)
    {
        var resp = await client.PostAsJsonAsync($"{BillingBasePath}/plans",
            new { key, name = $"Plan {key}", currency = "USD", monthlyBasePrice });
        resp.StatusCode.ShouldBe(HttpStatusCode.OK, await resp.Content.ReadAsStringAsync());
        return key;
    }

    private static async Task CreateTenantAsync(HttpClient rootClient, string tenantId, string adminEmail, string planKey)
    {
        var response = await rootClient.PostAsJsonAsync(TestConstants.TenantsBasePath, new
        {
            id = tenantId,
            name = $"Scan {tenantId}",
            connectionString = (string?)null,
            adminEmail,
            adminPassword = TestConstants.DefaultPassword,
            issuer = $"{tenantId}.issuer",
            planKey,
        });
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.Created, $"Create tenant failed: {body}");
    }
}
