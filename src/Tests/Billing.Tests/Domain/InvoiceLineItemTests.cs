using GhaylAI.Modules.Billing.Contracts;
using GhaylAI.Modules.Billing.Domain;

namespace Billing.Tests.Domain;

/// <summary>
/// InvoiceLineItem.Create is internal; line items are exercised through
/// <see cref="Invoice.AddLineItem"/> which is the only public construction path.
/// </summary>
public sealed class InvoiceLineItemTests
{
    private static Invoice NewDraft() =>
        Invoice.CreateDraft("tenant-1", "INV-202601-tenant-1", 2026, 1, "USD");

    #region Happy Path

    [Fact]
    public void Create_Should_Compute_Amount_As_Quantity_Times_UnitPrice()
    {
        var inv = NewDraft();

        var line = inv.AddLineItem(InvoiceLineItemKind.Overage, "calls", 100m, 0.02m);

        line.Quantity.ShouldBe(100m);
        line.UnitPrice.ShouldBe(0.02m);
        line.Amount.Amount.ShouldBe(2.00m);
        line.InvoiceId.ShouldBe(inv.Id);
        line.Kind.ShouldBe(InvoiceLineItemKind.Overage);
    }

    [Fact]
    public void Create_Should_Allow_Zero_Quantity_And_Zero_Price()
    {
        var inv = NewDraft();

        var line = inv.AddLineItem(InvoiceLineItemKind.Adjustment, "credit", 0m, 0m);

        line.Amount.Amount.ShouldBe(0m);
    }

    #endregion

    // Currency amounts must reach the test as decimal literals, including the exact half-cent case.
    public static TheoryData<string, decimal, decimal> CurrencyPrecisionExamples => new()
    {
        { "OMR", 0.001m, 0.001m },
        { "OMR", 1.2345m, 1.235m },
        { "USD", 1.2345m, 1.23m },
    };

    [Theory]
    [MemberData(nameof(CurrencyPrecisionExamples))]
    public void Line_amount_uses_currency_precision(string currency, decimal price, decimal expected)
    {
        var invoice = Invoice.CreateDraft("tenant-1", "INV-202601-precision", 2026, 1, currency);
        var line = invoice.AddLineItem(InvoiceLineItemKind.BaseFee, "test", 1m, price);
        line.Amount.Amount.ShouldBe(expected);
        invoice.SubtotalAmount.Amount.ShouldBe(expected);
        invoice.Currency.ShouldBe(currency);
    }

    #region Exceptions

    [Fact]
    public void Create_Should_Throw_When_Description_Blank()
    {
        var inv = NewDraft();

        Should.Throw<ArgumentException>(() =>
            inv.AddLineItem(InvoiceLineItemKind.BaseFee, "  ", 1m, 1m));
    }

    [Fact]
    public void Create_Should_Throw_When_Quantity_Negative()
    {
        var inv = NewDraft();

        Should.Throw<ArgumentOutOfRangeException>(() =>
            inv.AddLineItem(InvoiceLineItemKind.BaseFee, "bad qty", -1m, 1m));
    }

    [Fact]
    public void Create_Should_Throw_When_UnitPrice_Negative()
    {
        var inv = NewDraft();

        Should.Throw<ArgumentOutOfRangeException>(() =>
            inv.AddLineItem(InvoiceLineItemKind.BaseFee, "bad price", 1m, -1m));
    }

    #endregion

    #region Edge Cases

    [Fact]
    public void Resource_Should_Be_Null_Until_Attached()
    {
        var inv = NewDraft();

        var line = inv.AddLineItem(InvoiceLineItemKind.Overage, "no-resource", 1m, 1m);

        line.Resource.ShouldBeNull();
    }

    #endregion
}
