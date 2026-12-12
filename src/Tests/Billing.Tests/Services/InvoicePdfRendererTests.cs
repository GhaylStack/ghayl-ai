using System.Text;
using GhaylAI.Modules.Reporting;
using GhaylAI.Modules.Reporting.Rendering;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using GhaylAI.Modules.Billing.Contracts;
using GhaylAI.Modules.Billing.Contracts.Dtos;
using GhaylAI.Modules.Billing.Services;

namespace Billing.Tests.Services;

public sealed class InvoicePdfRendererTests : IDisposable
{
    private readonly ReportCapacity _capacity = new(Options.Create(new ReportingOptions()));
    private readonly SharedChromium _chromium = new(Options.Create(new ReportingOptions()));
    public void Dispose()
    {
        _chromium.Dispose();
        _capacity.Dispose();
    }

    private InvoicePdfRenderer CreateRenderer()
    {
        var settings = new ReportingOptions();
        if (Environment.GetEnvironmentVariable("GHAYL_TEST_PDF_URL") is string endpoint)
        {
            settings.PdfWorkerUrl = new Uri(endpoint);
            settings.PdfWorkerToken = Environment.GetEnvironmentVariable("GHAYL_TEST_PDF_TOKEN");
        }
        var limits = Options.Create(settings);
        return new InvoicePdfRenderer(new PdfReportRenderer(limits, NullLogger<PdfReportRenderer>.Instance, _capacity, _chromium));
    }

    [Fact]
    public async Task PrintAsync_Should_KeepOtherContextAlive_AndRecoverCapacity_WhenFirstRequestIsCancelled()
    {
        var limits = Options.Create(new ReportingOptions());
        var printer = new PdfReportRenderer(limits, NullLogger<PdfReportRenderer>.Instance, _capacity, _chromium);
        using var cancellation = new CancellationTokenSource();
        var cancelled = printer.PrintAsync("<p>First tenant</p>", cancellation.Token);
        var surviving = printer.PrintAsync("<p>Second tenant</p>");
        var busy = await Should.ThrowAsync<GhaylAI.Framework.Core.Exceptions.CustomException>(
            () => printer.PrintAsync("<p>Third tenant</p>"));
        busy.StatusCode.ShouldBe(System.Net.HttpStatusCode.TooManyRequests);

        await cancellation.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(() => cancelled);
        (await surviving).AsSpan(0, 4).ToArray().ShouldBe("%PDF"u8.ToArray());
        var next = await printer.PrintAsync("<p>Next request</p>");
        next.AsSpan(0, 4).ToArray().ShouldBe("%PDF"u8.ToArray());
    }

    [Fact]
    public void Render_Should_Produce_NonEmpty_PdfDocument()
    {
        var now = DateTime.UtcNow;
        var dto = new InvoiceDto(
            Id: Guid.NewGuid(),
            TenantId: "acme",
            InvoiceNumber: "SUB-202605-abc123",
            PeriodYear: 2026,
            PeriodMonth: 5,
            Currency: "USD",
            SubtotalAmount: 29.00m,
            Status: InvoiceStatus.Issued,
            CreatedAtUtc: now,
            IssuedAtUtc: now,
            DueAtUtc: now.AddDays(14),
            PaidAtUtc: null,
            VoidedAtUtc: null,
            Notes: "Thank you for your business.",
            LineItems: new[]
            {
                new InvoiceLineItemDto(Guid.NewGuid(), InvoiceLineItemKind.BaseFee, null,
                    "Pro — Monthly subscription (2026-05-01 to 2026-06-01)", 1m, 29.00m, 29.00m),
            },
            Purpose: InvoicePurpose.Subscription,
            PeriodStartUtc: now,
            PeriodEndUtc: now.AddMonths(1));

        var sut = CreateRenderer();
        var bytes = sut.Render(dto);

        bytes.ShouldNotBeNull();
        bytes.Length.ShouldBeGreaterThan(0);
        Encoding.ASCII.GetString(bytes, 0, 4).ShouldBe("%PDF");
    }

    [Fact]
    public void Render_Should_Handle_Invoice_WithNoLineItems_AndNullDates()
    {
        var dto = new InvoiceDto(
            Id: Guid.NewGuid(),
            TenantId: "globex",
            InvoiceNumber: "USG-202605-def456",
            PeriodYear: 2026,
            PeriodMonth: 5,
            Currency: "EUR",
            SubtotalAmount: 0m,
            Status: InvoiceStatus.Draft,
            CreatedAtUtc: DateTime.UtcNow,
            IssuedAtUtc: null,
            DueAtUtc: null,
            PaidAtUtc: null,
            VoidedAtUtc: null,
            Notes: null,
            LineItems: Array.Empty<InvoiceLineItemDto>(),
            Purpose: InvoicePurpose.Usage,
            PeriodStartUtc: null,
            PeriodEndUtc: null);

        var bytes = CreateRenderer().Render(dto);

        bytes.Length.ShouldBeGreaterThan(0);
        Encoding.ASCII.GetString(bytes, 0, 4).ShouldBe("%PDF");
    }
}
