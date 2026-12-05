using System.Net;
using System.Text;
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
    [Fact]
    public async Task Remote_model_endpoint_is_disabled_unless_explicitly_configured()
    {
        using var handler = new FakeModelHandler();
        using var http = new HttpClient(handler);
        using var client = new LocalModelChatClient(http, Options.Create(new KnowledgeOptions
        {
            Generation = new GenerationOptions { Endpoint = new Uri("https://example.invalid/v1") },
        }));
        await Should.ThrowAsync<CustomException>(() => client.GetResponseAsync([new(ChatRole.User, "test")]));
        handler.RequestCount.ShouldBe(0);
    }

    [Fact]
    public async Task OpenAI_compatible_adapter_calls_only_the_configured_local_completion_path()
    {
        using var handler = new FakeModelHandler();
        using var http = new HttpClient(handler);
        using var client = new LocalModelChatClient(http, Options.Create(new KnowledgeOptions()));
        var result = await client.GetResponseAsync([new(ChatRole.System, "Only evidence"), new(ChatRole.User, "Question")]);
        result.Text.ShouldBe("{\"answer\":\"Supported [1]\",\"citationNumbers\":[1],\"insufficientEvidence\":false}");
        handler.RequestUri.ShouldBe(new Uri("http://127.0.0.1:8099/v1/chat/completions"));
        handler.RequestBody.ShouldContain("\"stream\":false");
        handler.RequestBody.ShouldContain("json_object");
        handler.Authorization.ShouldBeNull();
    }

    [Theory]
    [InlineData("{\"choices\":[]}")]
    [InlineData("{\"choices\":[{\"message\":{\"content\":{}}}]}")]
    [InlineData("[]")]
    public async Task Malformed_provider_responses_fail_as_unavailable(string payload)
    {
        using var handler = new FakeModelHandler(payload);
        using var http = new HttpClient(handler);
        using var client = new LocalModelChatClient(http, Options.Create(new KnowledgeOptions()));
        var exception = await Should.ThrowAsync<CustomException>(() => client.GetResponseAsync([new(ChatRole.User, "test")]));
        exception.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
    }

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
                Content = new StringContent(payload ?? "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"{\\\"answer\\\":\\\"Supported [1]\\\",\\\"citationNumbers\\\":[1],\\\"insufficientEvidence\\\":false}\"}}]}", Encoding.UTF8, "application/json"),
            };
        }
    }
}
