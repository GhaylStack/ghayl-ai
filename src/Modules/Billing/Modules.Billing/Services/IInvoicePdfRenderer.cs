using GhaylAI.Modules.Billing.Contracts.Dtos;

namespace GhaylAI.Modules.Billing.Services;

/// <summary>Renders an invoice to a self-contained PDF document (on-demand, no stored artifact).</summary>
public interface IInvoicePdfRenderer
{
    byte[] Render(InvoiceDto invoice);
    Task<byte[]> RenderAsync(InvoiceDto invoice, CancellationToken cancellationToken = default) => Task.FromResult(Render(invoice));
}
