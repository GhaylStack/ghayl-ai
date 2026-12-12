using Asp.Versioning;
using Mediator;
using GhaylAI.Modules.Reporting.Contracts.v1;
using GhaylAI.Framework.Shared.Constants;
using GhaylAI.Framework.Shared.Identity.Authorization;
using GhaylAI.Framework.Web.Modules;
using GhaylAI.Modules.Auditing.Contracts;
using GhaylAI.Modules.Reporting.Contracts;
using GhaylAI.Modules.Reporting.Rendering;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

[assembly: GhaylModule(typeof(GhaylAI.Modules.Reporting.ReportingModule), 950)]

namespace GhaylAI.Modules.Reporting;

public sealed class ReportingModule : IModule
{
    public void ConfigureServices(IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        PermissionConstants.Register(ReportPermissions.All);
        builder.Services.AddOptions<ReportingOptions>().BindConfiguration("Reporting").Validate(o =>
            o.MaxExportRows is >= 1 and <= 20000 && o.MaxPreviewSize is >= 1 and <= 200 &&
            o.MaxScopeMemberships is >= 1 and <= 100000 && o.MaxFileBytes is >= 1024 and <= 67108864 &&
            o.MemoryMiB is >= 64 and <= 2048 && o.MaxConcurrent is >= 1 and <= 8 && o.TimeoutSeconds is >= 1 and <= 300).Validate(o => o.ValidWorker(), "Configure an HTTPS PDF worker URL and an alphanumeric token of at least 32 characters together.").ValidateOnStart();
        builder.Services.AddSingleton<ReportCapacity>();
        builder.Services.AddScoped<ReportService>();
        builder.Services.AddScoped<IReportRenderer, CsvReportRenderer>();
        builder.Services.AddScoped<IReportRenderer, ExcelReportRenderer>();
        builder.Services.AddSingleton<SharedChromium>();
        builder.Services.AddSingleton<PdfReportRenderer>();
        builder.Services.AddSingleton<IHtmlPdfPrinter>(sp => sp.GetRequiredService<PdfReportRenderer>());
        builder.Services.AddScoped<IReportRenderer>(sp => sp.GetRequiredService<PdfReportRenderer>());
        builder.Services.AddScoped<IReportRenderer, PrintReportRenderer>();
    }
    public void ConfigureMiddleware(IApplicationBuilder app) { }
    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        var versions = endpoints.NewApiVersionSet().HasApiVersion(new ApiVersion(1)).ReportApiVersions().Build();
        var group = endpoints.MapGroup("api/v{version:apiVersion}/reports").WithTags("Reporting").WithApiVersionSet(versions)
            .RequireAuthorization().RequirePermission(ReportPermissions.View).WithMetadata(new NoAuditAttribute { BodyOnly = true });
        group.MapGet("", async (IMediator mediator, CancellationToken ct) => Results.Ok(await mediator.Send(new ListReportsQuery(), ct).ConfigureAwait(false)))
            .WithName("ListReports");
        group.MapGet("/{id}/units", async (string id, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ListReportUnitsQuery(id), ct).ConfigureAwait(false))).WithName("ListReportUnits");
        group.MapPost("/{id}/preview", async (string id, ReportParameters parameters, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new PreviewReportQuery(id, parameters), ct).ConfigureAwait(false))).WithName("PreviewReport");
        group.MapPost("/{id}/export/{format}", async (string id, string format, ReportParameters parameters, IMediator mediator, HttpContext http, CancellationToken ct) =>
        {
            var output = await mediator.Send(new ExportReportQuery(id, format, parameters), ct).ConfigureAwait(false);
            http.Response.Headers.CacheControl = "private, no-store";
            http.Response.Headers.XContentTypeOptions = "nosniff";
            string extension = format == "print" ? "html" : format;
            return Results.File(output.Bytes, output.MediaType, id + "." + extension);
        }).WithName("ExportReport");
    }
}