using System.Globalization;
using System.Text;
using ClosedXML.Excel;
using GhaylAI.Modules.Reporting.Contracts;
using Microsoft.Extensions.Options;

namespace GhaylAI.Modules.Reporting.Rendering;

internal sealed class ReportStream(int limit, CancellationToken token) : MemoryStream
{
    private void Check(int size)
    {
        token.ThrowIfCancellationRequested();
        if (Position + size > limit) throw new ReportLimitException();
    }
    public override void Write(byte[] buffer, int offset, int count) { Check(count); base.Write(buffer, offset, count); }
    public override void Write(ReadOnlySpan<byte> buffer) { Check(buffer.Length); base.Write(buffer); }
    public override void WriteByte(byte value) { Check(1); base.WriteByte(value); }
    public override void SetLength(long value)
    {
        if (value > limit) throw new ReportLimitException();
        base.SetLength(value);
    }
}

public sealed class CsvReportRenderer(IOptions<ReportingOptions> options) : IReportRenderer
{
    public string Format => "csv";
    public string MediaType => "text/csv; charset=utf-8";
    public Task<byte[]> RenderAsync(ReportDocument document, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(Build(document, cancellationToken));
    }
    private byte[] Build(ReportDocument document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        using var stream = new ReportStream(options.Value.MaxFileBytes, cancellationToken);
        using var writer = new StreamWriter(stream, new UTF8Encoding(true), 1024, true) { NewLine = "\r\n" };
        var culture = CultureInfo.GetCultureInfo(document.Culture);
        writer.WriteLine(string.Join(",", document.Definition.Columns.Select(c => Field(c.Label))));
        foreach (var row in document.Result.Rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var values = row.Select((value, i) => value switch
            {
                DateTime date => date.ToString("O", CultureInfo.InvariantCulture),
                decimal or int or long => Convert.ToString(value, CultureInfo.InvariantCulture),
                _ => Field(ReportContent.Display(value, document.Definition.Columns[i].Type, culture))
            });
            writer.WriteLine(string.Join(",", values));
        }
        if (document.Result.Totals.Count != 0)
        {
            writer.WriteLine();
            foreach (var total in document.Result.Totals)
                writer.WriteLine(Field(ReportCatalog.Label("total", culture)) + "," + Field(total.Label) + "," + total.Value.ToString(CultureInfo.InvariantCulture));
        }
        writer.Flush();
        return stream.ToArray();
    }
    private static string Field(string value)
    {
        var trimmed = value.AsSpan().TrimStart();
        bool dangerous = (!trimmed.IsEmpty && "=+-@＝＋－＠".Contains(trimmed[0], StringComparison.Ordinal)) ||
            (value.Length > 0 && char.IsControl(value[0]));
        string text = (dangerous ? "'" : "") + value.Replace("\"", "\"\"", StringComparison.Ordinal);
        return "\"" + text + "\"";
    }
}

public sealed class ExcelReportRenderer(IOptions<ReportingOptions> options) : IReportRenderer
{
    public string Format => "xlsx";
    public string MediaType => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public Task<byte[]> RenderAsync(ReportDocument document, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        var culture = CultureInfo.GetCultureInfo(document.Culture);
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Report");
        sheet.RightToLeft = culture.TextInfo.IsRightToLeft;
        for (int i = 0; i < document.Definition.Columns.Length; i++)
        {
            var column = document.Definition.Columns[i];
            sheet.Cell(1, i + 1).Value = column.Label;
            sheet.Column(i + 1).Width = Math.Clamp(column.Label.Length + 8, 18, 36);
        }
        sheet.Row(1).Style.Font.Bold = true;
        sheet.SheetView.FreezeRows(1);
        int index = 2;
        foreach (var row in document.Result.Rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (int i = 0; i < row.Length; i++)
            {
                var cell = sheet.Cell(index, i + 1);
                switch (row[i])
                {
                    case null: break;
                    case DateTime date: cell.Value = date; cell.Style.DateFormat.Format = "yyyy-mm-dd hh:mm"; break;
                    case bool flag: cell.Value = flag; break;
                    case decimal number: cell.Value = number; break;
                    case long integer: cell.Value = integer; break;
                    case int small: cell.Value = small; break;
                    default: cell.Value = ReportContent.Display(row[i], document.Definition.Columns[i].Type, culture); break;
                }
            }
            index++;
        }
        foreach (var total in document.Result.Totals)
        {
            index++;
            sheet.Cell(index, 1).Value = ReportCatalog.Label("total", culture);
            sheet.Cell(index, 2).Value = total.Label;
            sheet.Cell(index, 3).Value = total.Value;
        }
        using var stream = new ReportStream(options.Value.MaxFileBytes, cancellationToken);
        workbook.SaveAs(stream);
        return Task.FromResult(stream.ToArray());
    }
}