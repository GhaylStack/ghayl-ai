namespace GhaylAI.Modules.Knowledge.Contracts;

public sealed record MeetingStatusDto(bool Enabled, bool Available, string Engine, string Model,
    bool FfmpegAvailable, IReadOnlyList<string> Languages, IReadOnlyList<string> SupportedFormats,
    long MaxUploadBytes, int MaxDurationSeconds, int ProcessingTimeoutSeconds, IReadOnlyList<string> Limitations,
    IReadOnlyList<string> UnavailableReasons, bool EnglishTranslationAvailable = false);

public sealed record TranscriptSegmentDto(double StartSeconds, double EndSeconds, string Text);

public sealed record MeetingTranscriptDto(DocumentDto Document, string Language, double DurationSeconds,
    IReadOnlyList<TranscriptSegmentDto> Segments, string Engine, string Model, string? TranslationTarget = null);
