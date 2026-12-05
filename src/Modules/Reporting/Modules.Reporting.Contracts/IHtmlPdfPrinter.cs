namespace GhaylAI.Modules.Reporting.Contracts;

/// <summary>Prints server-generated HTML with the application's embedded fonts and isolated Chromium process.</summary>
public interface IHtmlPdfPrinter
{
    Task<byte[]> PrintAsync(string html, CancellationToken cancellationToken = default);
}
