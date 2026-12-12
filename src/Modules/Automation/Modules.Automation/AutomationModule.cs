using Asp.Versioning;
using GhaylAI.Framework.Persistence;
using GhaylAI.Framework.Shared.Constants;
using GhaylAI.Framework.Shared.Identity.Authorization;
using GhaylAI.Framework.Web.Modules;
using GhaylAI.Modules.Auditing.Contracts;
using GhaylAI.Modules.Automation.Contracts;
using GhaylAI.Modules.Automation.Data;
using GhaylAI.Modules.Automation.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

[assembly: GhaylModule(typeof(GhaylAI.Modules.Automation.AutomationModule), 970)]

namespace GhaylAI.Modules.Automation;

public sealed class AutomationModule : IModule
{
    public void ConfigureServices(IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        PermissionConstants.Register(AutomationPermissions.All);
        builder.Services.AddOptions<AutomationOptions>().BindConfiguration("Automation");
        builder.Services.AddHeroDbContext<AutomationDbContext>();
        builder.Services.AddScoped<IDbInitializer, AutomationDbInitializer>();
        builder.Services.AddScoped<AutomationAccess>();
        builder.Services.AddScoped<IAutomationKnowledge, AutomationKnowledge>();
        builder.Services.AddScoped<KnowledgeWorkflows>();
        builder.Services.AddScoped<LocalConnectors>();
        builder.Services.AddSingleton<LocalSourcePolicy>();
        builder.Services.AddSingleton<AutomationConcurrency>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        var versions = endpoints.NewApiVersionSet().HasApiVersion(new ApiVersion(1)).ReportApiVersions().Build();
        var group = endpoints.MapGroup("api/v{version:apiVersion}/automation").WithTags("Automation")
            .WithApiVersionSet(versions).RequireAuthorization().NoAuditBody();
        group.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context).ConfigureAwait(false);
        });
        MapWorkflows(group);
        MapConnectors(group);
    }

    private static void MapWorkflows(RouteGroupBuilder group)
    {
        group.MapGet("/workflows", async (KnowledgeWorkflows service, CancellationToken ct) => Results.Ok(await service.ListAsync(ct).ConfigureAwait(false)))
            .RequirePermission(AutomationPermissions.Read);
        group.MapPost("/workflows", async (WorkflowRequest request, KnowledgeWorkflows service, CancellationToken ct) =>
            Results.Ok(await service.SaveAsync(null, request, ct).ConfigureAwait(false))).RequirePermission(AutomationPermissions.Manage)
            .WithMetadata(new RequestSizeLimitAttribute(96 * 1024));
        group.MapPut("/workflows/{id:guid}", async (Guid id, WorkflowRequest request, KnowledgeWorkflows service, CancellationToken ct) =>
            Results.Ok(await service.SaveAsync(id, request, ct).ConfigureAwait(false))).RequirePermission(AutomationPermissions.Manage)
            .WithMetadata(new RequestSizeLimitAttribute(96 * 1024));
        group.MapDelete("/workflows/{id:guid}", async (Guid id, KnowledgeWorkflows service, CancellationToken ct) =>
        {
            await service.DeleteAsync(id, ct).ConfigureAwait(false);
            return Results.NoContent();
        }).RequirePermission(AutomationPermissions.Manage);
        group.MapGet("/workflows/{id:guid}/preview", async (Guid id, KnowledgeWorkflows service, CancellationToken ct) =>
            Results.Ok(await service.PreviewAsync(id, ct).ConfigureAwait(false)))
            .RequirePermission(AutomationPermissions.Read, AutomationPermissions.Execute);
        group.MapPost("/workflows/{id:guid}/runs", async (Guid id, [FromQuery] int? expectedRevision,
            [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, KnowledgeWorkflows service, CancellationToken ct) =>
            Results.Ok(await service.RunAsync(id, expectedRevision, idempotencyKey, ct).ConfigureAwait(false))).RequirePermission(AutomationPermissions.Execute);
        group.MapGet("/workflows/{id:guid}/runs", async (Guid id, KnowledgeWorkflows service, CancellationToken ct) =>
            Results.Ok(await service.ListRunsAsync(id, ct).ConfigureAwait(false))).RequirePermission(AutomationPermissions.Read);
        group.MapGet("/runs/{id:guid}", async (Guid id, KnowledgeWorkflows service, CancellationToken ct) =>
            Results.Ok(await service.ReadRunAsync(id, ct).ConfigureAwait(false))).RequirePermission(AutomationPermissions.Read);
        group.MapPost("/runs/{id:guid}/cancel", async (Guid id, KnowledgeWorkflows service, CancellationToken ct) =>
        {
            await service.CancelRunAsync(id, ct).ConfigureAwait(false);
            return Results.Accepted();
        }).RequirePermission(AutomationPermissions.Execute);
    }

    private static void MapConnectors(RouteGroupBuilder group)
    {
        var connectors = group.MapGroup(string.Empty).RequirePermission(AutomationPermissions.Connectors);
        connectors.MapGet("/sources", async (LocalConnectors service, CancellationToken ct) => Results.Ok(await service.ListSourcesAsync(ct).ConfigureAwait(false)));
        connectors.MapGet("/connectors", async (LocalConnectors service, CancellationToken ct) => Results.Ok(await service.ListAsync(ct).ConfigureAwait(false)));
        connectors.MapPost("/connectors", async (ConnectorRequest request, LocalConnectors service, CancellationToken ct) =>
            Results.Ok(await service.SaveAsync(null, request, ct).ConfigureAwait(false))).WithMetadata(new RequestSizeLimitAttribute(4096));
        connectors.MapPut("/connectors/{id:guid}", async (Guid id, ConnectorRequest request, LocalConnectors service, CancellationToken ct) =>
            Results.Ok(await service.SaveAsync(id, request, ct).ConfigureAwait(false))).WithMetadata(new RequestSizeLimitAttribute(4096));
        connectors.MapDelete("/connectors/{id:guid}", async (Guid id, LocalConnectors service, CancellationToken ct) =>
        {
            await service.DeleteAsync(id, ct).ConfigureAwait(false);
            return Results.NoContent();
        });
        connectors.MapPost("/connectors/{id:guid}/sync", async (Guid id, LocalConnectors service, CancellationToken ct) =>
            Results.Ok(await service.SyncAsync(id, ct).ConfigureAwait(false)));
        connectors.MapGet("/connectors/{id:guid}/syncs", async (Guid id, LocalConnectors service, CancellationToken ct) =>
            Results.Ok(await service.HistoryAsync(id, ct).ConfigureAwait(false)));
    }
}
