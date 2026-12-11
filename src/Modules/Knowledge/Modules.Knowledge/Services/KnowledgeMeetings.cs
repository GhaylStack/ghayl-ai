using System.Globalization;
using System.Text;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Knowledge.Contracts;

namespace GhaylAI.Modules.Knowledge.Services;

public sealed class KnowledgeMeetings(KnowledgeAccess access, KnowledgeDocuments documents, IMeetingTranscriber transcriber)
{
    public MeetingStatusDto GetStatus()
    {
        _ = access.RequireTenant();
        return transcriber.GetStatus();
    }

    public Task<MeetingTranscriptDto> TranscribeAsync(Guid collectionId, Stream audio, string fileName,
        string? title, string? language, Guid? documentId, CancellationToken ct) =>
        TranscribeAsync(collectionId, audio, fileName, title, language, documentId, null, ct);

    public async Task<MeetingTranscriptDto> TranscribeAsync(Guid collectionId, Stream audio, string fileName,
        string? title, string? language, Guid? documentId, int? expectedVersion, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(audio);
        // Reject inaccessible collections and replacement IDs before reading or decoding audio.
        await access.RequireCollectionAsync(collectionId, true, ct).ConfigureAwait(false);
        if (expectedVersion is < 1) throw KnowledgeValidation.Invalid("ExpectedVersion must be a positive integer.");
        if (expectedVersion.HasValue && !documentId.HasValue) throw KnowledgeValidation.Invalid("DocumentId must be a UUID.");
        if (documentId is { } existingId)
        {
            var existing = await access.RequireDocumentAsync(existingId, true, ct).ConfigureAwait(false);
            if (existing.CollectionId != collectionId) throw new NotFoundException();
            if (expectedVersion is { } requested && requested != existing.Version)
                throw KnowledgeValidation.Conflict("The document changed while it was being replaced. Reload it and retry.");
            expectedVersion ??= existing.Version;
        }
        string safeTitle = KnowledgeValidation.RequiredText(title, 240, "Title");
        string selectedLanguage = (language?.Trim().ToUpperInvariant() ?? "AUTO") switch
        {
            "" or "AUTO" => "auto", "AR" => "ar", "EN" => "en",
            _ => throw KnowledgeValidation.Invalid("Choose Arabic, English, or automatic language detection."),
        };
        var result = await transcriber.TranscribeAsync(audio, fileName, selectedLanguage, ct).ConfigureAwait(false);
        // Transcription can take minutes. Recheck authorization before constructing or saving the document.
        await access.RequireCollectionAsync(collectionId, true, ct).ConfigureAwait(false);
        string markdown = ToMarkdown(safeTitle, result);
        await using var source = new MemoryStream(Encoding.UTF8.GetBytes(markdown), false);
        var document = await documents.UploadAsync(collectionId, source, "meeting-transcript.md", safeTitle,
            documentId, expectedVersion, ct).ConfigureAwait(false);
        return new(document, result.Language, result.DurationSeconds, result.Segments, "whisper.cpp", result.Model);
    }

    internal static string ToMarkdown(string title, LocalTranscript result)
    {
        var text = new StringBuilder();
        text.Append("# ").AppendLine(title).AppendLine();
        text.AppendLine(result.Language == "ar"
            ? "تفريغ آلي للصوت؛ راجع التسجيل الأصلي للتحقق من الكلمات والأسماء."
            : "Automatic audio transcript; verify words and names against the original recording.");
        foreach (var segment in result.Segments)
        {
            text.AppendLine().Append("## ").Append(Timestamp(segment.StartSeconds)).Append(" – ")
                .AppendLine(Timestamp(segment.EndSeconds)).AppendLine().AppendLine(segment.Text);
        }
        return text.ToString();
    }

    private static string Timestamp(double seconds) => TimeSpan.FromSeconds(seconds).ToString(@"hh\:mm\:ss\.fff", CultureInfo.InvariantCulture);
}

public interface IMeetingTranscriber
{
    MeetingStatusDto GetStatus();
    Task<LocalTranscript> TranscribeAsync(Stream audio, string fileName, string language, CancellationToken ct);
}

public sealed record LocalTranscript(string Language, double DurationSeconds, IReadOnlyList<TranscriptSegmentDto> Segments, string Model);
