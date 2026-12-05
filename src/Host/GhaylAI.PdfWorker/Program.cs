using System.Security.Cryptography;
using System.Text;
using GhaylAI.Modules.Reporting;
using GhaylAI.Modules.Reporting.Rendering;

var builder = WebApplication.CreateBuilder(args);
var token = builder.Configuration["PdfWorker:Token"];
if (token is not { Length: >= 32 } || !token.All(char.IsAsciiLetterOrDigit))
    throw new InvalidOperationException("Set PdfWorker__Token to a random alphanumeric value of at least 32 characters.");
var expected = Encoding.UTF8.GetBytes("Bearer " + token);
builder.Services.AddOptions<ReportingOptions>()
    .Configure(o => o.MaxFileBytes = 67108864);
builder.Services.AddSingleton<SharedChromium>();
builder.Services.AddSingleton<ReportCapacity>();
builder.Services.AddSingleton<PdfReportRenderer>();
var app = builder.Build();
app.MapPost("/pdf", async Task<IResult> (HttpContext context, PdfReportRenderer renderer, CancellationToken cancellationToken) =>
{
    var request = context.Request;
    if (!request.IsHttps) return Results.BadRequest();
    if (!CryptographicOperations.FixedTimeEquals(expected, Encoding.UTF8.GetBytes(request.Headers.Authorization.ToString())))
        return Results.Unauthorized();
    if (request.ContentType?.Split(';')[0] != "text/html") return Results.StatusCode(415);
    if (request.ContentLength is null or <= 0 or > 16777216) return Results.StatusCode(413);
    using var reader = new StreamReader(request.Body, Encoding.UTF8);
    var html = await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
    context.Response.Headers.CacheControl = "no-store";
    try
    {
        var bytes = await renderer.PrintAsync(html, cancellationToken).ConfigureAwait(false);
        return Results.File(bytes, "application/pdf");
    }
    catch (GhaylAI.Framework.Core.Exceptions.CustomException ex)
    {
        return Results.StatusCode((int)ex.StatusCode);
    }
});
await app.RunAsync().ConfigureAwait(false);
