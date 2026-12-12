using System.Globalization;
using System.Text.Json;
using GhaylAI.Modules.Knowledge.Contracts;
using Microsoft.Extensions.Options;

namespace GhaylAI.Modules.Knowledge.Services;

public sealed class LocalWhisperTranscriber(IOptions<MeetingOptions> configuration, IMeetingProcessRunner processes) : IMeetingTranscriber, IDisposable
{
    private static readonly string[] CompressedFormats = [".mp3", ".m4a", ".ogg", ".flac", ".webm"];
    private static readonly string[] AllFormats = [".wav", .. CompressedFormats];
    private static readonly string[] SupportedLanguages = ["ar", "en", "auto"];
    private readonly SemaphoreSlim _slot = new(1, 1);
    private MeetingOptions Options => configuration.Value;

    public MeetingStatusDto GetStatus()
    {
        var reasons = new List<string>();
        if (!Options.Enabled) reasons.Add("Local meeting transcription is disabled by the administrator.");
        if (!Options.IsValid) reasons.Add("Correct the bounded Knowledge:Meetings configuration before transcription.");
        if (ResolveExecutable(Options.WhisperCliPath) is null)
            reasons.Add("Install whisper.cpp and configure Knowledge:Meetings:WhisperCliPath.");
        if (string.IsNullOrWhiteSpace(Options.ModelPath) || !Path.IsPathFullyQualified(Options.ModelPath) || !File.Exists(Options.ModelPath))
            reasons.Add("Download the multilingual Whisper model and configure an absolute Knowledge:Meetings:ModelPath.");
        bool ffmpeg = ResolveExecutable(Options.FfmpegPath) is not null;
        return new(Options.Enabled, reasons.Count == 0, "whisper.cpp", ModelName(), ffmpeg, SupportedLanguages,
            ffmpeg ? [".wav", .. CompressedFormats] : [".wav"], Options.MaxUploadBytes, Options.MaxDurationSeconds,
            Options.IsValid ? Options.TranscriptionTimeoutSeconds + Options.ConversionTimeoutSeconds : 0,
            ["Audio is processed locally; temporary audio files are deleted and original recordings are not retained.",
                "One transcription runs at a time in each application process.",
                "Automatic transcripts and timestamps can be inaccurate; verify names, numbers and decisions against the recording.",
                "Speaker identification and live recording are not provided by this endpoint.",
                "Without ffmpeg, audio must be PCM 16-bit mono WAV at 16 kHz.",
                "Availability checks configuration and local files; actual model loading is checked during transcription."], reasons,
            reasons.Count == 0 && Options.EnableRecordedTranslation);
    }

    public Task<LocalTranscript> TranscribeAsync(Stream audio, string fileName, string language, CancellationToken ct) =>
        ProcessAsync(audio, fileName, language, false, ct);

    public Task<LocalTranscript> TranslateArabicToEnglishAsync(Stream audio, string fileName, CancellationToken ct) =>
        ProcessAsync(audio, fileName, "ar", true, ct);

    private async Task<LocalTranscript> ProcessAsync(Stream audio, string fileName, string language, bool translateToEnglish, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(audio);
        ArgumentNullException.ThrowIfNull(fileName);
        if (!GetStatus().Available) throw KnowledgeValidation.Unavailable("Local transcription is unavailable. Check meeting status and install the configured tool and model.");
        if (translateToEnglish && !Options.EnableRecordedTranslation)
            throw KnowledgeValidation.Unavailable("Recorded translation is disabled by the administrator.");
        if (!SupportedLanguages.Contains(language, StringComparer.Ordinal))
            throw KnowledgeValidation.Invalid("Choose Arabic, English, or automatic language detection.");
        string suppliedExtension = Path.GetExtension(KnowledgeValidation.RequiredText(fileName, 240, "File name").Replace('\\', '/'));
        string extension = AllFormats.FirstOrDefault(format => string.Equals(format, suppliedExtension, StringComparison.OrdinalIgnoreCase))
            ?? throw KnowledgeValidation.Invalid("Choose a supported audio file format.");
        if (!await _slot.WaitAsync(0, ct).ConfigureAwait(false))
            throw KnowledgeValidation.Unavailable("Another recording is being transcribed. Retry when it finishes.");
        try
        {
            using var temporary = new MeetingTemporaryDirectory();
            string input = Path.Combine(temporary.Path, "input" + extension);
            await using (var file = temporary.CreateFile("input" + extension))
                await CopyBoundedAsync(audio, file, Options.MaxUploadBytes, ct).ConfigureAwait(false);
            string wave = Path.Combine(temporary.Path, "audio.wav");
            string? ffmpeg = ResolveExecutable(Options.FfmpegPath);
            double duration;
            if (ffmpeg is null)
            {
                if (extension != ".wav") throw KnowledgeValidation.Unavailable("Install local ffmpeg to transcribe this audio format, or upload PCM 16-bit mono 16 kHz WAV.");
                duration = MeetingAudio.ReadPcmWaveDuration(input, Options.MaxDurationSeconds);
                wave = input;
            }
            else
            {
                long maxWaveBytes = ((long)Options.MaxDurationSeconds + 2) * MeetingAudio.BytesPerSecond + 4096;
                // Input demuxers are selected by a fixed allowlist. Playlists and network protocols are disabled.
                string demuxer = extension switch { ".m4a" => "mov", ".webm" => "matroska", _ => extension[1..] };
                string[] arguments = ["-nostdin", "-hide_banner", "-loglevel", "error", "-threads", "1",
                    "-protocol_whitelist", "file", "-format_whitelist", "wav,mp3,mov,ogg,flac,matroska,webm",
                    "-f", demuxer, "-i", input, "-map", "0:a:0", "-vn", "-sn", "-dn", "-map_metadata", "-1",
                    "-ac", "1", "-ar", "16000", "-c:a", "pcm_s16le", "-t", (Options.MaxDurationSeconds + 1).ToString(CultureInfo.InvariantCulture),
                    "-fs", maxWaveBytes.ToString(CultureInfo.InvariantCulture), "-f", "wav", wave];
                await processes.RunAsync(new(ffmpeg, arguments, temporary.Path, Options.ConversionTimeoutSeconds,
                    wave, maxWaveBytes, FailureIsInvalidInput: true), ct).ConfigureAwait(false);
                if (!File.Exists(wave)) throw KnowledgeValidation.Unavailable("The local audio tool did not create a valid output file.");
                duration = MeetingAudio.ReadPcmWaveDuration(wave, Options.MaxDurationSeconds);
            }
            string output = Path.Combine(temporary.Path, "transcript");
            string executable = ResolveExecutable(Options.WhisperCliPath)
                ?? throw KnowledgeValidation.Unavailable("The local audio tool could not be started. Check its installation.");
            List<string> whisperArguments = ["-m", Options.ModelPath, "-f", wave, "-l", language,
                "-t", Options.Threads.ToString(CultureInfo.InvariantCulture), "-p", "1", "-oj", "-of", output, "-np"];
            if (translateToEnglish) whisperArguments.Add("-tr");
            await processes.RunAsync(new(executable, whisperArguments, temporary.Path, Options.TranscriptionTimeoutSeconds,
                output + ".json", Options.MaxOutputBytes), ct).ConfigureAwait(false);
            if (!File.Exists(output + ".json")) throw KnowledgeValidation.Unavailable("The local audio tool did not create a valid output file.");
            var bytes = new FileInfo(output + ".json");
            if (bytes.Length == 0 || bytes.Length > Options.MaxOutputBytes)
                throw KnowledgeValidation.Invalid("The audio tool output exceeds the configured limit.");
            string json = await File.ReadAllTextAsync(output + ".json", ct).ConfigureAwait(false);
            return ParseTranscript(json, language, duration, Options, ModelName(), translateToEnglish);
        }
        finally { _slot.Release(); }
    }

    internal static async Task CopyBoundedAsync(Stream input, Stream output, long maximum, CancellationToken ct)
    {
        var buffer = new byte[64 * 1024];
        long copied = 0;
        int count;
        while ((count = await input.ReadAsync(buffer.AsMemory(), ct).ConfigureAwait(false)) > 0)
        {
            copied += count;
            if (copied > maximum) throw KnowledgeValidation.Invalid("Upload one audio file within the configured size limit.");
            await output.WriteAsync(buffer.AsMemory(0, count), ct).ConfigureAwait(false);
        }
        if (copied == 0) throw KnowledgeValidation.Invalid("Upload one audio file within the configured size limit.");
    }

    internal static LocalTranscript ParseTranscript(string json, string requestedLanguage, double duration, MeetingOptions options,
        string model, bool translateToEnglish = false)
    {
        try
        {
            using var parsed = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 32 });
            var root = parsed.RootElement;
            bool reportedTranslation = root.TryGetProperty("params", out var parameters) &&
                parameters.TryGetProperty("translate", out var translate) && translate.GetBoolean();
            if (reportedTranslation != translateToEnglish)
                throw KnowledgeValidation.Unavailable("The local audio tool returned a different processing mode.");
            if (translateToEnglish && !root.GetProperty("model").GetProperty("multilingual").GetBoolean())
                throw KnowledgeValidation.Unavailable("Recorded translation requires a multilingual Whisper model.");
            string language = root.GetProperty("result").GetProperty("language").GetString() ?? string.Empty;
            if (language is not ("ar" or "en") || (requestedLanguage != "auto" && language != requestedLanguage))
                throw KnowledgeValidation.Invalid("The detected language is not the requested Arabic or English language.");
            var values = root.GetProperty("transcription");
            if (values.ValueKind != JsonValueKind.Array || values.GetArrayLength() > options.MaxSegments)
                throw KnowledgeValidation.Invalid("The transcript exceeds the configured segment or text limit.");
            var segments = new List<TranscriptSegmentDto>();
            int characterCount = 0;
            double previousEnd = 0;
            foreach (var item in values.EnumerateArray())
            {
                var offsets = item.GetProperty("offsets");
                double start = offsets.GetProperty("from").GetInt64() / 1000.0;
                double end = offsets.GetProperty("to").GetInt64() / 1000.0;
                string text = item.GetProperty("text").GetString()?.Trim() ?? string.Empty;
                if (start < 0 || start > duration || end < start || start < previousEnd - 0.02 ||
                    end > duration + 0.1 || text.Contains('\0', StringComparison.Ordinal))
                    throw KnowledgeValidation.Unavailable("The transcription tool returned invalid timestamps or text.");
                previousEnd = end;
                if (string.IsNullOrWhiteSpace(text)) continue;
                characterCount += text.Length;
                if (characterCount > options.MaxTranscriptCharacters)
                    throw KnowledgeValidation.Invalid("The transcript exceeds the configured segment or text limit.");
                segments.Add(new(start, Math.Min(end, duration), text));
            }
            if (segments.Count == 0) throw KnowledgeValidation.Invalid("No speech was transcribed from this recording.");
            return new(language, duration, segments, model);
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or OverflowException)
        {
            throw KnowledgeValidation.Unavailable("The transcription tool returned invalid JSON output.");
        }
    }

    internal static string? ResolveExecutable(string? configured)
    {
        if (string.IsNullOrWhiteSpace(configured) || configured.Contains('\0', StringComparison.Ordinal)) return null;
        if (Path.IsPathFullyQualified(configured)) return IsExecutable(configured) ? configured : null;
        if (configured != Path.GetFileName(configured) || configured.Contains('/', StringComparison.Ordinal) || configured.Contains('\\', StringComparison.Ordinal)) return null;
        foreach (string directory in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator))
        {
            if (!Path.IsPathFullyQualified(directory)) continue;
            string path = Path.Combine(directory, configured);
            if (IsExecutable(path)) return path;
            if (OperatingSystem.IsWindows() && IsExecutable(path + ".exe")) return path + ".exe";
        }
        return null;
    }

    private static bool IsExecutable(string path)
    {
        try
        {
            return File.Exists(path) && (OperatingSystem.IsWindows() ||
                (File.GetUnixFileMode(path) & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) != 0);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { return false; }
    }

    private string ModelName() => string.IsNullOrWhiteSpace(Options.ModelPath) ? "unconfigured" : Path.GetFileName(Options.ModelPath);

    public void Dispose() => _slot.Dispose();
}
