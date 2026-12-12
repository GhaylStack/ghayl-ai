using System.Net;
using System.Text;
using System.Text.Json;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Knowledge;
using GhaylAI.Modules.Knowledge.Services;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace Knowledge.Tests;

public sealed class LocalEmbeddingClientTests
{
    [Theory]
    [InlineData("https://example.invalid/v1")]
    [InlineData("http://secret@127.0.0.1:8100/v1")]
    [InlineData("http://127.0.0.1:8100/v1?other=1")]
    [InlineData("http://127.0.0.1:8100/v1#fragment")]
    public async Task Unsafe_endpoint_configuration_sends_no_request(string endpoint)
    {
        using var handler = new EmbeddingHandler();
        using var http = new HttpClient(handler);
        var settings = Settings();
        settings.Value.Embedding.Endpoint = new Uri(endpoint);
        var client = new LocalEmbeddingClient(http, settings);
        await Should.ThrowAsync<CustomException>(() => client.EmbedQueryAsync("إجازة", CancellationToken.None));
        handler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Arabic_query_uses_E5_prefix_local_tokenizer_and_token_array_embeddings()
    {
        using var handler = new EmbeddingHandler();
        using var http = new HttpClient(handler);
        var client = new LocalEmbeddingClient(http, Settings());
        var vector = await client.EmbedQueryAsync("مدة الإجازة", CancellationToken.None);
        vector.ShouldBe(new float[] { 1, 0 });
        handler.Requests[0].Path.ShouldBe("/tokenize");
        using var tokenizer = JsonDocument.Parse(handler.Requests[0].Body);
        tokenizer.RootElement.GetProperty("content").GetString().ShouldBe("query: مدة الإجازة");
        tokenizer.RootElement.GetProperty("parse_special").GetBoolean().ShouldBeFalse();
        handler.Requests[1].Path.ShouldBe("/v1/embeddings");
        using var embedding = JsonDocument.Parse(handler.Requests[1].Body);
        embedding.RootElement.GetProperty("input").EnumerateArray().Select(item => item.GetInt32()).ShouldBe([0, 10, 20, 2]);
    }

    [Fact]
    public void Token_windows_preserve_prefix_terminal_token_and_entire_passage()
    {
        int[] prefix = [0, 9, 10];
        int[] body = Enumerable.Range(1000, 1600).ToArray();
        int[] tokens = [.. prefix, .. body, 2];
        var windows = LocalEmbeddingClient.SplitTokens(tokens, prefix, 512);
        windows.Count.ShouldBeGreaterThan(1);
        foreach (var window in windows)
        {
            window.Length.ShouldBeLessThanOrEqualTo(512);
            window[..prefix.Length].ShouldBe(prefix);
            window[^1].ShouldBe(2);
        }
        windows.SelectMany(window => window[prefix.Length..^1]).Distinct().Order().ShouldBe(body);
        windows[^1].ShouldContain(body[^1]);
    }

    [Fact]
    public async Task Long_query_is_rejected_without_silently_losing_its_end()
    {
        using var handler = new EmbeddingHandler(tokenCount: 600);
        using var http = new HttpClient(handler);
        var client = new LocalEmbeddingClient(http, Settings());
        var exception = await Should.ThrowAsync<CustomException>(() => client.EmbedQueryAsync("question", CancellationToken.None));
        exception.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        handler.Requests.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("{\"data\":[{\"embedding\":[1]}]}")]
    [InlineData("{\"data\":[{\"embedding\":[0,0]}]}")]
    [InlineData("{\"data\":[{\"embedding\":[\"NaN\",1]}]}")]
    [InlineData("{\"data\":[]}")]
    public async Task Invalid_provider_vectors_fail_closed(string payload)
    {
        using var handler = new EmbeddingHandler(payload);
        using var http = new HttpClient(handler);
        var client = new LocalEmbeddingClient(http, Settings());
        var exception = await Should.ThrowAsync<CustomException>(() => client.EmbedQueryAsync("question", CancellationToken.None));
        exception.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
    }

    [Fact]
    public async Task Provider_error_body_is_not_exposed_to_caller()
    {
        using var handler = new EmbeddingHandler("PRIVATE PROVIDER DETAILS", status: HttpStatusCode.InternalServerError);
        using var http = new HttpClient(handler);
        var client = new LocalEmbeddingClient(http, Settings());
        var exception = await Should.ThrowAsync<CustomException>(() => client.EmbedQueryAsync("question", CancellationToken.None));
        exception.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        exception.Message.ShouldNotContain("PRIVATE");
    }

    private static IOptions<KnowledgeOptions> Settings() => Options.Create(new KnowledgeOptions
    {
        Embedding = new EmbeddingOptions { Dimensions = 2 },
    });

    private sealed class EmbeddingHandler(string? payload = null, int tokenCount = 4,
        HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public List<(string Path, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;
            Requests.Add((path, request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken)));
            int[] tokens = tokenCount == 4 ? [0, 10, 20, 2] : Enumerable.Range(0, tokenCount).ToArray();
            string body = path == "/tokenize"
                ? JsonSerializer.Serialize(new { tokens })
                : payload ?? "{\"data\":[{\"index\":0,\"embedding\":[1,0]}]}";
            return new HttpResponseMessage(path == "/tokenize" ? HttpStatusCode.OK : status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
        }
    }
}
