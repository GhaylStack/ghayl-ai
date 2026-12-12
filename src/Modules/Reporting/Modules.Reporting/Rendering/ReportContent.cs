using System.Globalization;
using System.Net;
using System.Text;
using GhaylAI.Modules.Reporting.Contracts;

namespace GhaylAI.Modules.Reporting.Rendering;

internal static class ReportContent
{
    internal static readonly Lazy<string> FontCss = new(() => Font("latin") + Font("arabic"));
    internal static readonly Lazy<string> DefaultLogo = new(() => "data:image/png;base64," + Asset("mark.png"));

    private static string Asset(string name)
    {
        var assembly = typeof(ReportingModule).Assembly;
        using var input = assembly.GetManifestResourceStream(typeof(ReportingModule).Namespace + ".Assets." + name)
            ?? throw new InvalidOperationException("Missing report asset.");
        using var output = new MemoryStream();
        input.CopyTo(output);
        return Convert.ToBase64String(output.ToArray());
    }
    private static string Font(string name) => "@font-face{font-family:Report" + name +
        ";src:url(data:font/woff2;base64," + Asset(name + ".woff2") + ") format('woff2');}";
    internal static string Display(object? value, string type, CultureInfo culture) => value switch
    {
        null => "",
        DateTime date => date.ToString("g", culture),
        bool flag => ReportCatalog.Label(flag ? "yes" : "no", culture),
        string text when type == "enum" => ReportCatalog.Label(text, culture),
        IFormattable number => number.ToString(null, culture),
        _ => value.ToString() ?? ""
    };
    private static string EmbeddedLogo(string candidate) =>
        candidate.StartsWith("data:image/png;base64,", StringComparison.Ordinal) ||
        candidate.StartsWith("data:image/jpeg;base64,", StringComparison.Ordinal) ? candidate : DefaultLogo.Value;

    private static string Escape(string? value) => WebUtility.HtmlEncode(value ?? "");

    internal static string Html(ReportDocument doc, CancellationToken ct)
    {
        var culture = CultureInfo.GetCultureInfo(doc.Culture);
        static string E(string value) => Escape(value);
        var html = new StringBuilder();
        html.Append("<!doctype html><html lang='").Append(E(culture.Name)).Append("' dir='").Append(culture.TextInfo.IsRightToLeft ? "rtl" : "ltr")
            .Append("'><head><meta charset='utf-8'><meta http-equiv='Content-Security-Policy' content=\"default-src 'none'; img-src data:; font-src data:; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'\"><title>")
            .Append(E(doc.Definition.Name)).Append("</title><style>").Append(FontCss.Value)
            .Append("@page{size:A4 ").Append(doc.Definition.Columns.Length > 6 ? "landscape" : "portrait")
            .Append(";margin:15mm 10mm 17mm;@bottom-center{content:counter(page) ' / ' counter(pages);font:9pt sans-serif}}")
            .Append("body{font:10pt Reportarabic,Reportlatin,sans-serif;color:#172b3a}header{display:flex;align-items:center;gap:1em}header img{width:44px;height:44px;object-fit:contain}h1{font-size:18pt;margin:.2em 0}p{margin:.4em 0}table{border-collapse:collapse;width:100%;font-size:9pt}th,td{border-bottom:1px solid #bbb;text-align:start;padding:4px;overflow-wrap:anywhere}th{background:#eef2f5}thead{display:table-header-group}tr{break-inside:avoid}bdi{unicode-bidi:isolate}</style></head><body>")
            .Append("<header><img alt='' src='").Append(E(EmbeddedLogo(doc.LogoDataUri))).Append("'><div><bdi>").Append(E(doc.TenantName))
            .Append("</bdi><h1>").Append(E(doc.Definition.Name)).Append("</h1></div></header><p>")
            .Append(E(ReportCatalog.Label("generated", culture))).Append(" · ").Append(E(doc.GeneratedAtUtc.ToString("g", culture))).Append("</p>");
        var filters = new List<string>();
        void Filter(string key, string? value)
        {
            if (value is not null) filters.Add(E(ReportCatalog.Label(key, culture)) + " · <bdi>" + E(value) + "</bdi>");
        }
        Filter("from", doc.Parameters.From?.ToString("d", culture));
        Filter("to", doc.Parameters.To?.ToString("d", culture));
        Filter("unitId", doc.Parameters.UnitId?.ToString());
        Filter("status", doc.Parameters.Status is null ? null : ReportCatalog.Label(doc.Parameters.Status, culture));
        Filter("priority", doc.Parameters.Priority is null ? null : ReportCatalog.Label(doc.Parameters.Priority, culture));
        html.Append("<p>").Append(filters.Count == 0 ? E(ReportCatalog.Label("all", culture)) : string.Join(" | ", filters))
            .Append("</p><p>").Append(E(ReportCatalog.Label("rows", culture))).Append(" · ").Append(doc.Result.TotalCount.ToString(culture)).Append("</p><table><thead><tr>");
        foreach (var column in doc.Definition.Columns) html.Append("<th scope='col'>").Append(E(column.Label)).Append("</th>");
        html.Append("</tr></thead><tbody>");
        foreach (var row in doc.Result.Rows)
        {
            ct.ThrowIfCancellationRequested();
            html.Append("<tr>");
            for (int i = 0; i < row.Length; i++) html.Append("<td><bdi>").Append(E(Display(row[i], doc.Definition.Columns[i].Type, culture))).Append("</bdi></td>");
            html.Append("</tr>");
        }
        html.Append("</tbody></table>");
        foreach (var total in doc.Result.Totals) html.Append("<p>").Append(E(ReportCatalog.Label("total", culture))).Append(" · <bdi>")
            .Append(E(total.Label)).Append(' ').Append(E(total.Value.ToString(culture))).Append("</bdi></p>");
        return html.Append("</body></html>").ToString();
    }
}