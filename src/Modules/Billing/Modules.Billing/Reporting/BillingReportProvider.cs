using Finbuckle.MultiTenant.Abstractions;
using GhaylAI.Framework.Core.Context;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Framework.Shared.Multitenancy;
using GhaylAI.Modules.Billing.Contracts.Authorization;
using GhaylAI.Modules.Billing.Data;
using GhaylAI.Modules.Reporting.Contracts;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Billing.Reporting;

public sealed class BillingReportProvider(BillingDbContext db, IMultiTenantContextAccessor<AppTenantInfo> context, ICurrentUser user) : IReportDataProvider
{
    public string Id => "billing";
    public IReadOnlyList<string> Permissions { get; } = [BillingPermissions.View];
    private sealed record Entry(Guid Id, int Year, int Month, string Item, string? Currency, decimal? Amount, long? Used, long? Limit);

    public async Task<ReportResult> ReadAsync(ReportParameters parameters, ReportWindow window, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(window);
        var tenant = context.MultiTenantContext.TenantInfo?.Id;
        if (tenant is null || !user.IsAuthenticated() || user.GetTenant() != tenant) throw new ForbiddenException();
        var invoices = db.Invoices.AsNoTracking().Where(i => i.TenantId == tenant);
        var usage = db.UsageSnapshots.AsNoTracking().Where(s => s.TenantId == tenant);
        if (parameters.From is { } from)
        {
            int period = from.Year * 100 + from.Month;
            invoices = invoices.Where(i => i.PeriodYear * 100 + i.PeriodMonth >= period);
            usage = usage.Where(s => s.PeriodYear * 100 + s.PeriodMonth >= period);
        }
        if (parameters.To is { } to)
        {
            int period = to.Year * 100 + to.Month;
            invoices = invoices.Where(i => i.PeriodYear * 100 + i.PeriodMonth <= period);
            usage = usage.Where(s => s.PeriodYear * 100 + s.PeriodMonth <= period);
        }
        var totals = await invoices.GroupBy(i => i.SubtotalAmount.Currency)
            .OrderBy(g => g.Key).Select(g => new ReportTotal(g.Key, g.Sum(i => i.SubtotalAmount.Amount)))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        long invoiceCount = await invoices.LongCountAsync(cancellationToken).ConfigureAwait(false);
        long count = invoiceCount + await usage.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var lines = await invoices.OrderByDescending(i => i.PeriodYear).ThenByDescending(i => i.PeriodMonth).ThenBy(i => i.Id)
            .Skip(window.Offset).Take(window.Size).Select(i => new Entry(i.Id, i.PeriodYear, i.PeriodMonth, i.InvoiceNumber,
                i.SubtotalAmount.Currency, i.SubtotalAmount.Amount, null, null)).ToListAsync(cancellationToken).ConfigureAwait(false);
        if (lines.Count < window.Size)
        {
            int skip = (int)Math.Max(0,window.Offset - invoiceCount);
            var snapshots = await usage.OrderByDescending(s => s.PeriodYear).ThenByDescending(s => s.PeriodMonth).ThenBy(s => s.Id)
                .Skip(skip).Take(window.Size - lines.Count).Select(s => new { s.Id,s.PeriodYear,s.PeriodMonth,s.Resource,s.UsedUnits,s.LimitUnits })
                .ToListAsync(cancellationToken).ConfigureAwait(false);
            lines.AddRange(snapshots.Select(s => new Entry(s.Id,s.PeriodYear,s.PeriodMonth,s.Resource.ToString(),null,null,s.UsedUnits,s.LimitUnits)));
        }
        return new(lines.Select(line => new object?[] { line.Year,line.Month,line.Item,line.Currency,line.Amount,line.Used,line.Limit }).ToList(),count,totals);
    }
}
