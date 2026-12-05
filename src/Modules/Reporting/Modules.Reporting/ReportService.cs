using System.Diagnostics;
using System.Globalization;
using System.Net;
using GhaylAI.Modules.Organizations.Contracts;
using Finbuckle.MultiTenant.Abstractions;
using GhaylAI.Framework.Core.Context;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Framework.Shared.Multitenancy;
using GhaylAI.Modules.Auditing.Contracts;
using GhaylAI.Modules.Identity.Contracts.Services;
using GhaylAI.Modules.Multitenancy.Contracts;
using GhaylAI.Modules.Reporting.Contracts;
using GhaylAI.Modules.Reporting.Rendering;
using Microsoft.Extensions.Options;

namespace GhaylAI.Modules.Reporting;

public sealed class ReportService(IEnumerable<IReportDataProvider> providers, IEnumerable<IReportRenderer> renderers,
    IUserPermissionService permissions, ICurrentUser caller, IMultiTenantContextAccessor<AppTenantInfo> tenantContext,
    IOrganizationParticipants organizations, ITenantReportBrand branding, IAuditClient audit, ReportCapacity capacity, IOptions<ReportingOptions> options, TimeProvider clock)
{
    private readonly ReportingOptions _limits = options.Value;

    private AppTenantInfo Tenant()
    {
        var tenant = tenantContext.MultiTenantContext.TenantInfo;
        if (!caller.IsAuthenticated() || tenant is null || caller.GetTenant() != tenant.Id) throw new ForbiddenException();
        return tenant;
    }
    private async Task<bool> AllowedAsync(IReportDataProvider provider, CancellationToken ct)
    {
        foreach (string permission in provider.Permissions.Prepend(ReportPermissions.View))
            if (!await permissions.HasPermissionAsync(caller.GetUserId().ToString(), permission, ct).ConfigureAwait(false)) return false;
        return true;
    }

    public async Task<List<ReportDefinition>> ListAsync(CancellationToken ct)
    {
        _ = Tenant();
        List<ReportDefinition> list = [];
        foreach (var provider in providers)
            if (await AllowedAsync(provider, ct).ConfigureAwait(false)) list.Add(ReportCatalog.Describe(provider, CultureInfo.CurrentUICulture, _limits));
        return list;
    }

    public async Task<List<ReportUnit>> UnitsAsync(string id, CancellationToken ct)
    {
        _ = Tenant();
        var provider = providers.SingleOrDefault(p => p.Id == id);
        if (provider is null || !await AllowedAsync(provider, ct).ConfigureAwait(false)) throw new ForbiddenException();
        if (id is not ("directory" or "tickets")) throw Error("invalid", HttpStatusCode.BadRequest);
        string permission = id == "tickets" ? "Permissions.Tickets.View" : "Permissions.Organizations.ManageMembers";
        var units = await organizations.ListActiveUnitsAsync(permission, ct).ConfigureAwait(false);
        bool arabic = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar";
        return units.Select(u => new ReportUnit(u.Id, arabic ? u.ArabicName ?? u.Name : u.Name)).ToList();
    }

    internal async Task<ReportOutput> ExecuteAsync(string id, ReportParameters parameters, string? format, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        var tenant = Tenant();
        var provider = providers.SingleOrDefault(p => p.Id == id);
        if (provider is null || !await AllowedAsync(provider, ct).ConfigureAwait(false)) throw new ForbiddenException();
        if (format is not null && !await permissions.HasPermissionAsync(caller.GetUserId().ToString(), ReportPermissions.Export, ct).ConfigureAwait(false))
            throw new ForbiddenException();
        var culture = CultureInfo.CurrentUICulture;
        var definition = ReportCatalog.Describe(provider, culture, _limits);
        var elapsed = Stopwatch.StartNew();
        if (!await capacity.Slots.WaitAsync(0, ct).ConfigureAwait(false)) throw Error("busy", HttpStatusCode.TooManyRequests);
        using var time = CancellationTokenSource.CreateLinkedTokenSource(ct);
        time.CancelAfter(TimeSpan.FromSeconds(_limits.TimeoutSeconds));
        try
        {
            ReportCatalog.Validate(definition, parameters, format is not null);
            var renderer = format is null ? null : renderers.SingleOrDefault(r => r.Format == format && definition.Formats.Contains(format));
            if (format is not null && renderer is null) throw new ReportParameterException();
            int previewSize = parameters.PageSize ?? Math.Min(25, definition.MaxPreviewSize);
            int size = format is null ? previewSize : _limits.MaxExportRows + 1;
            int offset = format is null ? (parameters.Page - 1) * previewSize : 0;
            var result = await provider.ReadAsync(parameters, new(offset, size, _limits.MaxScopeMemberships), time.Token).ConfigureAwait(false);
            if (renderer is null) return new(result, null, null);
            if (result.TotalCount > _limits.MaxExportRows || result.Rows.Count > _limits.MaxExportRows || result.Rows.Count != result.TotalCount) throw new ReportLimitException();
            long textBytes = result.Rows.Sum(row => row.Sum(value => value is string s ? 2L * s.Length : 32L));
            // Reserve space for escaped HTML, worksheet cells and ZIP buffers before rendering.
            if (textBytes * 12L + (long)result.Rows.Count * definition.Columns.Length * 1024L > _limits.MemoryMiB * 1024L * 1024L) throw new ReportLimitException();
            string logo = ReportContent.DefaultLogo.Value;
            var bytes = await branding.ReadLogoAsync(time.Token).ConfigureAwait(false);
            if (bytes is { Length: > 8 })
            {
                if (bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[137, 80, 78, 71, 13, 10, 26, 10])) logo = "data:image/png;base64," + Convert.ToBase64String(bytes);
                else if (bytes[0] == 255 && bytes[1] == 216 && bytes[2] == 255) logo = "data:image/jpeg;base64," + Convert.ToBase64String(bytes);
            }
            var doc = new ReportDocument(definition, parameters, result, tenant.Name ?? tenant.Id, logo, culture.Name, clock.GetUtcNow().UtcDateTime);
            var file = await renderer.RenderAsync(doc, time.Token).ConfigureAwait(false);
            time.Token.ThrowIfCancellationRequested();
            if (file.Length > _limits.MaxFileBytes) throw new ReportLimitException();
            await audit.WriteActivityAsync(GhaylAI.Modules.Auditing.Contracts.ActivityKind.Query, "ReportExport/" + id + "/" + format, 200, (int)elapsed.ElapsedMilliseconds,
                responseSize: file.Length, source: "Reporting", ct: time.Token).ConfigureAwait(false);
            return new(null, file, renderer.MediaType);
        }
        catch (ReportLimitException) { throw Error("large", HttpStatusCode.RequestEntityTooLarge); }
        catch (ReportParameterException) { throw Error("invalid", HttpStatusCode.BadRequest); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw Error("timeout", HttpStatusCode.RequestTimeout); }
        finally { capacity.Slots.Release(); }
    }
    internal static CustomException Error(string key, HttpStatusCode code) =>
        new(ReportCatalog.Label(key, CultureInfo.CurrentUICulture), (IEnumerable<string>?)null, code);
}
internal sealed record ReportOutput(ReportResult? Result, byte[]? Bytes, string? ContentType);