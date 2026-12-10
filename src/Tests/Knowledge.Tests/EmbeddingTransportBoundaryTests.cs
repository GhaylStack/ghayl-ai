using System.Net;
using System.Text;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Knowledge;
using GhaylAI.Modules.Knowledge.Services;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace Knowledge.Tests;

public sealed class EmbeddingTransportBoundaryTests
{
    private const int Limit = LocalEmbeddingClient.MaximumResponseBytes;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Oversized_model_listing_reports_unavailable_without_throwing(bool knownLength)
    {
        using var stream = new CountingStream(new byte[Limit + 8192]);
        using var handler = new ProviderHandler(stream, knownLength ? Limit + 8192L : null);
        using var http = new HttpClient(handler);
        var client = new LocalEmbeddingClient(http, Settings());
        (await client.IsAvailableAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();
        stream.BytesRead.ShouldBe(knownLength ? 0 : Limit + 1);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task Oversized_tokenizer_or_vector_response_fails_closed(bool vector, bool knownLength)
    {
        using var stream = new CountingStream(new byte[Limit + 8192]);
        using var handler = new ProviderHandler(stream, knownLength ? Limit + 8192L : null, vectorOnly: vector);
        using var http = new HttpClient(handler);
        var client = new LocalEmbeddingClient(http, Settings());
        var error = await Should.ThrowAsync<CustomException>(() =>
            client.EmbedQueryAsync("annual leave", TestContext.Current.CancellationToken));
        error.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        error.MessageKey.ShouldBe("The local embedding service returned an oversized response.");
        stream.BytesRead.ShouldBe(knownLength ? 0 : Limit + 1);
        handler.PostCount.ShouldBe(vector ? 2 : 1);
    }

    [Fact]
    public async Task Model_listing_at_exact_byte_limit_is_valid()
    {
        byte[] payload = Encoding.UTF8.GetBytes("""{"data":[{"id":"ghayl-embed"}]}""".PadRight(Limit, ' '));
        payload.Length.ShouldBe(Limit);
        using var stream = new CountingStream(payload);
        using var handler = new ProviderHandler(stream);
        using var http = new HttpClient(handler);
        var client = new LocalEmbeddingClient(http, Settings());
        (await client.IsAvailableAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();
        stream.BytesRead.ShouldBe(Limit);
    }

    [Fact]
    public async Task Broken_status_body_reports_unavailable()
    {
        using var stream = new CountingStream([], failReads: true);
        using var handler = new ProviderHandler(stream);
        using var http = new HttpClient(handler);
        var client = new LocalEmbeddingClient(http, Settings());
        (await client.IsAvailableAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Broken_provider_body_is_localized_without_exposing_transport_details(bool vector)
    {
        using var stream = new CountingStream([], failReads: true);
        using var handler = new ProviderHandler(stream, vectorOnly: vector);
        using var http = new HttpClient(handler);
        var client = new LocalEmbeddingClient(http, Settings());
        var error = await Should.ThrowAsync<CustomException>(() =>
            client.EmbedQueryAsync("annual leave", TestContext.Current.CancellationToken));
        error.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        error.Message.ShouldNotContain("PRIVATE");
        handler.PostCount.ShouldBe(vector ? 2 : 1);
    }

    [Fact]
    public async Task Non_success_model_listing_is_not_read()
    {
        using var stream = new CountingStream(new byte[Limit + 8192]);
        using var handler = new ProviderHandler(stream, status: HttpStatusCode.ServiceUnavailable);
        using var http = new HttpClient(handler);
        var client = new LocalEmbeddingClient(http, Settings());
        (await client.IsAvailableAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();
        stream.BytesRead.ShouldBe(0);
    }

    [Fact]
    public async Task Caller_cancellation_is_not_reported_as_provider_unavailability()
    {
        using var stream = new CountingStream([], waitForCancellation: true);
        using var handler = new ProviderHandler(stream);
        using var http = new HttpClient(handler);
        var client = new LocalEmbeddingClient(http, Settings());
        var ct = TestContext.Current.CancellationToken;
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var pending = client.IsAvailableAsync(cancel.Token);
        try
        {
            await stream.Entered.Task.WaitAsync(TimeSpan.FromSeconds(2), ct);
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

    private static IOptions<KnowledgeOptions> Settings() => Options.Create(new KnowledgeOptions
    {
        Embedding = new EmbeddingOptions { Dimensions = 2 },
    });

    private sealed class ProviderHandler(CountingStream stream, long? advertisedLength = null,
        bool vectorOnly = false, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public int PostCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (request.Method == HttpMethod.Post) PostCount++;
            if (vectorOnly && request.RequestUri!.AbsolutePath == "/tokenize")
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"tokens":[0,10,20,2]}""", Encoding.UTF8, "application/json"),
                });
            var response = new HttpResponseMessage(status) { Content = new StreamContent(stream) };
            response.Content.Headers.ContentLength = advertisedLength;
            return Task.FromResult(response);
        }
    }

    private sealed class CountingStream(byte[] bytes, bool failReads = false, bool waitForCancellation = false)
        : MemoryStream(bytes)
    {
        public int BytesRead { get; private set; }
        public TaskCompletionSource<bool> Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override bool CanSeek => false;

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Entered.TrySetResult(true);
            if (waitForCancellation) return new ValueTask<int>(WaitAsync(cancellationToken));
            if (failReads) return ValueTask.FromException<int>(new IOException("PRIVATE provider transport detail"));
            int read = base.Read(buffer.Span);
            BytesRead += read;
            return ValueTask.FromResult(read);
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        private static async Task<int> WaitAsync(CancellationToken ct)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, ct).ConfigureAwait(false);
            return 0;
        }
    }
}
