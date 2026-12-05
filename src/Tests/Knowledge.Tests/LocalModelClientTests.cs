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

public sealed class LocalModelClientTests
{
    private const string SupportedAnswer = """{"answer":"Supported [1]","citationNumbers":[1],"evidenceStatus":"supported"}""";

    [Fact]
    public async Task Remote_model_endpoint_is_disabled_unless_explicitly_configured()
    {
        using var handler = new FakeModelHandler();
        using var http = new HttpClient(handler);
        using var client = CreateClient(http, Options.Create(new KnowledgeOptions
        {
            Generation = new GenerationOptions { Endpoint = new Uri("https://example.invalid/v1") },
        }));
        await Should.ThrowAsync<CustomException>(() => client.GetResponseAsync([new(ChatRole.User, "test")]));
        handler.RequestCount.ShouldBe(0);
    }

    [Theory]
    [InlineData("OpenAICompatible", "http://127.0.0.1:8099/v1", "http://127.0.0.1:8099/v1/chat/completions")]
    [InlineData("Ollama", "http://127.0.0.1:11434", "http://127.0.0.1:11434/api/chat")]
    public async Task Providers_send_the_strict_answer_schema_to_the_configured_local_completion_path(
        string provider, string endpoint, string completionPath)
    {
        string payload = provider == "Ollama"
            ? JsonSerializer.Serialize(new { done = true, done_reason = "stop", message = new { role = "assistant", content = SupportedAnswer } })
            : OpenAiPayload();
        using var handler = new FakeModelHandler(payload);
        using var http = new HttpClient(handler);
        using var client = CreateClient(http, Options.Create(new KnowledgeOptions
        {
            Generation = new GenerationOptions { Provider = provider, Endpoint = new Uri(endpoint), MaxOutputTokens = 321 },
        }));
        var result = await client.GetResponseAsync([new(ChatRole.System, "Only evidence"), new(ChatRole.User, "Question")]);
        result.Text.ShouldBe(SupportedAnswer);
        handler.RequestUri.ShouldBe(new Uri(completionPath));
        handler.Authorization.ShouldBeNull();
        using var request = JsonDocument.Parse(handler.RequestBody);
        var body = request.RootElement;
        body.GetProperty("stream").GetBoolean().ShouldBeFalse();
        body.GetProperty("messages")[0].GetProperty("content").GetString().ShouldBe("Only evidence");
        body.GetProperty("messages")[1].GetProperty("content").GetString().ShouldBe("Question");
        JsonElement schema;
        if (provider == "Ollama")
        {
            schema = body.GetProperty("format");
            body.TryGetProperty("response_format", out _).ShouldBeFalse();
            body.GetProperty("options").GetProperty("temperature").GetInt32().ShouldBe(0);
            body.GetProperty("options").GetProperty("num_predict").GetInt32().ShouldBe(321);
        }
        else
        {
            var responseFormat = body.GetProperty("response_format");
            responseFormat.GetProperty("type").GetString().ShouldBe("json_schema");
            var contract = responseFormat.GetProperty("json_schema");
            contract.GetProperty("name").GetString().ShouldBe("ghayl_answer");
            contract.GetProperty("strict").GetBoolean().ShouldBeTrue();
            schema = contract.GetProperty("schema");
            body.TryGetProperty("format", out _).ShouldBeFalse();
            body.GetProperty("temperature").GetInt32().ShouldBe(0);
            body.GetProperty("max_tokens").GetInt32().ShouldBe(321);
        }
        schema.GetProperty("type").GetString().ShouldBe("object");
        schema.GetProperty("additionalProperties").GetBoolean().ShouldBeFalse();
        schema.GetProperty("required").EnumerateArray().Select(item => item.GetString())
            .ShouldBe(new[] { "answer", "citationNumbers", "evidenceStatus" }, ignoreOrder: true);
        var properties = schema.GetProperty("properties");
        properties.EnumerateObject().Select(property => property.Name)
            .ShouldBe(new[] { "answer", "citationNumbers", "evidenceStatus" }, ignoreOrder: true);
        properties.GetProperty("answer").GetProperty("type").GetString().ShouldBe("string");
        properties.GetProperty("citationNumbers").GetProperty("type").GetString().ShouldBe("array");
        properties.GetProperty("citationNumbers").GetProperty("items").GetProperty("type").GetString().ShouldBe("integer");
        properties.GetProperty("evidenceStatus").GetProperty("type").GetString().ShouldBe("string");
        properties.GetProperty("evidenceStatus").GetProperty("enum").EnumerateArray().Select(item => item.GetString())
            .ShouldBe(new[] { "supported", "insufficient" }, ignoreOrder: true);
    }

    [Theory]
    [InlineData("{\"choices\":[]}")]
    [InlineData("{\"choices\":[{\"finish_reason\":\"stop\",\"message\":{\"content\":{}}}]}")]
    [InlineData("{\"choices\":[null]}")]
    [InlineData("[]")]
    public async Task Malformed_provider_responses_fail_as_unavailable(string payload)
    {
        using var handler = new FakeModelHandler(payload);
        using var http = new HttpClient(handler);
        using var client = CreateClient(http, Options.Create(new KnowledgeOptions()));
        var exception = await Should.ThrowAsync<CustomException>(() => client.GetResponseAsync([new(ChatRole.User, "test")]));
        exception.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
    }

    [Theory]
    [InlineData("OpenAICompatible", "\"finish_reason\":\"stop\"")]
    [InlineData("Ollama", "\"done\":true,\"done_reason\":\"stop\"")]
    [InlineData("Ollama", "\"done\":true")]
    public async Task Complete_provider_envelopes_preserve_answer_content(string provider, string metadata)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        using var handler = new FakeModelHandler(PayloadWithCompletionMetadata(provider, metadata));
        using var http = new HttpClient(handler);
        using var client = CreateClient(http, Options.Create(new KnowledgeOptions
        {
            Generation = new GenerationOptions { Provider = provider },
        }));

        var response = await client.GetResponseAsync([new(ChatRole.User, "test")]);

        response.Text.ShouldBe(SupportedAnswer);
    }

    [Theory]
    [InlineData("OpenAICompatible", "")]
    [InlineData("OpenAICompatible", "\"finish_reason\":\"length\"")]
    [InlineData("OpenAICompatible", "\"finish_reason\":\"tool_calls\"")]
    [InlineData("OpenAICompatible", "\"finish_reason\":\"content_filter\"")]
    [InlineData("OpenAICompatible", "\"finish_reason\":\"STOP\"")]
    [InlineData("OpenAICompatible", "\"finish_reason\":\"\"")]
    [InlineData("OpenAICompatible", "\"finish_reason\":null")]
    [InlineData("OpenAICompatible", "\"finish_reason\":true")]
    [InlineData("OpenAICompatible", "\"finish_reason\":1")]
    [InlineData("OpenAICompatible", "\"finish_reason\":[]")]
    [InlineData("OpenAICompatible", "\"finish_reason\":{}")]
    [InlineData("OpenAICompatible", "\"finish_reason\":\"length\",\"finish_reason\":\"stop\"")]
    [InlineData("Ollama", "")]
    [InlineData("Ollama", "\"done_reason\":\"stop\"")]
    [InlineData("Ollama", "\"done\":false,\"done_reason\":\"stop\"")]
    [InlineData("Ollama", "\"done\":\"true\",\"done_reason\":\"stop\"")]
    [InlineData("Ollama", "\"done\":null,\"done_reason\":\"stop\"")]
    [InlineData("Ollama", "\"done\":1,\"done_reason\":\"stop\"")]
    [InlineData("Ollama", "\"done\":true,\"done_reason\":\"length\"")]
    [InlineData("Ollama", "\"done\":true,\"done_reason\":\"STOP\"")]
    [InlineData("Ollama", "\"done\":true,\"done_reason\":\"\"")]
    [InlineData("Ollama", "\"done\":true,\"done_reason\":null")]
    [InlineData("Ollama", "\"done\":true,\"done_reason\":true")]
    [InlineData("Ollama", "\"done\":true,\"done_reason\":[]")]
    [InlineData("Ollama", "\"done\":true,\"done_reason\":{}")]
    [InlineData("Ollama", "\"done\":false,\"done\":true")]
    [InlineData("Ollama", "\"done\":true,\"done_reason\":\"length\",\"done_reason\":\"stop\"")]
    public async Task Incomplete_or_malformed_completion_metadata_rejects_even_valid_answer_JSON(string provider, string metadata)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        // The content is already a complete, valid answer object. A truncated
        // transport must not be accepted merely because that JSON can be parsed.
        using var handler = new FakeModelHandler(PayloadWithCompletionMetadata(provider, metadata));
        using var http = new HttpClient(handler);
        using var client = CreateClient(http, Options.Create(new KnowledgeOptions
        {
            Generation = new GenerationOptions { Provider = provider },
        }));

        var exception = await Should.ThrowAsync<CustomException>(() => client.GetResponseAsync([new(ChatRole.User, "test")]));

        exception.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        exception.MessageKey.ShouldBe("The local model returned an invalid response.");
    }

    private static LocalModelChatClient CreateClient(HttpClient http, IOptions<KnowledgeOptions> options) =>
        new(http, options, new GenerationAdmission(options));

    private static string PayloadWithCompletionMetadata(string provider, string metadata)
    {
        string message = JsonSerializer.Serialize(new { role = "assistant", content = SupportedAnswer });
        string comma = metadata.Length == 0 ? string.Empty : ",";
        string envelope = $"{{{metadata}{comma}\"message\":{message}}}";
        return provider == "Ollama" ? envelope : $"{{\"choices\":[{envelope}]}}";
    }

    private static string OpenAiPayload() => JsonSerializer.Serialize(new
    {
        choices = new[] { new { finish_reason = "stop", message = new { role = "assistant", content = SupportedAnswer } } },
    });

    private sealed class FakeModelHandler(string? payload = null) : HttpMessageHandler
    {
        public int RequestCount { get; private set; }
        public Uri? RequestUri { get; private set; }
        public string RequestBody { get; private set; } = string.Empty;
        public string? Authorization { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestCount++;
            RequestUri = request.RequestUri;
            RequestBody = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            Authorization = request.Headers.Authorization?.ToString();
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(payload ?? OpenAiPayload(), Encoding.UTF8, "application/json"),
            };
        }
    }
}

