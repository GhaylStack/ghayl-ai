using GhaylAI.Modules.Reporting.Contracts;
using GhaylAI.Modules.Organizations.Reporting;
using GhaylAI.Modules.Organizations.Features.v1.RevokeScopeGrant;
using GhaylAI.Modules.Organizations.Features.v1.AddScopeGrant;
using GhaylAI.Modules.Organizations.Features.v1.EndMembership;
using GhaylAI.Modules.Organizations.Features.v1.AddMembership;
using GhaylAI.Modules.Organizations.Features.v1.SetUnitActivity;
using GhaylAI.Modules.Organizations.Features.v1.MoveUnit;
using GhaylAI.Modules.Organizations.Features.v1.UpdateUnit;
using GhaylAI.Modules.Organizations.Features.v1.CreateUnit;
using GhaylAI.Modules.Organizations.Features.v1.SaveUnitType;
using GhaylAI.Modules.Organizations.Features.v1.GetUnitHistory;
using GhaylAI.Modules.Organizations.Features.v1.GetScopeGrants;
using GhaylAI.Modules.Organizations.Features.v1.GetMemberships;
using GhaylAI.Modules.Organizations.Features.v1.GetUnit;
using GhaylAI.Modules.Organizations.Features.v1.GetUnitTree;
using GhaylAI.Modules.Organizations.Features.v1.SearchUnits;
using GhaylAI.Modules.Organizations.Features.v1.ListUnitTypes;
using GhaylAI.Modules.Organizations.Features.v1.GetOrganizationCapabilities;
using Asp.Versioning;
using GhaylAI.Framework.Persistence;
using GhaylAI.Framework.Shared.Constants;
using GhaylAI.Framework.Web.Modules;
using GhaylAI.Modules.Organizations.Authorization;
using GhaylAI.Modules.Organizations.Contracts;
using GhaylAI.Modules.Organizations.Contracts.Authorization;
using GhaylAI.Modules.Organizations.Data;
using GhaylAI.Modules.Organizations.Features;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

[assembly: GhaylModule(typeof(GhaylAI.Modules.Organizations.OrganizationsModule), 900)]

namespace GhaylAI.Modules.Organizations;

public sealed class OrganizationsModule : IModule
{
    public void ConfigureServices(IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddScoped<IReportDirectoryScope, DirectoryScope>();
        PermissionConstants.Register(OrganizationsPermissions.All);
        builder.Services.AddHeroDbContext<OrganizationsDbContext>();
        builder.Services.AddScoped<IDbInitializer, OrganizationsDbInitializer>();
        builder.Services.AddScoped<OrganizationAccess>();
        builder.Services.AddScoped<IOrganizationAccess>(sp => sp.GetRequiredService<OrganizationAccess>());
        builder.Services.AddScoped<IOrganizationDuty>(sp => sp.GetRequiredService<OrganizationAccess>());
        builder.Services.AddScoped<IOrganizationParticipants>(sp => sp.GetRequiredService<OrganizationAccess>());
        builder.Services.AddScoped<OrganizationWriter>();
        builder.Services.AddHealthChecks().AddDbContextCheck<OrganizationsDbContext>("db:organizations");
    }

    public void ConfigureMiddleware(IApplicationBuilder app) { }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        var versionSet = endpoints.NewApiVersionSet().HasApiVersion(new ApiVersion(1)).ReportApiVersions().Build();
        var group = endpoints.MapGroup("api/v{version:apiVersion}/organizations")
            .WithTags("Organizations").WithApiVersionSet(versionSet).RequireAuthorization();

        group.MapGetOrganizationCapabilitiesEndpoint();
        group.MapListUnitTypesEndpoint();
        group.MapSearchUnitsEndpoint();
        group.MapGetUnitTreeEndpoint();
        group.MapGetUnitEndpoint();
        group.MapGetMembershipsEndpoint();
        group.MapGetScopeGrantsEndpoint();
        group.MapGetUnitHistoryEndpoint();
        group.MapSetUnitTypeEndpoint();
        group.MapCreateUnitEndpoint();
        group.MapUpdateUnitEndpoint();
        group.MapSetUnitParentEndpoint();
        group.MapSetUnitActivityEndpoint();
        group.MapAddMembershipEndpoint();
        group.MapEndMembershipEndpoint();
        group.MapAddScopeGrantEndpoint();
        group.MapRevokeScopeGrantEndpoint();
    }
}
