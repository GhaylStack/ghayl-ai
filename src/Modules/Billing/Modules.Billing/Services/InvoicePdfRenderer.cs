using System.Globalization;
using System.Net;
using System.Resources;
using System.Text;
using GhaylAI.Framework.Core.Domain;
using GhaylAI.Modules.Billing.Contracts.Dtos;
using GhaylAI.Modules.Billing.Localization;
using GhaylAI.Modules.Reporting.Contracts;

namespace GhaylAI.Modules.Billing.Services;

public sealed class InvoicePdfRenderer(IHtmlPdfPrinter printer) : IInvoicePdfRenderer
{
    private static readonly ResourceManager Labels = new(typeof(BillingResources));
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public byte[] Render(InvoiceDto invoice) => RenderAsync(invoice).GetAwaiter().GetResult();

    public Task<byte[]> RenderAsync(InvoiceDto invoice, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        cancellationToken.ThrowIfCancellationRequested();
        var culture = CultureInfo.CurrentUICulture;
        var rtl = culture.TextInfo.IsRightToLeft;
        string L(string key) => WebUtility.HtmlEncode(Labels.GetString("InvoicePrint." + key, culture) ?? key);
        static string E(string? text) => WebUtility.HtmlEncode(text ?? string.Empty);
        static string Date(DateTime? value) => value?.ToString("yyyy-MM-dd", Invariant) ?? "—";
        string edge = rtl ? "right" : "left";
        string direction = rtl ? "rtl" : "ltr";
        var title = CssText(Labels.GetString("InvoicePrint.Title", culture) ?? "Invoice");
        var number = CssText(invoice.InvoiceNumber);
        var format = Money.FractionDigits(invoice.Currency) == 3 ? "0.000" : "0.00";
        var generated = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm 'UTC'", Invariant);
        var html = new StringBuilder();
        html.Append(Invariant, $$$"""
            <!doctype html><html lang="{{{E(culture.Name)}}}" dir="{{{(rtl ? "rtl" : "ltr")}}}"><head><meta charset="utf-8">
            <meta http-equiv="Content-Security-Policy" content="default-src 'none'; font-src data:; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'">
            <title>{{{E(invoice.InvoiceNumber)}}}</title><style>
            @page{size:A4;direction:{{{direction}}};margin:94pt 40pt 40pt;
            @top-{{{edge}}}{content:"{{{title}}}";width:0;max-width:0;white-space:nowrap;direction:{{{direction}}};font:bold 22pt Reportarabic,Reportlatin,sans-serif;text-align:{{{edge}}};vertical-align:bottom;padding-bottom:30pt}
            @top-center{content:"{{{number}}}";width:100%;text-align:{{{edge}}};direction:ltr;white-space:nowrap;font:12pt Reportarabic,Reportlatin,sans-serif;color:#555;vertical-align:bottom;padding-bottom:14pt}
            @bottom-center{content:"{{{L("Generated")}}} {{{generated}}}";font:8pt Reportarabic,Reportlatin,sans-serif;color:#777}}
            body{font:10pt Reportarabic,Reportlatin,sans-serif;color:#222;margin:0}
            table{width:100%;border-collapse:collapse;table-layout:fixed}
            .pair{display:flex;justify-content:space-between;gap:12pt;margin-bottom:10pt}
            th,td{text-align:start;vertical-align:top;overflow-wrap:anywhere;padding:1pt 0}
            .end{text-align:end}thead{display:table-header-group}tr{break-inside:avoid}p{margin:0}
            .subtotal{break-after:avoid;text-align:end;font-size:12pt;font-weight:bold;margin-top:10pt}
            .notes{margin-top:10pt;color:#555;white-space:pre-wrap}
            </style></head><body>
            <div class="pair"><div><b>{{{L("BilledTo")}}}</b><br><bdi>{{{E(invoice.TenantId)}}}</bdi></div>
            <div class="end"><b>{{{L("Status")}}}: {{{L(invoice.Status.ToString())}}}</b><br>{{{L("Purpose")}}}: {{{L(invoice.Purpose.ToString())}}}
            <br>{{{L("Period")}}}: <bdi>{{{invoice.PeriodYear.ToString(Invariant)}}}-{{{invoice.PeriodMonth.ToString("00", Invariant)}}}</bdi>
            """);
        if (invoice.PeriodStartUtc.HasValue && invoice.PeriodEndUtc.HasValue)
            html.Append(Invariant, $"<br><bdi>{Date(invoice.PeriodStartUtc)} → {Date(invoice.PeriodEndUtc)}</bdi>");
        html.Append(Invariant, $$"""
            </div></div><div class="pair"><span>{{L("IssuedDate")}}: <bdi>{{Date(invoice.IssuedAtUtc)}}</bdi></span>
            <span>{{L("Due")}}: <bdi>{{Date(invoice.DueAtUtc)}}</bdi></span></div>
            <table><colgroup><col style="width:50%"><col style="width:10%"><col style="width:20%"><col style="width:20%"></colgroup>
            <thead><tr><th>{{L("Description")}}</th><th class="end">{{L("Qty")}}</th>
            <th class="end">{{L("UnitPrice")}}</th><th class="end">{{L("Amount")}}</th></tr></thead><tbody>
            """);
        foreach (var line in invoice.LineItems)
        {
            cancellationToken.ThrowIfCancellationRequested();
            html.Append(Invariant, $$"""
                <tr><td><bdi>{{E(line.Description)}}</bdi></td><td class="end">{{line.Quantity.ToString("0.##", Invariant)}}</td>
                <td class="end">{{line.UnitPrice.ToString(format, Invariant)}}</td><td class="end">{{line.Amount.ToString(format, Invariant)}}</td></tr>
                """);
        }
        html.Append(Invariant, $"</tbody></table><p class='subtotal'>{L("Subtotal")}: <bdi>{invoice.SubtotalAmount.ToString(format, Invariant)} {E(invoice.Currency)}</bdi></p>");
        if (!string.IsNullOrWhiteSpace(invoice.Notes)) html.Append(Invariant, $"<p class='notes'>{L("Notes")}: {E(invoice.Notes)}</p>");
        html.Append("</body></html>");
        return printer.PrintAsync(html.ToString(), cancellationToken);
    }

    // Page margin boxes take CSS strings. Escape every scalar to keep invoice data out of the stylesheet syntax.
    private static string CssText(string value)
    {
        var escaped = new StringBuilder();
        foreach (var rune in value.EnumerateRunes())
        {
            escaped.Append('\\').Append(rune.Value.ToString("X", Invariant)).Append(' ');
        }
        return escaped.ToString();
    }
}
