using GhaylAI.Modules.Reporting.Contracts;
using System.Text;

namespace GhaylAI.Modules.Reporting.Rendering;

internal static class RemotePdf
{
    private static readonly HttpClient Client = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        PooledConnectionLifetime = TimeSpan.FromMinutes(2)
    }) { Timeout = Timeout.InfiniteTimeSpan };

    internal static async Task<byte[]> PrintAsync(ReportingOptions options, string html, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, options.PdfWorkerUrl);
        request.Headers.Authorization = new("Bearer", options.PdfWorkerToken);
        request.Content = new StringContent(html, Encoding.UTF8, "text/html");
        using var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentType?.MediaType != "application/pdf")
            throw new InvalidDataException("Expected a PDF from the print worker.");
        await using var input = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var output = new MemoryStream();
        var buffer = new byte[81920];
        int count;
        while ((count = await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) != 0)
        {
            if (output.Length + count > options.MaxFileBytes) throw new ReportLimitException();
            await output.WriteAsync(buffer.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
        }
        var bytes = output.ToArray();
        if (!bytes.AsSpan().StartsWith("%PDF-"u8)) throw new InvalidDataException("Invalid PDF response.");
        return bytes;
    }
}
