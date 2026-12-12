using System.Net;
using System.Text;
using System.Text.Json;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Knowledge;
using GhaylAI.Modules.Knowledge.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace Knowledge.Tests;

public sealed class BoundedModelResponseTests
{
    private const int Limit = LocalModelChatClient.MaxProviderResponseBytes;
    private const string Answer = """{"answer":"Supported [1]","citationNumbers":[1],"evidenceStatus":"supported"}""";

    [Fact]
    public async Task Oversized_advertised_length_is_rejected_before_reading_and_releases_admission()
    {
        var options = Options.Create(new KnowledgeOptions());
        var admission = new GenerationAdmission(options);
        using var stream = new TrackingStream(Encoding.UTF8.GetBytes(AnswerEnvelope("OpenAICompatible")));
        using var handler = new ModelHandler(stream, advertisedLength: Limit + 1L);
        using var clientHttp = new HttpClient(handler, disposeHandler: false);
        using var client = new LocalModelChatClient(clientHttp, options, admission);
        var ct = TestContext.Current.CancellationToken;
        var error = await Should.ThrowAsync<CustomException>(() => Ask(client, ct));
        error.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        stream.BytesRead.ShouldBe(0);

        using var nextStream = new TrackingStream(Encoding.UTF8.GetBytes(AnswerEnvelope("OpenAICompatible")));
        using var nextHandler = new ModelHandler(nextStream);
        using var nextHttp = new HttpClient(nextHandler, disposeHandler: false);
        using var next = new LocalModelChatClient(nextHttp, options, admission);
        (await Ask(next, ct)).Text.ShouldBe(Answer);
    }

    [Theory]
    [InlineData("OpenAICompatible")]
    [InlineData("Ollama")]
    public async Task Unknown_length_oversize_body_stops_after_one_overflow_byte(string provider)
    {
        var options = Options.Create(new KnowledgeOptions { Generation = new GenerationOptions { Provider = provider } });
        using var stream = new TrackingStream(new byte[Limit + 8192]);
        using var handler = new ModelHandler(stream);
        using var clientHttp = new HttpClient(handler, disposeHandler: false);
        using var client = new LocalModelChatClient(clientHttp, options, new GenerationAdmission(options));
        var error = await Should.ThrowAsync<CustomException>(() => Ask(client, TestContext.Current.CancellationToken));
        error.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        error.MessageKey.ShouldBe("The local model returned an invalid response.");
        stream.BytesRead.ShouldBe(Limit + 1);
    }

    [Theory]
    [InlineData("OpenAICompatible")]
    [InlineData("Ollama")]
    public async Task Complete_valid_JSON_exactly_at_the_byte_limit_is_accepted(string provider)
    {
        var options = Options.Create(new KnowledgeOptions { Generation = new GenerationOptions { Provider = provider } });
        byte[] bytes = Encoding.UTF8.GetBytes(AnswerEnvelope(provider).PadRight(Limit, ' '));
        bytes.Length.ShouldBe(Limit);
        using var stream = new TrackingStream(bytes);
        using var handler = new ModelHandler(stream);
        using var clientHttp = new HttpClient(handler, disposeHandler: false);
        using var client = new LocalModelChatClient(clientHttp, options, new GenerationAdmission(options));
        (await Ask(client, TestContext.Current.CancellationToken)).Text.ShouldBe(Answer);
        stream.BytesRead.ShouldBe(Limit);
    }

    [Fact]
    public async Task Non_success_body_is_not_parsed_or_buffered()
    {
        var options = Options.Create(new KnowledgeOptions());
        using var stream = new TrackingStream(new byte[Limit + 8192]);
        using var handler = new ModelHandler(stream, status: HttpStatusCode.ServiceUnavailable);
        using var clientHttp = new HttpClient(handler, disposeHandler: false);
        using var client = new LocalModelChatClient(clientHttp, options, new GenerationAdmission(options));
        var error = await Should.ThrowAsync<CustomException>(() => Ask(client, TestContext.Current.CancellationToken));
        error.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        stream.BytesRead.ShouldBe(0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Oversize_model_listing_is_unavailable(bool advertisedLength)
    {
        var options = Options.Create(new KnowledgeOptions());
        using var stream = new TrackingStream(new byte[Limit + 8192]);
        using var handler = new ModelHandler(stream, advertisedLength ? Limit + 8192L : null);
        using var clientHttp = new HttpClient(handler, disposeHandler: false);
        using var client = new LocalModelChatClient(clientHttp, options, new GenerationAdmission(options));
        (await client.IsAvailableAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();
        stream.BytesRead.ShouldBe(advertisedLength ? 0 : Limit + 1);
    }

    [Fact]
    public async Task A_body_read_failure_is_unavailable_and_does_not_leak_a_permit()
    {
        var options = Options.Create(new KnowledgeOptions());
        var admission = new GenerationAdmission(options);
        using var stream = new TrackingStream([], failReads: true);
        using var handler = new ModelHandler(stream);
        using var clientHttp = new HttpClient(handler, disposeHandler: false);
        using var client = new LocalModelChatClient(clientHttp, options, admission);
        var ct = TestContext.Current.CancellationToken;
        var error = await Should.ThrowAsync<CustomException>(() => Ask(client, ct));
        error.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        using var nextStream = new TrackingStream(Encoding.UTF8.GetBytes(AnswerEnvelope("OpenAICompatible")));
        using var nextHandler = new ModelHandler(nextStream);
        using var nextHttp = new HttpClient(nextHandler, disposeHandler: false);
        using var next = new LocalModelChatClient(nextHttp, options, admission);
        (await Ask(next, ct)).Text.ShouldBe(Answer);
    }

    [Fact]
    public async Task Cancellation_during_body_read_propagates_and_releases_the_generation_slot()
    {
        var options = Options.Create(new KnowledgeOptions());
        var admission = new GenerationAdmission(options);
        using var stream = new TrackingStream([], waitForCancellation: true);
        using var handler = new ModelHandler(stream);
        using var clientHttp = new HttpClient(handler, disposeHandler: false);
        using var client = new LocalModelChatClient(clientHttp, options, admission);
        var ct = TestContext.Current.CancellationToken;
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(ct);
        await VerifyCancellationAsync(client);
        using var nextStream = new TrackingStream(Encoding.UTF8.GetBytes(AnswerEnvelope("OpenAICompatible")));
        using var nextHandler = new ModelHandler(nextStream);
        using var nextHttp = new HttpClient(nextHandler, disposeHandler: false);
        using var next = new LocalModelChatClient(nextHttp, options, admission);
        (await Ask(next, ct)).Text.ShouldBe(Answer);

        async Task VerifyCancellationAsync(LocalModelChatClient activeClient)
        {
            var pending = Ask(activeClient, cancel.Token);
            try
            {
                await stream.Reading.Task.WaitAsync(TimeSpan.FromSeconds(5), ct);
                await cancel.CancelAsync();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending.WaitAsync(TimeSpan.FromSeconds(5), ct));
            }
            finally
            {
                await cancel.CancelAsync();
                // Drain the operation before disposing its resources, even if the entry wait failed.
                try { await pending; }
                catch (OperationCanceledException) when (cancel.IsCancellationRequested)
                {
                    // Cancellation is the expected terminal state during cleanup.
                }
            }
        }
    }

    private static Task<ChatResponse> Ask(LocalModelChatClient client, CancellationToken ct) =>
        client.GetResponseAsync([new(ChatRole.User, "Synthetic question")], cancellationToken: ct);

    private static string AnswerEnvelope(string provider) =>
        provider == "Ollama"
            ? JsonSerializer.Serialize(new { done = true, done_reason = "stop", message = new { content = Answer } })
            : JsonSerializer.Serialize(new { choices = new[] { new { finish_reason = "stop", message = new { content = Answer } } } });

    private sealed class ModelHandler(TrackingStream stream, long? advertisedLength = null,
        HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var response = new HttpResponseMessage(status) { Content = new StreamContent(stream) };
            response.Content.Headers.ContentLength = advertisedLength;
            return Task.FromResult(response);
        }
    }

    private sealed class TrackingStream(byte[] bytes, bool failReads = false, bool waitForCancellation = false) : Stream
    {
        public int BytesRead { get; private set; }
        public TaskCompletionSource<bool> Reading { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count) => Copy(buffer.AsSpan(offset, count));

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Reading.TrySetResult(true);
            if (waitForCancellation) return new ValueTask<int>(WaitAsync(cancellationToken));
            return ValueTask.FromResult(Copy(buffer.Span));
        }

        private int Copy(Span<byte> destination)
        {
            if (failReads) throw new IOException("Synthetic read failure");
            int count = Math.Min(destination.Length, bytes.Length - BytesRead);
            bytes.AsSpan(BytesRead, count).CopyTo(destination);
            BytesRead += count;
            return count;
        }

        private static async Task<int> WaitAsync(CancellationToken ct)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, ct).ConfigureAwait(false);
            return 0;
        }
    }
}
