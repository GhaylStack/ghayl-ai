namespace GhaylAI.Modules.Knowledge;

public sealed class MeetingOptions
{
    public const long HardMaxUploadBytes = 128 * 1024 * 1024;
    public bool Enabled { get; set; }
    public bool EnableRecordedTranslation { get; set; }
    public string WhisperCliPath { get; set; } = "whisper-cli";
    public string ModelPath { get; set; } = string.Empty;
    public string FfmpegPath { get; set; } = "ffmpeg";
    public long MaxUploadBytes { get; set; } = 64 * 1024 * 1024;
    public int MaxDurationSeconds { get; set; } = 1800;
    public int TranscriptionTimeoutSeconds { get; set; } = 600;
    public int ConversionTimeoutSeconds { get; set; } = 120;
    public int Threads { get; set; } = 2;
    public int MaxSegments { get; set; } = 6000;
    public int MaxTranscriptCharacters { get; set; } = 200_000;
    public long MaxOutputBytes { get; set; } = 4 * 1024 * 1024;

    internal bool IsValid => MaxUploadBytes is > 0 and <= HardMaxUploadBytes &&
        MaxDurationSeconds is >= 1 and <= 7200 && TranscriptionTimeoutSeconds is >= 1 and <= 3600 &&
        ConversionTimeoutSeconds is >= 1 and <= 300 && Threads is >= 1 and <= 16 &&
        MaxSegments is >= 1 and <= 20_000 && MaxTranscriptCharacters is >= 1 and <= 500_000 &&
        MaxOutputBytes is >= 1024 and <= 16 * 1024 * 1024;
}
