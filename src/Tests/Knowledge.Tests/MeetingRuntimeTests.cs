using System.Runtime.CompilerServices;
using System.Diagnostics;
using System.Net;
using System.Text.Json;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Knowledge;
using GhaylAI.Modules.Knowledge.Services;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace Knowledge.Tests;

public sealed class MeetingRuntimeTests(ITestOutputHelper output)
{
    [MeetingRuntimeFact]
    public async Task Real_whisper_model_transcribes_the_pinned_English_fixture_and_stores_searchable_evidence()
    {
        var options = new MeetingOptions
        {
            Enabled = true,
            WhisperCliPath = Environment.GetEnvironmentVariable("GHAYL_MEETING_WHISPER_CLI")!,
            ModelPath = Environment.GetEnvironmentVariable("GHAYL_MEETING_MODEL")!,
            FfmpegPath = Environment.GetEnvironmentVariable("GHAYL_MEETING_FFMPEG") ?? string.Empty,
            TranscriptionTimeoutSeconds = 180, Threads = 1,
        };
        using var transcriber = new LocalWhisperTranscriber(Options.Create(options), new MeetingProcessRunner());
        transcriber.GetStatus().Available.ShouldBeTrue();
        using var database = new KnowledgeTestDatabase();
        Guid owner = Guid.NewGuid();
        await using var db = database.Create("tenant-a");
        Guid collection = await KnowledgeTestDatabase.SeedAsync(db, owner, "Existing records.");
        var access = new KnowledgeAccess(db, KnowledgeTestDatabase.Caller("tenant-a", owner));
        var documents = KnowledgeTestDatabase.Documents(db, owner);
        var meetings = new KnowledgeMeetings(access, documents, transcriber, KnowledgeTestDatabase.MeetingPermissions(owner));
        await using var audio = File.OpenRead(Environment.GetEnvironmentVariable("GHAYL_MEETING_FIXTURE")!);
        var elapsed = Stopwatch.StartNew();
        var result = await meetings.TranscribeAsync(collection, audio, "jfk.wav", "Whisper runtime fixture", "en", null, CancellationToken.None);
        elapsed.Stop();
        result.DurationSeconds.ShouldBeInRange(10, 12);
        result.Segments.ShouldNotBeEmpty();
        string transcript = string.Join(' ', result.Segments.Select(s => s.Text));
        output.WriteLine(JsonSerializer.Serialize(new { result.Language, result.DurationSeconds, SegmentCount = result.Segments.Count,
            ElapsedSeconds = elapsed.Elapsed.TotalSeconds, Transcript = transcript }));
        transcript.Contains("country", StringComparison.OrdinalIgnoreCase).ShouldBeTrue();
        result.Segments.ShouldAllBe(s => s.StartSeconds >= 0 && s.EndSeconds <= result.DurationSeconds);
        var source = await documents.ReadAsync(result.Document.Id, null, CancellationToken.None);
        source.FileName.ShouldBe("meeting-transcript.md");
        (await new LexicalKnowledgeRetriever(db, access).RetrieveAsync(new("country", collection), CancellationToken.None))
            .ShouldContain(c => c.DocumentId == result.Document.Id);
    }

    [MeetingRuntimeFact(true)]
    public async Task Real_native_process_timeout_and_cancellation_terminate_within_a_bounded_grace_period()
    {
        using var temporary = new MeetingTemporaryDirectory();
        string ffmpeg = Environment.GetEnvironmentVariable("GHAYL_MEETING_FFMPEG")!;
        string[] arguments = ["-nostdin", "-hide_banner", "-loglevel", "error", "-re", "-f", "lavfi", "-i",
            "anullsrc=r=16000:cl=mono", "-t", "30", "-f", "null", "-"];
        var runner = new MeetingProcessRunner();
        var request = new MeetingProcessRequest(ffmpeg, arguments, temporary.Path, 1, Path.Combine(temporary.Path, "unused"), 1024);
        var elapsed = Stopwatch.StartNew();
        var failure = await Should.ThrowAsync<CustomException>(() => runner.RunAsync(request, CancellationToken.None));
        failure.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        elapsed.Elapsed.TotalSeconds.ShouldBeLessThan(7);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(250));
        elapsed.Restart();
        await Should.ThrowAsync<OperationCanceledException>(() => runner.RunAsync(request with { TimeoutSeconds = 30 }, cancellation.Token));
        elapsed.Elapsed.TotalSeconds.ShouldBeLessThan(6);
    }
}

[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class MeetingRuntimeFactAttribute : FactAttribute
{
    public bool RequiresFfmpeg { get; }

    public MeetingRuntimeFactAttribute(bool requiresFfmpeg = false, [CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = 0)
        : base(sourceFilePath, sourceLineNumber)
    {
        RequiresFfmpeg = requiresFfmpeg;
        if (new[] { "GHAYL_MEETING_WHISPER_CLI", "GHAYL_MEETING_MODEL", "GHAYL_MEETING_FIXTURE" }
            .Any(name => string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(name))))
            Skip = "Opt-in real whisper.cpp integration requires explicit CLI, model and licensed fixture paths; no simulated runtime result is counted.";
        else if (RequiresFfmpeg && string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GHAYL_MEETING_FFMPEG")))
            Skip = "The native process timeout/cancellation check requires an explicit local ffmpeg executable.";
    }
}
