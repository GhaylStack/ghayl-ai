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

public sealed class Qwen3EmbeddingClientTests
{
    private const int EndOfText = 151643;

    [Fact]
    public async Task Query_uses_English_instruction_and_terminal_EOS_then_normalizes_the_vector()
    {
        using var handler = new QwenHandler([100, 200, EndOfText]);
        using var http = new HttpClient(handler);
        var client = new LocalEmbeddingClient(http, Settings());

        var vector = await client.EmbedQueryAsync("مدة الإجازة", CancellationToken.None);

        handler.TokenizerInputs.ShouldHaveSingleItem();
        handler.TokenizerInputs[0].ShouldBe("Instruct: Given a web search query, retrieve relevant passages that answer the query\nQuery: مدة الإجازة");
        handler.AddSpecial.ShouldBeTrue();
        handler.ParseSpecial.ShouldBeFalse();
        handler.EmbeddingInputs.ShouldHaveSingleItem();
        handler.EmbeddingInputs[0].ShouldBe([100, 200, EndOfText]);
        vector.Length.ShouldBe(1024);
        vector[0].ShouldBe(0.6f);
        vector[1].ShouldBe(0.8f);
        Math.Sqrt(vector.Sum(value => (double)value * value)).ShouldBe(1, 0.000001);
    }

    [Fact]
    public async Task Passage_has_no_instruction_or_E5_prefix_and_every_window_retains_EOS()
    {
        int[] body = Enumerable.Range(1000, 180).ToArray();
        using var handler = new QwenHandler([.. body, EndOfText]);
        using var http = new HttpClient(handler);
        var settings = Settings();
        settings.Value.Embedding.MaxInputTokens = 64;
        var client = new LocalEmbeddingClient(http, settings);

        var vectors = await client.EmbedPassageAsync("العنوان\nنص المستند", CancellationToken.None);

        handler.TokenizerInputs.ShouldBe(["العنوان\nنص المستند"]);
        vectors.Count.ShouldBe(handler.EmbeddingInputs.Count);
        vectors.Count.ShouldBeGreaterThan(1);
        foreach (var window in handler.EmbeddingInputs)
        {
            window.Length.ShouldBeLessThanOrEqualTo(64);
            window[^1].ShouldBe(EndOfText);
            window.Count(value => value == EndOfText).ShouldBe(1);
        }
        handler.EmbeddingInputs.SelectMany(window => window[..^1]).Distinct().Order().ShouldBe(body);
        handler.EmbeddingInputs[^1][^2].ShouldBe(body[^1]);
    }

    [Theory]
    [InlineData(63, 64)]
    [InlineData(64, 64)]
    [InlineData(150, 64)]
    [InlineData(2047, 2048)]
    [InlineData(2048, 2048)]
    [InlineData(6500, 2048)]
    public void Windows_preserve_order_and_repeated_tokens_with_bounded_overlap(int count, int maximum)
    {
        // Repeated values prevent a set-only assertion from hiding lost tokens.
        int[] body = Enumerable.Range(0, count).Select(index => 1000 + index % 7).ToArray();
        var windows = LocalEmbeddingClient.SplitQwenTokens([.. body, EndOfText], maximum);
        int payloadSize = maximum - 1;
        int overlap = Math.Min(64, payloadSize / 4);
        var rebuilt = new List<int>();
        for (int index = 0; index < windows.Count; index++)
        {
            var window = windows[index];
            window.Length.ShouldBeLessThanOrEqualTo(maximum);
            window[^1].ShouldBe(EndOfText);
            int skip = index == 0 ? 0 : overlap;
            rebuilt.AddRange(window[skip..^1]);
            if (index > 0)
                windows[index - 1][^(overlap + 1)..^1].ShouldBe(window[..overlap]);
        }
        rebuilt.ShouldBe(body);
    }

    [Theory]
    [InlineData(2048, false)]
    [InlineData(2049, true)]
    public async Task Query_limit_includes_instruction_and_EOS_without_silent_truncation(int count, bool rejected)
    {
        int[] tokens = [.. Enumerable.Range(1000, count - 1), EndOfText];
        using var handler = new QwenHandler(tokens);
        using var http = new HttpClient(handler);
        var client = new LocalEmbeddingClient(http, Settings());

        if (rejected)
        {
            var exception = await Should.ThrowAsync<CustomException>(() => client.EmbedQueryAsync("question", CancellationToken.None));
            exception.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            handler.EmbeddingInputs.ShouldBeEmpty();
        }
        else
        {
            _ = await client.EmbedQueryAsync("question", CancellationToken.None);
            handler.EmbeddingInputs.ShouldHaveSingleItem();
            handler.EmbeddingInputs[0].ShouldBe(tokens);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Missing_or_interior_EOS_fails_before_embedding(bool interior)
    {
        int[] tokens = interior ? [EndOfText, 100, EndOfText] : [100, 200, 2];
        using var handler = new QwenHandler(tokens);
        using var http = new HttpClient(handler);
        var client = new LocalEmbeddingClient(http, Settings());

        var exception = await Should.ThrowAsync<CustomException>(() => client.EmbedPassageAsync("document", CancellationToken.None));

        exception.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        handler.EmbeddingInputs.ShouldBeEmpty();
    }

    [Fact]
    public async Task Too_many_windows_reject_the_whole_passage_before_any_vector_is_requested()
    {
        using var handler = new QwenHandler([.. Enumerable.Range(1000, 2000), EndOfText]);
        using var http = new HttpClient(handler);
        var settings = Settings();
        settings.Value.Embedding.MaxInputTokens = 64;
        var client = new LocalEmbeddingClient(http, settings);

        var exception = await Should.ThrowAsync<CustomException>(() => client.EmbedPassageAsync("document", CancellationToken.None));

        exception.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        handler.EmbeddingInputs.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("other", 1024, 2048, "instruction")]
    [InlineData("Qwen3", 768, 2048, "instruction")]
    [InlineData("Qwen3", 1024, 2049, "instruction")]
    [InlineData("Qwen3", 1024, 63, "instruction")]
    [InlineData("Qwen3", 1024, 2048, "")]
    [InlineData("Qwen3", 1024, 2048, "instruction\nQuery: other")]
    [InlineData("E5", 768, 513, "instruction")]
    public async Task Invalid_profile_configuration_makes_no_network_request(string profile, int dimensions, int maximum, string instruction)
    {
        using var handler = new QwenHandler([100, EndOfText]);
        using var http = new HttpClient(handler);
        var settings = Settings();
        settings.Value.Embedding.Profile = profile;
        settings.Value.Embedding.Dimensions = dimensions;
        settings.Value.Embedding.MaxInputTokens = maximum;
        settings.Value.Embedding.QueryInstruction = instruction;
        var client = new LocalEmbeddingClient(http, settings);

        var exception = await Should.ThrowAsync<CustomException>(() => client.EmbedQueryAsync("question", CancellationToken.None));

        exception.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        handler.TokenizerInputs.ShouldBeEmpty();
        handler.EmbeddingInputs.ShouldBeEmpty();
    }

    [Fact]
    public void Cache_identity_separates_profile_instruction_dimensions_token_limit_model_and_endpoint()
    {
        using var http = new HttpClient();
        var settings = Settings();
        settings.Value.Embedding.MaxInputTokens = 512;
        var client = new LocalEmbeddingClient(http, settings);
        string initial = client.CacheIdentity;
        client.CacheIdentity.ShouldBe(initial);
        settings.Value.Embedding.QueryInstruction = "Retrieve relevant passages from the local documents";
        client.CacheIdentity.ShouldNotBe(initial);
        settings.Value.Embedding.QueryInstruction = new EmbeddingOptions().QueryInstruction;
        settings.Value.Embedding.MaxInputTokens = 1024;
        client.CacheIdentity.ShouldNotBe(initial);
        settings.Value.Embedding.MaxInputTokens = 512;
        settings.Value.Embedding.Model = "another-local-model";
        client.CacheIdentity.ShouldNotBe(initial);
        settings.Value.Embedding.Model = "ghayl-embed";
        settings.Value.Embedding.Endpoint = new Uri("http://127.0.0.1:8101/v1");
        client.CacheIdentity.ShouldNotBe(initial);
        settings.Value.Embedding.Endpoint = new Uri("http://127.0.0.1:8100/v1");
        settings.Value.Embedding.Profile = "E5";
        string e5 = client.CacheIdentity;
        e5.ShouldNotBe(initial);
        settings.Value.Embedding.Dimensions = 768;
        client.CacheIdentity.ShouldNotBe(e5);
    }

    private static IOptions<KnowledgeOptions> Settings() => Options.Create(new KnowledgeOptions
    {
        Embedding = new EmbeddingOptions { Profile = "Qwen3", Dimensions = 1024, MaxInputTokens = 2048 },
    });

    private sealed class QwenHandler(int[] tokens) : HttpMessageHandler
    {
        public List<string> TokenizerInputs { get; } = [];
        public List<int[]> EmbeddingInputs { get; } = [];
        public bool AddSpecial { get; private set; }
        public bool ParseSpecial { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            string payload;
            if (request.RequestUri!.AbsolutePath == "/tokenize")
            {
                TokenizerInputs.Add(body.RootElement.GetProperty("content").GetString()!);
                AddSpecial = body.RootElement.GetProperty("add_special").GetBoolean();
                ParseSpecial = body.RootElement.GetProperty("parse_special").GetBoolean();
                payload = JsonSerializer.Serialize(new { tokens });
            }
            else
            {
                request.RequestUri.AbsolutePath.ShouldBe("/v1/embeddings");
                EmbeddingInputs.Add(body.RootElement.GetProperty("input").EnumerateArray().Select(item => item.GetInt32()).ToArray());
                var vector = new float[1024];
                vector[0] = 3;
                vector[1] = 4;
                payload = JsonSerializer.Serialize(new { data = new[] { new { index = 0, embedding = vector } } });
            }
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
        }
    }
}
