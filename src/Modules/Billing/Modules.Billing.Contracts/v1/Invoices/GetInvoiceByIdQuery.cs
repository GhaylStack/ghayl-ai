using GhaylAI.Modules.Billing.Contracts.Dtos;
using Mediator;

namespace GhaylAI.Modules.Billing.Contracts.v1.Invoices;

public sealed record GetInvoiceByIdQuery(Guid InvoiceId) : IQuery<InvoiceDto>;
