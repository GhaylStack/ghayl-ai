using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text;
using System.Text.Json;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Knowledge;
using GhaylAI.Modules.Knowledge.Contracts;
using GhaylAI.Modules.Knowledge.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;
using Xunit;

namespace Knowledge.Tests;

public sealed class MeetingTranscriptionTests
{
    [Fact]
    public void Arabic_segments_keep_text_and_millisecond_timestamps()
    {
        var transcript = LocalWhisperTranscriber.ParseTranscript(Json("ar", "اجتماع المشتريات الساعة التاسعة.", 100, 900), "ar", 1,
            new MeetingOptions(), "base.bin");
        transcript.Language.ShouldBe("ar");
        transcript.Segments.Single().StartSeconds.ShouldBe(0.1);
        transcript.Segments.Single().EndSeconds.ShouldBe(0.9);
        transcript.Segments.Single().Text.ShouldContain("المشتريات");
        KnowledgeMeetings.ToMarkdown("Meeting", transcript).ShouldContain("## 00:00:00.100 – 00:00:00.900");
    }

    [Theory]
    [InlineData(-1, 900)]
    [InlineData(900, 800)]
    [InlineData(0, 2000)]
    [InlineData(1040, 1060)]
    public void Invalid_or_out_of_recording_timestamps_fail(long start, long end)
    {
        Should.Throw<CustomException>(() => LocalWhisperTranscriber.ParseTranscript(Json("en", "Meeting.", start, end),
            "en", 1, new MeetingOptions(), "base.bin")).StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
    }

    [Fact]
    public void Small_end_offset_overshoot_is_clamped_when_segment_starts_within_recording()
    {
        var transcript = LocalWhisperTranscriber.ParseTranscript(Json("en", "Meeting.", 950, 1040),
            "en", 1, new MeetingOptions(), "base.bin");

        var segment = transcript.Segments.Single();
        segment.StartSeconds.ShouldBe(0.95);
        segment.EndSeconds.ShouldBe(1.0);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("not json")]
    [InlineData("{\"result\":{\"language\":\"en\"},\"transcription\":{}}")]
    [InlineData("{\"result\":{\"language\":\"en\"},\"transcription\":[]}")]
    public void Missing_or_empty_transcript_is_not_fabricated(string json)
    {
        Should.Throw<CustomException>(() => LocalWhisperTranscriber.ParseTranscript(json, "en", 1, new MeetingOptions(), "base.bin"));
    }

    [Fact]
    public void Unexpected_language_and_overlapping_segments_are_rejected()
    {
        Should.Throw<CustomException>(() => LocalWhisperTranscriber.ParseTranscript(Json("ar", "نص", 0, 900), "en", 1, new MeetingOptions(), "base.bin"));
        string overlap = JsonSerializer.Serialize(new { result = new { language = "en" }, transcription = new[]
        {
            new { offsets = new { from = 0, to = 800 }, text = "First" },
            new { offsets = new { from = 500, to = 1000 }, text = "Second" },
        } });
        Should.Throw<CustomException>(() => LocalWhisperTranscriber.ParseTranscript(overlap, "auto", 1, new MeetingOptions(), "base.bin"));
    }

    [Fact]
    public void Text_and_segment_limits_are_enforced_before_persistence()
    {
        Should.Throw<CustomException>(() => LocalWhisperTranscriber.ParseTranscript(Json("en", "long text", 0, 900), "en", 1,
            new MeetingOptions { MaxTranscriptCharacters = 3 }, "base.bin"));
        Should.Throw<CustomException>(() => LocalWhisperTranscriber.ParseTranscript(Json("en", "text", 0, 900), "en", 1,
            new MeetingOptions { MaxSegments = 0 }, "base.bin"));
    }

    [Fact]
    public void Wav_duration_uses_sample_count_and_rejects_oversized_or_truncated_files()
    {
        using var directory = new MeetingTemporaryDirectory();
        string path = Path.Combine(directory.Path, "audio.wav");
        File.WriteAllBytes(path, Wave());
        MeetingAudio.ReadPcmWaveDuration(path, 1).ShouldBe(1);
        File.WriteAllBytes(path, Wave(2));
        Should.Throw<CustomException>(() => MeetingAudio.ReadPcmWaveDuration(path, 1));
        File.WriteAllBytes(path, Wave()[..100]);
        Should.Throw<CustomException>(() => MeetingAudio.ReadPcmWaveDuration(path, 1));
    }

    [Fact]
    public async Task Unknown_length_stream_cannot_bypass_upload_limit()
    {
        using var input = new MemoryStream(new byte[12]);
        using var output = new MemoryStream();
        await Should.ThrowAsync<CustomException>(() => LocalWhisperTranscriber.CopyBoundedAsync(input, output, 10, CancellationToken.None));
        output.Length.ShouldBe(0);
    }

    [Fact]
    public async Task Actual_cli_arguments_are_separate_and_audio_paths_are_generated_privately()
    {
        using var setup = new TranscriberFixture();
        using var service = setup.Create();
        using var audio = new MemoryStream(Wave());
        var result = await service.TranscribeAsync(audio, "../../recording;touch-injected.wav", "ar", CancellationToken.None);
        result.Language.ShouldBe("ar");
        var request = setup.Requests.Single();
        request.Arguments.ShouldContain("ar");
        request.Arguments.ShouldContain("-oj");
        request.Arguments.ShouldNotContain("-tr");
        request.Arguments.ShouldNotContain(x => x.Contains("touch-injected", StringComparison.Ordinal));
        request.Arguments[request.Arguments.ToList().IndexOf("-p") + 1].ShouldBe("1");
        Directory.Exists(request.WorkingDirectory).ShouldBeFalse();
    }

    [Fact]
    public async Task Cancellation_reaches_runner_and_removes_temporary_audio()
    {
        using var setup = new TranscriberFixture();
        using var cancellation = new CancellationTokenSource();
        setup.Run = async (_, token) => { await cancellation.CancelAsync(); token.ThrowIfCancellationRequested(); };
        using var service = setup.Create();
        using var audio = new MemoryStream(Wave());
        await Should.ThrowAsync<OperationCanceledException>(() => service.TranscribeAsync(audio, "meeting.wav", "en", cancellation.Token));
        Directory.Exists(setup.Requests.Single().WorkingDirectory).ShouldBeFalse();
    }

    [Fact]
    public async Task Compressed_audio_requires_conversion_and_produces_bounded_pcm_first()
    {
        using var setup = new TranscriberFixture();
        setup.Options.FfmpegPath = setup.Options.WhisperCliPath;
        using var service = setup.Create();
        using var audio = new MemoryStream(new byte[] { 1, 2, 3 });
        await service.TranscribeAsync(audio, "meeting.mp3", "en", CancellationToken.None);
        setup.Requests.Count.ShouldBe(2);
        setup.Requests[0].Arguments.ShouldContain("-protocol_whitelist");
        setup.Requests[0].Arguments.ShouldContain("-format_whitelist");
        setup.Requests[0].Arguments.ShouldContain("-t");
        setup.Requests[0].Arguments.ShouldContain("-fs");
        Directory.Exists(setup.Requests[0].WorkingDirectory).ShouldBeFalse();
    }

    [Fact]
    public async Task Output_file_limit_is_checked_even_when_runner_returns_success()
    {
        using var setup = new TranscriberFixture();
        setup.Options.MaxOutputBytes = 1024;
        setup.Run = (request, token) => File.WriteAllTextAsync(request.OutputPath, new string('x', 1025), token);
        using var service = setup.Create();
        using var audio = new MemoryStream(Wave());
        await Should.ThrowAsync<CustomException>(() => service.TranscribeAsync(audio, "meeting.wav", "en", CancellationToken.None));
        Directory.Exists(setup.Requests.Single().WorkingDirectory).ShouldBeFalse();
    }

    [Fact]
    public void Unavailable_status_does_not_reveal_private_model_paths()
    {
        using var service = new LocalWhisperTranscriber(Options.Create(new MeetingOptions
        {
            WhisperCliPath = "/private/missing/whisper-cli", ModelPath = "/private/secret-directory/model.bin",
        }), Substitute.For<IMeetingProcessRunner>());
        var status = service.GetStatus();
        status.Available.ShouldBeFalse();
        status.Model.ShouldBe("model.bin");
        JsonSerializer.Serialize(status).ShouldNotContain("secret-directory");
        status.ProcessingTimeoutSeconds.ShouldBe(720);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Reader_and_other_tenant_cannot_process_recording(bool translate)
    {
        using var database = new KnowledgeTestDatabase();
        Guid owner = Guid.NewGuid();
        Guid reader = Guid.NewGuid();
        await using var db = database.Create("tenant-a");
        Guid collection = await KnowledgeTestDatabase.SeedAsync(db, owner, "Existing", reader: reader);
        var transcriber = Substitute.For<IMeetingTranscriber>();
        using var audio = new MemoryStream(Wave());
        var readerService = new KnowledgeMeetings(new KnowledgeAccess(db, KnowledgeTestDatabase.Caller("tenant-a", reader)),
            KnowledgeTestDatabase.Documents(db, reader), transcriber, KnowledgeTestDatabase.MeetingPermissions(reader));
        await Should.ThrowAsync<ForbiddenException>(() => readerService.TranscribeAsync(collection, audio, "meeting.wav", "Meeting", "ar", null, null, translate, CancellationToken.None));
        await using var foreign = database.Create("tenant-b");
        var foreignService = new KnowledgeMeetings(new KnowledgeAccess(foreign, KnowledgeTestDatabase.Caller("tenant-b", owner)),
            KnowledgeTestDatabase.Documents(foreign, owner), transcriber, KnowledgeTestDatabase.MeetingPermissions(owner));
        await Should.ThrowAsync<NotFoundException>(() => foreignService.TranscribeAsync(collection, audio, "meeting.wav", "Meeting", "ar", null, null, translate, CancellationToken.None));
        transcriber.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task Collection_is_rechecked_after_transcription_and_before_any_document_write()
    {
        using var database = new KnowledgeTestDatabase();
        Guid owner = Guid.NewGuid();
        await using var db = database.Create("tenant-a");
        Guid collection = await KnowledgeTestDatabase.SeedAsync(db, owner, "Existing");
        var transcriber = Substitute.For<IMeetingTranscriber>();
        transcriber.TranscribeAsync(Arg.Any<Stream>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(async _ =>
            {
                await KnowledgeTestDatabase.Collections(db, owner).DeleteAsync(collection, CancellationToken.None);
                return new LocalTranscript("en", 1, [new(0, 1, "Budget review Monday.")], "base.bin");
            });
        var service = new KnowledgeMeetings(new KnowledgeAccess(db, KnowledgeTestDatabase.Caller("tenant-a", owner)),
            KnowledgeTestDatabase.Documents(db, owner), transcriber, KnowledgeTestDatabase.MeetingPermissions(owner));
        using var audio = new MemoryStream(Wave());
        await Should.ThrowAsync<NotFoundException>(() => service.TranscribeAsync(collection, audio, "meeting.wav", "Meeting", "en", null, CancellationToken.None));
        (await db.Documents.CountAsync()).ShouldBe(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Losing_manage_during_processing_preserves_the_previous_document(bool translate)
    {
        using var database = new KnowledgeTestDatabase();
        Guid actor = Guid.NewGuid();
        await using var db = database.Create("tenant-a");
        Guid collection = await KnowledgeTestDatabase.SeedAsync(db, actor, "Original wording.");
        Guid document = await db.Documents.Select(d => d.Id).SingleAsync();
        var permissions = KnowledgeTestDatabase.MeetingPermissions(actor);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resumed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var fixture = new TranscriberFixture();
        fixture.Options.EnableRecordedTranslation = true;
        fixture.Run = async (request, ct) =>
        {
            started.SetResult();
            await resumed.Task.WaitAsync(ct);
            await File.WriteAllTextAsync(request.OutputPath, Json("ar", "Private marker", 0, 1000, translate), ct);
        };
        using var transcriber = fixture.Create();
        var meetings = new KnowledgeMeetings(new KnowledgeAccess(db, KnowledgeTestDatabase.Caller("tenant-a", actor)),
            KnowledgeTestDatabase.Documents(db, actor), transcriber, permissions);
        async Task ProcessRecordingAsync()
        {
            using var audio = new MemoryStream(Wave());
            await meetings.TranscribeAsync(collection, audio, "meeting.wav", "Recording", "ar", document, 1, translate, CancellationToken.None);
        }

        var processing = ProcessRecordingAsync();
        bool rejected = false;
        try
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
            permissions.HasCurrentPermissionAsync(actor.ToString("D"), KnowledgePermissions.Manage, Arg.Any<CancellationToken>()).Returns(false);
        }
        finally
        {
            resumed.TrySetResult();
            try { await processing; }
            catch (ForbiddenException) { rejected = true; }
        }
        rejected.ShouldBeTrue();
        await using var verification = database.Create("tenant-a");
        (await verification.Documents.SingleAsync()).Version.ShouldBe(1);
        (await verification.Chunks.Select(c => c.Text).SingleAsync()).ShouldBe("Original wording.");
        Directory.Exists(fixture.Requests.Single().WorkingDirectory).ShouldBeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Replacing_an_obsolete_recording_revision_is_rejected_before_decoding_audio(bool translate)
    {
        using var database = new KnowledgeTestDatabase();
        Guid owner = Guid.NewGuid();
        await using var editor = database.Create("tenant-a");
        Guid collection = await KnowledgeTestDatabase.SeedAsync(editor, owner, "Original wording.");
        Guid documentId = await editor.Documents.Select(d => d.Id).SingleAsync();
        await KnowledgeTestDatabase.Documents(editor, owner).AddTextAsync(collection,
            new("Correction", "Reviewed wording.", documentId, 1), CancellationToken.None);

        await using var db = database.Create("tenant-a");
        var transcriber = Substitute.For<IMeetingTranscriber>();
        var service = new KnowledgeMeetings(new KnowledgeAccess(db, KnowledgeTestDatabase.Caller("tenant-a", owner)),
            KnowledgeTestDatabase.Documents(db, owner), transcriber, KnowledgeTestDatabase.MeetingPermissions(owner));
        using var audio = new MemoryStream(Wave());
        var failure = await Should.ThrowAsync<CustomException>(() =>
            service.TranscribeAsync(collection, audio, "meeting.wav", "Meeting", "ar", documentId, 1, translate, CancellationToken.None));
        failure.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        transcriber.ReceivedCalls().ShouldBeEmpty();
        (await db.Chunks.Select(c => c.Text).SingleAsync()).ShouldBe("Reviewed wording.");
    }

    [Fact]
    public async Task An_intervening_edit_survives_retranscription_without_an_explicit_revision()
    {
        using var database = new KnowledgeTestDatabase();
        Guid owner = Guid.NewGuid();
        await using var db = database.Create("tenant-a");
        Guid collection = await KnowledgeTestDatabase.SeedAsync(db, owner, "Original wording.");
        Guid documentId = await db.Documents.Select(d => d.Id).SingleAsync();
        var transcriber = Substitute.For<IMeetingTranscriber>();
        transcriber.TranscribeAsync(Arg.Any<Stream>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(async _ =>
            {
                await using var editor = database.Create("tenant-a");
                await KnowledgeTestDatabase.Documents(editor, owner).AddTextAsync(collection,
                    new("Correction", "Reviewed wording.", documentId, 1), CancellationToken.None);
                return new LocalTranscript("en", 1, [new(0, 1, "Superseded recording.")], "base.bin");
            });
        var service = new KnowledgeMeetings(new KnowledgeAccess(db, KnowledgeTestDatabase.Caller("tenant-a", owner)),
            KnowledgeTestDatabase.Documents(db, owner), transcriber, KnowledgeTestDatabase.MeetingPermissions(owner));
        using var audio = new MemoryStream(Wave());
        var failure = await Should.ThrowAsync<CustomException>(() =>
            service.TranscribeAsync(collection, audio, "meeting.wav", "Meeting", "en", documentId, CancellationToken.None));
        failure.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        await using var verification = database.Create("tenant-a");
        (await verification.Documents.Select(d => d.Version).SingleAsync()).ShouldBe(2);
        (await verification.Chunks.Select(c => c.Text).SingleAsync()).ShouldBe("Reviewed wording.");
    }

    [Fact]
    public async Task Transcript_is_a_versioned_knowledge_document_with_searchable_timestamped_sections()
    {
        using var database = new KnowledgeTestDatabase();
        Guid owner = Guid.NewGuid();
        await using var db = database.Create("tenant-a");
        Guid collection = await KnowledgeTestDatabase.SeedAsync(db, owner, "Existing");
        var transcriber = Substitute.For<IMeetingTranscriber>();
        transcriber.TranscribeAsync(Arg.Any<Stream>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new LocalTranscript("en", 1, [new(0, 1, "Budget review Monday.")], "base.bin"));
        var access = new KnowledgeAccess(db, KnowledgeTestDatabase.Caller("tenant-a", owner));
        var documents = KnowledgeTestDatabase.Documents(db, owner);
        var service = new KnowledgeMeetings(access, documents, transcriber, KnowledgeTestDatabase.MeetingPermissions(owner));
        using var audio = new MemoryStream(Wave());
        var result = await service.TranscribeAsync(collection, audio, "meeting.wav", "Review meeting", "en", null, CancellationToken.None);
        result.Document.FileName.ShouldBe("meeting-transcript.md");
        var source = await documents.ReadAsync(result.Document.Id, 1, CancellationToken.None);
        source.Sections.ShouldContain(s => s.Section.Contains("00:00:00.000", StringComparison.Ordinal));
        (await new LexicalKnowledgeRetriever(db, access).RetrieveAsync(new("Budget review Monday", collection), CancellationToken.None))
            .ShouldContain(c => c.DocumentId == result.Document.Id && c.Quote.Contains("Monday", StringComparison.Ordinal));
        audio.Position = 0;
        var replacement = await service.TranscribeAsync(collection, audio, "new.wav", "Revised meeting", "en",
            result.Document.Id, result.Document.Version, CancellationToken.None);
        replacement.Document.Version.ShouldBe(2);
        await Should.ThrowAsync<NotFoundException>(() => documents.ReadAsync(result.Document.Id, 1, CancellationToken.None));
    }

    [Theory]
    [InlineData("answer")]
    [InlineData("summarize")]
    [InlineData("extract")]
    public async Task Stored_transcripts_use_existing_answer_summary_and_extract_authorization(string task)
    {
        using var database = new KnowledgeTestDatabase();
        Guid owner = Guid.NewGuid();
        await using var db = database.Create("tenant-a");
        Guid collection = await KnowledgeTestDatabase.SeedAsync(db, owner, "Existing");
        var transcriber = Substitute.For<IMeetingTranscriber>();
        transcriber.TranscribeAsync(Arg.Any<Stream>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new LocalTranscript("en", 1, [new(0, 1, "Budget review Monday.")], "base.bin"));
        var access = new KnowledgeAccess(db, KnowledgeTestDatabase.Caller("tenant-a", owner));
        var documents = KnowledgeTestDatabase.Documents(db, owner);
        using var audio = new MemoryStream(Wave());
        var transcript = await new KnowledgeMeetings(access, documents, transcriber, KnowledgeTestDatabase.MeetingPermissions(owner)).TranscribeAsync(collection, audio,
            "meeting.wav", "Review meeting", "en", null, CancellationToken.None);
        var model = Substitute.For<IChatClient>();
        model.GetResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions?>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                string context = call.ArgAt<IEnumerable<ChatMessage>>(0).Single(m => m.Role == ChatRole.User).Text;
                using var parsed = JsonDocument.Parse(context);
                int number = parsed.RootElement.GetProperty("evidence").EnumerateArray()
                    .First(e => e.GetProperty("text").GetString()!.Contains("Budget review Monday", StringComparison.Ordinal))
                    .GetProperty("number").GetInt32();
                return new ChatResponse(new ChatMessage(ChatRole.Assistant, JsonSerializer.Serialize(new
                {
                    answer = $"Budget review Monday [{number}].", citationNumbers = new[] { number }, evidenceStatus = "supported",
                })));
            });
        var assistant = new KnowledgeAssistant(db, access, new LexicalKnowledgeRetriever(db, access), model,
            Options.Create(new KnowledgeOptions()), TimeProvider.System);
        var response = await assistant.AskAsync(new("Budget review Monday", collection, task,
            DocumentId: task == "answer" ? null : transcript.Document.Id, Language: "en"), CancellationToken.None);
        response.Refused.ShouldBeFalse();
        response.Citations.ShouldAllBe(c => c.DocumentId == transcript.Document.Id && c.DocumentVersion == 1);
        response.Citations.ShouldContain(c => c.Section.Contains("00:00:00.000", StringComparison.Ordinal));

        await documents.AddTextAsync(collection, new("Corrected minutes", "Budget review Friday.",
            transcript.Document.Id, transcript.Document.Version), CancellationToken.None);
        var history = await assistant.ReadConversationAsync(response.ConversationId, CancellationToken.None);
        var oldTurn = history.Messages.Single();
        oldTurn.AccessRevoked.ShouldBeTrue();
        oldTurn.Answer.ShouldBeEmpty();
        oldTurn.Citations.ShouldBeEmpty();
    }

    [Fact]
    [SuppressMessage("Reliability", "CA2025:Ensure tasks using IDisposable instances complete before the instances are disposed",
        Justification = "The first request is unconditionally awaited in finally before disposal; this test must overlap two requests to verify the capacity boundary.")]
    public async Task Concurrent_transcription_is_rejected_without_starting_a_second_process()
    {
        using var setup = new TranscriberFixture();
        using var cancellation = new CancellationTokenSource();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        setup.Run = async (_, token) => { started.SetResult(); await Task.Delay(Timeout.InfiniteTimeSpan, token); };
        using var service = setup.Create();
        using var firstAudio = new MemoryStream(Wave());
        var first = service.TranscribeAsync(firstAudio, "first.wav", "en", cancellation.Token);
        bool cancelled = false;
        try
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            using var secondAudio = new MemoryStream(Wave());
            (await Should.ThrowAsync<CustomException>(() => service.TranscribeAsync(secondAudio, "second.wav", "en", CancellationToken.None)))
                .StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        }
        finally
        {
            await cancellation.CancelAsync();
            try { await first; }
            catch (OperationCanceledException) { cancelled = true; }
        }
        cancelled.ShouldBeTrue();
        setup.Requests.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Multipart_parser_bounds_audio_and_uses_private_temporary_files()
    {
        using var form = new MultipartFormDataContent("meeting-boundary");
        using var titleContent = new StringContent("اجتماع المشتريات");
        using var languageContent = new StringContent("ar");
        using var documentContent = new StringContent(Guid.NewGuid().ToString());
        using var versionContent = new StringContent("2");
        using var fileContent = new ByteArrayContent(Wave());
        form.Add(titleContent, "title");
        form.Add(languageContent, "language");
        form.Add(documentContent, "documentId");
        form.Add(versionContent, "expectedVersion");
        form.Add(fileContent, "file", "اجتماع.wav");
        var context = new DefaultHttpContext();
        context.Request.ContentType = form.Headers.ContentType!.ToString();
        using var body = new MemoryStream(await form.ReadAsByteArrayAsync());
        context.Request.Body = body;
        using var upload = await MeetingUpload.ReadAsync(context.Request, 40_000, CancellationToken.None);
        upload.Title.ShouldBe("اجتماع المشتريات");
        upload.FileName.ShouldBe("اجتماع.wav");
        upload.Language.ShouldBe("ar");
        upload.ExpectedVersion.ShouldBe(2);
        await using var input = upload.OpenAudio();
        input.Length.ShouldBe(Wave().Length);
        if (!OperatingSystem.IsWindows())
            File.GetUnixFileMode(Path.GetDirectoryName(input.Name)!).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("2147483648")]
    public async Task Invalid_multipart_revision_is_rejected(string version)
    {
        using var form = new MultipartFormDataContent();
        using var file = new ByteArrayContent(Wave());
        using var value = new StringContent(version);
        form.Add(file, "file", "meeting.wav");
        form.Add(value, "expectedVersion");
        var request = new DefaultHttpContext().Request;
        request.ContentType = form.Headers.ContentType!.ToString();
        using var body = new MemoryStream(await form.ReadAsByteArrayAsync());
        request.Body = body;
        (await Should.ThrowAsync<CustomException>(() => MeetingUpload.ReadAsync(request, 40_000, CancellationToken.None)))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    internal static byte[] Wave(int seconds = 1)
    {
        int size = seconds * MeetingAudio.BytesPerSecond;
        var bytes = new byte[44 + size];
        "RIFF"u8.CopyTo(bytes);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), bytes.Length - 8);
        "WAVEfmt "u8.CopyTo(bytes.AsSpan(8));
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(16), 16);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(20), 1);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(22), 1);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(24), MeetingAudio.SampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(28), MeetingAudio.BytesPerSecond);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(32), 2);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(34), 16);
        "data"u8.CopyTo(bytes.AsSpan(36));
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(40), size);
        return bytes;
    }

    [Fact]
    public async Task Recorded_translation_requires_opt_in_and_saves_a_labeled_timestamped_English_source()
    {
        using var setup = new TranscriberFixture();
        using var transcriber = setup.Create();
        using var audio = new MemoryStream(Wave());
        transcriber.GetStatus().EnglishTranslationAvailable.ShouldBeFalse();
        await Should.ThrowAsync<CustomException>(() => transcriber.TranslateArabicToEnglishAsync(audio, "meeting.wav", CancellationToken.None));
        setup.Requests.ShouldBeEmpty();
        setup.Options.EnableRecordedTranslation = true;
        transcriber.GetStatus().EnglishTranslationAvailable.ShouldBeTrue();
        setup.Run = (request, ct) => File.WriteAllTextAsync(request.OutputPath, Json("ar", "The meeting ended.", 0, 1000, true), ct);

        using var database = new KnowledgeTestDatabase();
        Guid owner = Guid.NewGuid();
        await using var db = database.Create("tenant-a");
        Guid collection = await KnowledgeTestDatabase.SeedAsync(db, owner, "Existing.");
        var service = new KnowledgeMeetings(new KnowledgeAccess(db, KnowledgeTestDatabase.Caller("tenant-a", owner)),
            KnowledgeTestDatabase.Documents(db, owner), transcriber, KnowledgeTestDatabase.MeetingPermissions(owner));
        await Should.ThrowAsync<CustomException>(() => service.TranscribeAsync(collection, audio, "meeting.wav", "Meeting", "auto", null, null, true, CancellationToken.None));
        setup.Requests.ShouldBeEmpty();
        var result = await service.TranscribeAsync(collection, audio, "meeting.wav", "Meeting", "ar", null, null, true, CancellationToken.None);
        result.Language.ShouldBe("ar");
        result.TranslationTarget.ShouldBe("en");
        result.Document.FileName.ShouldBe("meeting-translation-en.md");
        var stored = await db.Chunks.Where(c => c.DocumentId == result.Document.Id).ToListAsync();
        stored.ShouldContain(c => c.Text.Contains("Automatic English translation", StringComparison.Ordinal));
        stored.ShouldContain(c => c.Text.Contains("The meeting ended.", StringComparison.Ordinal) && c.Section.Contains("00:00:01.000", StringComparison.Ordinal));
        var arguments = setup.Requests.Single().Arguments.ToList();
        arguments.ShouldContain("-tr");
        arguments[arguments.IndexOf("-l") + 1].ShouldBe("ar");
        Directory.Exists(setup.Requests.Single().WorkingDirectory).ShouldBeFalse();
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void Unexpected_translation_mode_is_rejected(bool reported, bool requested)
    {
        Should.Throw<CustomException>(() => LocalWhisperTranscriber.ParseTranscript(
            Json("ar", "example", 0, 1000, reported), "ar", 1, new MeetingOptions(), "base.bin", requested));
    }

    private static string Json(string language, string text, long start, long end, bool translate = false) => JsonSerializer.Serialize(new
    {
        @params = new { translate }, model = new { multilingual = true }, result = new { language },
        transcription = new[] { new { offsets = new { from = start, to = end }, text } },
    });

    private sealed class TranscriberFixture : IMeetingProcessRunner, IDisposable
    {
        private readonly MeetingTemporaryDirectory _directory = new();
        internal MeetingOptions Options { get; }
        internal List<MeetingProcessRequest> Requests { get; } = [];
        internal Func<MeetingProcessRequest, CancellationToken, Task>? Run { get; set; }

        internal TranscriberFixture()
        {
            string executable = Path.Combine(_directory.Path, "whisper-cli");
            string model = Path.Combine(_directory.Path, "base.bin");
            File.WriteAllText(executable, "Test process runner seam; never executed.");
            File.WriteAllText(model, "Test model seam; never loaded.");
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(executable, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            Options = new MeetingOptions { Enabled = true, WhisperCliPath = executable, ModelPath = model, FfmpegPath = string.Empty };
        }

        internal LocalWhisperTranscriber Create() => new(Microsoft.Extensions.Options.Options.Create(Options), this);

        public async Task RunAsync(MeetingProcessRequest request, CancellationToken ct)
        {
            Requests.Add(request);
            if (Run is not null) { await Run(request, ct); return; }
            if (request.Arguments.Contains("-oj"))
            {
                string language = request.Arguments[request.Arguments.ToList().IndexOf("-l") + 1];
                await File.WriteAllTextAsync(request.OutputPath, Json(language == "auto" ? "en" : language, "Meeting review.", 0, 1000), ct);
            }
            else await File.WriteAllBytesAsync(request.OutputPath, Wave(), ct);
        }

        public void Dispose() => _directory.Dispose();
    }
}
