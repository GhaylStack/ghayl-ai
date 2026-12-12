using Asp.Versioning;
using GhaylAI.Framework.Persistence;
using GhaylAI.Framework.Shared.Constants;
using GhaylAI.Framework.Web.Modules;
using GhaylAI.Modules.Files.Contracts;
using GhaylAI.Modules.Organizations.Contracts;
using GhaylAI.Modules.Workflows.Contracts;
using GhaylAI.Modules.Workflows.Data;
using GhaylAI.Modules.Workflows.Features;
using GhaylAI.Modules.Workflows.Features.v1.SaveWorkflowVersion;
using GhaylAI.Modules.Workflows.Features.v1.ActivateWorkflowVersion;
using GhaylAI.Modules.Workflows.Features.v1.CreateWorkflowRequest;
using GhaylAI.Modules.Workflows.Features.v1.ActOnWorkflow;
using GhaylAI.Modules.Workflows.Features.v1.GrantWorkflowDelegation;
using GhaylAI.Modules.Workflows.Features.v1.RevokeWorkflowDelegation;
using GhaylAI.Modules.Workflows.Features.v1.AttachWorkflowFile;
using GhaylAI.Modules.Workflows.Features.v1.ListWorkflowDefinitions;
using GhaylAI.Modules.Workflows.Features.v1.ListMyWorkflowRequests;
using GhaylAI.Modules.Workflows.Features.v1.ListWorkflowUnits;
using GhaylAI.Modules.Workflows.Features.v1.ListWorkflowTasks;
using GhaylAI.Modules.Workflows.Features.v1.GetWorkflowRequest;
using GhaylAI.Modules.Workflows.Features.v1.ListWorkflowDelegations;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

[assembly: GhaylModule(typeof(GhaylAI.Modules.Workflows.WorkflowsModule), 910)]

namespace GhaylAI.Modules.Workflows;

public sealed class WorkflowsModule : IModule
{
    public void ConfigureServices(IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        PermissionConstants.Register(WorkflowPermissions.All);
        builder.Services.AddSingleton<IOrganizationScopePermissions, WorkflowScopePermissions>();
        builder.Services.AddScoped<IFileAccessPolicy, WorkflowFilePolicy>();
        builder.Services.AddHeroDbContext<WorkflowsDbContext>();
        builder.Services.AddScoped<IDbInitializer, WorkflowsDbInitializer>();
        builder.Services.AddScoped<WorkflowAccess>();
        builder.Services.AddScoped<WorkflowWriter>();
        builder.Services.AddHealthChecks().AddDbContextCheck<WorkflowsDbContext>("db:workflows");
    }

    public void ConfigureMiddleware(IApplicationBuilder app) { }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        var versions = endpoints.NewApiVersionSet().HasApiVersion(new ApiVersion(1)).ReportApiVersions().Build();
        var group = endpoints.MapGroup("api/v{version:apiVersion}/workflows")
            .WithTags("Workflows").WithApiVersionSet(versions).RequireAuthorization();
        group.MapCreateWorkflowVersionEndpoint();
        group.MapSetActiveWorkflowVersionEndpoint();
        group.MapCreateWorkflowRequestEndpoint();
        group.MapSetWorkflowDecisionEndpoint();
        group.MapCreateWorkflowDelegationEndpoint();
        group.MapDeleteWorkflowDelegationEndpoint();
        group.MapAddWorkflowFileEndpoint();
        group.MapListWorkflowDefinitionsEndpoint();
        group.MapListMyWorkflowRequestsEndpoint();
        group.MapListWorkflowTasksEndpoint();
        group.MapListWorkflowUnitsEndpoint();
        group.MapGetWorkflowRequestEndpoint();
        group.MapListWorkflowDelegationsEndpoint();
    }
}

internal sealed class WorkflowScopePermissions : IOrganizationScopePermissions
{
    public IReadOnlyCollection<string> Permissions { get; } = WorkflowPermissions.All.Select(p => p.Name).ToArray();
}
