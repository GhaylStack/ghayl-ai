using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;

namespace GhaylAI.Modules.Knowledge.Services;

internal sealed class MeetingUpload : IDisposable
{
    private readonly MeetingTemporaryDirectory _temporary = new();
    private readonly Dictionary<string, string> _fields = new(StringComparer.Ordinal);
    internal string FileName { get; private set; } = string.Empty;
    internal string? Title => _fields.GetValueOrDefault("title");
    internal string? Language => _fields.GetValueOrDefault("language");
    internal string? DocumentId => _fields.GetValueOrDefault("documentId");
    internal int? ExpectedVersion { get; private set; }
    internal FileStream OpenAudio() => File.OpenRead(Path.Combine(_temporary.Path, "upload"));

    internal static async Task<MeetingUpload> ReadAsync(HttpRequest request, long maximum, CancellationToken ct)
    {
        if (!MediaTypeHeaderValue.TryParse(request.ContentType, out var contentType) ||
            !string.Equals(contentType.MediaType.Value, "multipart/form-data", StringComparison.OrdinalIgnoreCase))
            throw KnowledgeValidation.Invalid("Upload a multipart form with a file field.");
        string? boundary = HeaderUtilities.RemoveQuotes(contentType.Boundary).Value;
        if (string.IsNullOrWhiteSpace(boundary) || boundary.Length > 128)
            throw KnowledgeValidation.Invalid("The audio upload form is malformed.");
        MeetingUpload? upload = new();
        try
        {
            var reader = new MultipartReader(boundary, request.Body) { BodyLengthLimit = maximum,
                HeadersCountLimit = 16, HeadersLengthLimit = 16 * 1024 };
            MultipartSection? section;
            int parts = 0;
            while ((section = await reader.ReadNextSectionAsync(ct).ConfigureAwait(false)) is not null)
            {
                if (++parts > 5 || !ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var disposition) ||
                    !string.Equals(disposition.DispositionType.Value, "form-data", StringComparison.OrdinalIgnoreCase))
                    throw KnowledgeValidation.Invalid("The audio upload form is malformed.");
                string name = HeaderUtilities.RemoveQuotes(disposition.Name).Value ?? string.Empty;
                bool file = disposition.FileName.HasValue || disposition.FileNameStar.HasValue;
                if (file)
                {
                    if (name != "file" || upload.FileName.Length != 0)
                        throw KnowledgeValidation.Invalid("Upload one audio file within the configured size limit.");
                    upload.FileName = KnowledgeValidation.RequiredText(HeaderUtilities.RemoveQuotes(
                        disposition.FileNameStar.HasValue ? disposition.FileNameStar : disposition.FileName).Value, 240, "File name");
                    await using var target = upload._temporary.CreateFile("upload");
                    await LocalWhisperTranscriber.CopyBoundedAsync(section.Body, target, maximum, ct).ConfigureAwait(false);
                }
                else
                {
                    if (name is not ("title" or "language" or "documentId" or "expectedVersion") || upload._fields.ContainsKey(name))
                        throw KnowledgeValidation.Invalid("The audio upload form is malformed.");
                    using var buffer = new MemoryStream();
                    var bytes = new byte[1024];
                    int count;
                    while ((count = await section.Body.ReadAsync(bytes.AsMemory(), ct).ConfigureAwait(false)) != 0)
                    {
                        if (buffer.Length + count > 4096) throw KnowledgeValidation.Invalid("The audio upload form is malformed.");
                        await buffer.WriteAsync(bytes.AsMemory(0, count), ct).ConfigureAwait(false);
                    }
                    upload._fields.Add(name, new UTF8Encoding(false, true).GetString(buffer.ToArray()));
                }
            }
            if (upload.FileName.Length == 0) throw KnowledgeValidation.Invalid("The file field is required.");
            if (upload._fields.TryGetValue("expectedVersion", out string? version))
            {
                if (!int.TryParse(version, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed) || parsed < 1)
                    throw KnowledgeValidation.Invalid("ExpectedVersion must be a positive integer.");
                upload.ExpectedVersion = parsed;
            }
            var completedUpload = upload;
            upload = null; // Ownership transfers to the endpoint, which disposes after closing the audio stream.
            return completedUpload;
        }
        catch (Exception exception) when (exception is InvalidDataException or DecoderFallbackException)
        {
            throw KnowledgeValidation.Invalid("The audio upload form is malformed or exceeds its size limit.");
        }
        finally { upload?.Dispose(); }
    }

    public void Dispose() => _temporary.Dispose();
}
