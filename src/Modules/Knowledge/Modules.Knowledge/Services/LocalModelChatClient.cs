using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace GhaylAI.Modules.Knowledge.Services;

/// <summary>Uses the institution's explicitly configured model server through the standard .NET chat abstraction.</summary>
public sealed class LocalModelChatClient(HttpClient http, IOptions<KnowledgeOptions> options) : IChatClient
{
    private static readonly object AnswerSchema = new
    {
        type = "object",
        properties = new
        {
            answer = new { type = "string" },
            citationNumbers = new { type = "array", items = new { type = "integer" } },
            evidenceStatus = new { type = "string", @enum = new[] { "supported", "insufficient" } },
        },
        required = new[] { "answer", "citationNumbers", "evidenceStatus" },
        additionalProperties = false,
    };

    public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(messages);
        var settings = GetSettings();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(settings.TimeoutSeconds, 5, 600)));
        object body = settings.Provider == "Ollama"
            ? new
            {
                model = settings.Model, messages = messages.Select(m => new { role = m.Role.Value, content = m.Text }).ToArray(),
                stream = false, format = AnswerSchema, options = new { temperature = 0, num_predict = settings.MaxOutputTokens },
            }
            : new
            {
                model = settings.Model, messages = messages.Select(m => new { role = m.Role.Value, content = m.Text }).ToArray(),
                stream = false, temperature = 0, max_tokens = settings.MaxOutputTokens,
                response_format = new
                {
                    type = "json_schema",
                    json_schema = new { name = "ghayl_answer", strict = true, schema = AnswerSchema },
                },
            };
        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint(settings.Provider == "Ollama" ? "api/chat" : "chat/completions"))
        {
            Content = JsonContent.Create(body),
        };
        if (!string.IsNullOrWhiteSpace(settings.ApiKey)) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey);
        try
        {
            using var response = await http.SendAsync(request, timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) throw KnowledgeValidation.Unavailable("The local model could not complete this request.");
            using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false));
            string? text = ReadContent(payload.RootElement, settings.Provider);
            if (string.IsNullOrWhiteSpace(text)) throw KnowledgeValidation.Unavailable("The local model returned an empty response.");
            return new ChatResponse(new ChatMessage(ChatRole.Assistant, text)) { ModelId = settings.Model };
        }
        catch (HttpRequestException)
        {
            throw KnowledgeValidation.Unavailable("The local model is unavailable. Start the configured model service; document search remains available.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw KnowledgeValidation.Unavailable("The local model timed out. Document search remains available.");
        }
        catch (JsonException)
        {
            throw KnowledgeValidation.Unavailable("The local model returned an invalid response.");
        }
    }

    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken)
    {
        var settings = GetSettings();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));
        using var request = new HttpRequestMessage(HttpMethod.Get, Endpoint(settings.Provider == "Ollama" ? "api/tags" : "models"));
        if (!string.IsNullOrWhiteSpace(settings.ApiKey)) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey);
        try
        {
            using var response = await http.SendAsync(request, timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return false;
            using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false));
            string key = settings.Provider == "Ollama" ? "models" : "data";
            string name = settings.Provider == "Ollama" ? "name" : "id";
            return payload.RootElement.ValueKind == JsonValueKind.Object &&
                payload.RootElement.TryGetProperty(key, out var models) && models.ValueKind == JsonValueKind.Array && models.EnumerateArray().Any(m =>
                    m.ValueKind == JsonValueKind.Object && m.TryGetProperty(name, out var id) && id.ValueKind == JsonValueKind.String &&
                    string.Equals(id.GetString(), settings.Model, StringComparison.Ordinal));
        }
        catch (HttpRequestException) { return false; }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { return false; }
        catch (JsonException) { return false; }
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
        ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("This local adapter uses complete responses so citations can be validated before delivery.");

    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        ArgumentNullException.ThrowIfNull(serviceType);
        return serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;
    }

    public void Dispose() => http.Dispose();

    private GenerationOptions GetSettings()
    {
        var settings = options.Value.Generation;
        if (settings.Provider is not ("Ollama" or "OpenAICompatible") || string.IsNullOrWhiteSpace(settings.Model) ||
            !settings.Endpoint.IsAbsoluteUri || settings.Endpoint.Scheme is not ("http" or "https") ||
            !string.IsNullOrEmpty(settings.Endpoint.UserInfo) || (!settings.AllowRemoteEndpoint && !settings.Endpoint.IsLoopback))
            throw KnowledgeValidation.Unavailable("The local model configuration is invalid. Remote endpoints require explicit administrator configuration.");
        return settings;
    }

    private static string? ReadContent(JsonElement root, string provider)
    {
        if (root.ValueKind != JsonValueKind.Object) return null;
        if (provider != "Ollama")
        {
            if (!root.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0) return null;
            root = choices[0];
        }
        return root.ValueKind == JsonValueKind.Object && root.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.Object &&
            message.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.String ? content.GetString() : null;
    }

    private Uri Endpoint(string path) => new(GetSettings().Endpoint.AbsoluteUri.TrimEnd('/') + "/" + path, UriKind.Absolute);
}

