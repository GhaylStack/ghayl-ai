using GhaylAI.Framework.Eventing;
using GhaylAI.Framework.Web;
using GhaylAI.Framework.Web.Modules;
using GhaylAI.Modules.Auditing;
using GhaylAI.Modules.Identity;
using GhaylAI.Modules.Identity.Contracts.v1.Tokens.TokenGeneration;
using GhaylAI.Modules.Identity.Features.v1.Tokens.TokenGeneration;
using GhaylAI.Modules.Multitenancy;
using GhaylAI.Modules.Multitenancy.Contracts.v1.GetTenantStatus;
using GhaylAI.Modules.Webhooks;
using GhaylAI.Modules.Billing;
using GhaylAI.Modules.Catalog;
using GhaylAI.Modules.Organizations;
using GhaylAI.Modules.Workflows;
using GhaylAI.Modules.Reporting;
using GhaylAI.Modules.Tickets;
using GhaylAI.Modules.Multitenancy.Features.v1.GetTenantStatus;
using System.Reflection;
using System.Text.Json.Serialization;

var builder = WebApplication.CreateBuilder(args);

// Serialize enums as string names (reads still accept names or integers). [Flags] enums (AuditTag, BodyCapture)
// opt back to numeric via their own NumericEnumConverter since comma-joined flag strings break bitwise consumers. Frontends mirror this as string unions.
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

if (builder.Environment.IsProduction())
{
    static void Require(IConfiguration config, string key)
    {
        if (string.IsNullOrWhiteSpace(config[key]))
        {
            throw new InvalidOperationException($"Missing required configuration '{key}' in Production.");
        }
    }

    var config = builder.Configuration;
    Require(config, "DatabaseOptions:ConnectionString");
    Require(config, "CachingOptions:Redis");
    Require(config, "JwtOptions:SigningKey");

    // Password-reset / confirmation links are built from this; without it those flows can only 500.
    // Absolute http(s) only: on Unix, Uri.TryCreate also accepts "/path" as a file:// URI.
    if (!Uri.TryCreate(config["FrontendOptions:DefaultOrigin"], UriKind.Absolute, out Uri? defaultOrigin)
        || (defaultOrigin.Scheme != Uri.UriSchemeHttp && defaultOrigin.Scheme != Uri.UriSchemeHttps))
    {
        throw new InvalidOperationException(
            "Missing required configuration 'FrontendOptions:DefaultOrigin' in Production: set it to your dashboard URL, e.g. \"https://app.example.com\".");
    }
}

builder.Services.AddMediator(o =>
{
    o.ServiceLifetime = ServiceLifetime.Scoped;
    o.Assemblies = [
        typeof(GenerateTokenCommand),
        typeof(GenerateTokenCommandHandler),
        typeof(GetTenantStatusQuery),
        typeof(GetTenantStatusQueryHandler),
        typeof(GhaylAI.Modules.Auditing.Contracts.AuditEnvelope),
        typeof(GhaylAI.Modules.Auditing.Persistence.AuditDbContext),
        typeof(GhaylAI.Modules.Webhooks.Contracts.v1.CreateWebhookSubscription.CreateWebhookSubscriptionCommand),
        typeof(GhaylAI.Modules.Webhooks.WebhooksModule),
        typeof(GhaylAI.Modules.Billing.Contracts.BillingContractsMarker),
        typeof(GhaylAI.Modules.Billing.BillingModule),
        typeof(GhaylAI.Modules.Catalog.Contracts.CatalogContractsMarker),
        typeof(GhaylAI.Modules.Organizations.Contracts.OrganizationsContractsMarker),
        typeof(GhaylAI.Modules.Workflows.Contracts.WorkflowsContractsMarker),
        typeof(GhaylAI.Modules.Reporting.Contracts.ReportingContractsMarker),
        typeof(GhaylAI.Modules.Catalog.CatalogModule),
        typeof(GhaylAI.Modules.Organizations.OrganizationsModule),
        typeof(GhaylAI.Modules.Workflows.WorkflowsModule),
        typeof(GhaylAI.Modules.Reporting.ReportingModule),
        typeof(GhaylAI.Modules.Tickets.Contracts.TicketsContractsMarker),
        typeof(GhaylAI.Modules.Tickets.TicketsModule),
        typeof(GhaylAI.Modules.Files.Contracts.v1.Commands.RequestUploadUrlCommand),
        typeof(GhaylAI.Modules.Files.FilesModule),
        typeof(GhaylAI.Modules.Chat.Contracts.v1.Commands.CreateChannelCommand),
        typeof(GhaylAI.Modules.Chat.ChatModule),
        typeof(GhaylAI.Modules.Notifications.Contracts.v1.Commands.MarkNotificationReadCommand),
        typeof(GhaylAI.Modules.Notifications.NotificationsModule)];
});

var moduleAssemblies = new Assembly[]
{
    typeof(IdentityModule).Assembly,
    typeof(MultitenancyModule).Assembly,
    typeof(AuditingModule).Assembly,
    typeof(GhaylAI.Modules.Files.FilesModule).Assembly,
    typeof(WebhooksModule).Assembly,
    typeof(BillingModule).Assembly,
    typeof(CatalogModule).Assembly,
    typeof(GhaylAI.Modules.Knowledge.KnowledgeModule).Assembly,
    typeof(GhaylAI.Modules.Automation.AutomationModule).Assembly,
    typeof(OrganizationsModule).Assembly,
    typeof(WorkflowsModule).Assembly,
    typeof(ReportingModule).Assembly,
    typeof(TicketsModule).Assembly,
    typeof(GhaylAI.Modules.Chat.ChatModule).Assembly,
    typeof(GhaylAI.Modules.Notifications.NotificationsModule).Assembly,
};

builder.AddHeroPlatform(o =>
{
    o.EnableCaching = true;
    o.EnableMailing = true;
    o.EnableJobs = true;
    o.EnableQuotas = true;
    o.EnableSse = true;
    o.EnableRealtime = true;
});

// The transactional outbox is framework infrastructure with exactly one owner
// (EventingDbContext), so the host registers it once for every module (issue #1349).
builder.Services.AddEventingCore(builder.Configuration);

builder.AddModules(moduleAssemblies);

// Self-heal deployments carrying retired per-module `{module}-outbox-dispatcher` Hangfire recurring jobs
// (the outbox is now dispatched by OutboxDispatcherHostedService). No-op once the storage is clean.
builder.Services.AddHostedService<GhaylAI.Api.OrphanedOutboxRecurringJobCleanupService>();

// Demo data is provisioned by the DbMigrator's `seed-demo` verb, not the API — the API never mutates data on startup.
// See src/Host/GhaylAI.DbMigrator/README.md.

var app = builder.Build();

app.UseHeroMultiTenantDatabases();
app.UseHeroPlatform(p =>
{
    p.MapModules = true;
    p.ServeStaticFiles = true;
    p.UseQuotas = true;
    p.MapSseEndpoints = true;
    p.MapRealtime = true;
});

app.MapGet("/", () => Results.Ok(new { message = "hello world!" }))
   .WithTags("GhaylAI")
   .AllowAnonymous();
await app.RunAsync();
