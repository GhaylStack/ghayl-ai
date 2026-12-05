using System.IO.Compression;
using System.Text;
using ClosedXML.Excel;
using GhaylAI.Modules.Reporting;
using GhaylAI.Modules.Reporting.Contracts;
using GhaylAI.Modules.Reporting.Rendering;
using Microsoft.Extensions.Options;

namespace Integration.Tests.Tests.Reporting;

public sealed class ReportRenderingTests
{
    private static readonly IOptions<ReportingOptions> Defaults = Options.Create(new ReportingOptions());
    private static ReportDocument Document(string culture, string name, string value, int count = 1)
    {
        ReportColumn[] columns = [new("name","Name","text"),new("amount","Amount","number"),new("date","Date","date")];
        var definition = new ReportDefinition("example","Mixed تقرير","",[],[],columns,["pdf","print","xlsx","csv"],100,2000);
        var date = new DateTime(2031,5,4,12,30,0,DateTimeKind.Utc);
        var rows = Enumerable.Range(0,count).Select(_ => new object?[]{value,-12.5m,date}).ToArray();
        return new(definition,new(),new(rows,count,[]),name,"data:image/png;base64,iVBORw0KGgo=",culture,date);
    }

    [Theory]
    [InlineData("=1+2")]
    [InlineData("  @label")]
    [InlineData("\t+123")]
    public async Task Spreadsheet_text_stays_literal_and_numbers_and_dates_are_typed(string label)
    {
        var doc = Document("ar-OM","Tenant",label);
        byte[] file = await new ExcelReportRenderer(Defaults).RenderAsync(doc);
        using var stream = new MemoryStream(file);
        using var workbook = new XLWorkbook(stream);
        var sheet = workbook.Worksheet(1);
        sheet.RightToLeft.ShouldBeTrue();
        sheet.Cell("A2").HasFormula.ShouldBeFalse();
        sheet.Cell("A2").GetString().ShouldBe(label);
        sheet.Cell("B2").DataType.ShouldBe(XLDataType.Number);
        sheet.Cell("B2").GetValue<decimal>().ShouldBe(-12.5m);
        sheet.Cell("C2").DataType.ShouldBe(XLDataType.DateTime);
        using var zip = new ZipArchive(new MemoryStream(file));
        zip.Entries.Any(e=>e.Name.Contains("vba",StringComparison.OrdinalIgnoreCase)).ShouldBeFalse();
        var csv = await new CsvReportRenderer(Defaults).RenderAsync(doc);
        csv.Take(3).ShouldBe(new byte[]{0xef,0xbb,0xbf});
        Encoding.UTF8.GetString(csv).ShouldContain("\"'"+label+"\",-12.5,2031-05-04");
    }

    [Fact]
    public async Task Csv_preserves_mixed_text_commas_quotes_and_multiline_cells()
    {
        var doc = Document("pt-BR","Tenant","Olá, \"عربي\"\nsecond line");
        var bytes = await new CsvReportRenderer(Defaults).RenderAsync(doc);
        Encoding.UTF8.GetString(bytes).ShouldContain("\"Olá, \"\"عربي\"\"\nsecond line\"");
    }

    [Fact]
    public async Task Parallel_prints_embed_only_their_own_brand_and_encode_markup_as_text()
    {
        var print = new PrintReportRenderer();
        var first = Document("ar-OM","TenantAlpha","<span>Mixed عربي</span>") with {LogoDataUri="data:image/png;base64,QUxQSEE="};
        var second = Document("en-US","TenantBeta","https://example.invalid/logo") with {LogoDataUri="data:image/png;base64,QkVUQQ=="};
        var files = await Task.WhenAll(print.RenderAsync(first),print.RenderAsync(second));
        string arabic = Encoding.UTF8.GetString(files[0]);
        string english = Encoding.UTF8.GetString(files[1]);
        arabic.ShouldContain("dir='rtl'");
        arabic.ShouldContain("&lt;span&gt;");
        arabic.ShouldContain(first.LogoDataUri);
        arabic.ShouldNotContain(second.TenantName);
        english.ShouldContain(second.LogoDataUri);
        english.ShouldNotContain(first.LogoDataUri);
        english.ShouldNotContain("src='https:");
        english.ShouldContain("default-src 'none'");
    }

    [Theory]
    [InlineData("https://example.invalid/branding.png")]
    [InlineData("file:///nonexistent/report-placeholder.png")]
    public async Task Print_replaces_non_embedded_logo_references(string reference)
    {
        var document = Document("en-US","Tenant","text") with {LogoDataUri=reference};
        var html = Encoding.UTF8.GetString(await new PrintReportRenderer().RenderAsync(document));
        html.ShouldNotContain(reference);
        html.ShouldContain("src='data:image/png;base64,");
    }

    [Fact]
    public async Task File_budget_rejects_an_oversized_csv_and_cancellation_stops_rendering()
    {
        var settings = Options.Create(new ReportingOptions {MaxFileBytes=1024});
        var doc = Document("en-US","Tenant",new string('x',300),20);
        await Should.ThrowAsync<ReportLimitException>(()=>new CsvReportRenderer(settings).RenderAsync(doc));
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(()=>new ExcelReportRenderer(settings).RenderAsync(doc,cancelled.Token));
    }
}
