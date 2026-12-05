using Finbuckle.MultiTenant.Abstractions;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Framework.Shared.Multitenancy;
using GhaylAI.Modules.Billing.Data;
using GhaylAI.Modules.Billing.Localization;
using GhaylAI.Modules.Billing.Services;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Billing.Features.v1.Invoices.GetInvoicePdf;

public sealed class GetInvoicePdfQueryHandler(
    BillingDbContext dbContext,
    IMultiTenantContextAccessor<AppTenantInfo> tenantAccessor,
    IInvoicePdfRenderer renderer)
    : IQueryHandler<GetInvoicePdfQuery, InvoicePdfResult>
{
    public async ValueTask<InvoicePdfResult> Handle(GetInvoicePdfQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        // BillingDbContext is not tenant-filtered: root may download ANY tenant's invoice PDF; a tenant
        // caller is pinned to its own, so a cross-tenant id resolves to 404 and never leaks a PDF.
        var callerTenantId = tenantAccessor.MultiTenantContext?.TenantInfo?.Id
            ?? throw new UnauthorizedException("Tenant context is required.").Localized("Error.TenantContextRequired");
        var isRoot = callerTenantId == MultitenancyConstants.Root.Id;

        var invoice = await dbContext.Invoices.AsNoTracking()
            .Include(i => i.LineItems)
            .FirstOrDefaultAsync(
                i => i.Id == query.InvoiceId && (isRoot || i.TenantId == callerTenantId),
                cancellationToken)
            .ConfigureAwait(false)
            ?? throw new NotFoundException($"Invoice {query.InvoiceId} not found.")
                .Localized<BillingResources>("Billing.InvoiceNotFound", query.InvoiceId);

        var dto = invoice.ToDto();
        var content = await renderer.RenderAsync(dto, cancellationToken).ConfigureAwait(false);
        return new InvoicePdfResult(content, $"{dto.InvoiceNumber}.pdf");
    }
}
