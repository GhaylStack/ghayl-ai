using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace GhaylAI.Modules.Knowledge.Services;

/// <summary>Uses the institution's explicitly configured model server through the standard .NET chat abstraction.</summary>
public sealed class LocalModelChatClient(HttpClient http, IOptions<KnowledgeOptions> options, GenerationAdmission admission) : IChatClient
{
    // Independent of provider token limits: never buffer an unbounded HTTP body.
    internal const int MaxProviderResponseBytes = 1024 * 1024;

    private static readonly object AnswerSchema = new
    {
        type = "object",
        properties = new
        {
            citationNumbers = new { type = "array", items = new { type = "integer" } },
            answer = new { type = "string" },
            evidenceStatus = new { type = "string", @enum = new[] { "supported", "insufficient" } },
        },
        required = new[] { "citationNumbers", "answer", "evidenceStatus" },
        additionalProperties = false,
    };

    public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(messages);
        var settings = GetSettings();
        admission.Enter(cancellationToken);
        try
        {
            return await CompleteAsync(messages, settings, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            admission.Exit();
        }
    }

    private async Task<ChatResponse> CompleteAsync(IEnumerable<ChatMessage> messages, GenerationOptions settings,
        CancellationToken cancellationToken)
    {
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
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) throw KnowledgeValidation.Unavailable("The local model could not complete this request.");
            using var payload = await ReadBoundedJsonAsync(response.Content, timeout.Token).ConfigureAwait(false);
            if (payload is null || !IsCompleteResponse(payload.RootElement, settings.Provider))
                throw KnowledgeValidation.Unavailable("The local model returned an invalid response.");
            string? text = ReadContent(payload.RootElement, settings.Provider);
            if (string.IsNullOrWhiteSpace(text)) throw KnowledgeValidation.Unavailable("The local model returned an empty response.");
            return new ChatResponse(new ChatMessage(ChatRole.Assistant, text)) { ModelId = settings.Model };
        }
        catch (HttpRequestException)
        {
            throw KnowledgeValidation.Unavailable("The local model is unavailable. Start the configured model service; document search remains available.");
        }
        catch (IOException)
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
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return false;
            using var payload = await ReadBoundedJsonAsync(response.Content, timeout.Token).ConfigureAwait(false);
            string key = settings.Provider == "Ollama" ? "models" : "data";
            string name = settings.Provider == "Ollama" ? "name" : "id";
            return payload is not null && payload.RootElement.ValueKind == JsonValueKind.Object &&
                payload.RootElement.TryGetProperty(key, out var models) && models.ValueKind == JsonValueKind.Array && models.EnumerateArray().Any(m =>
                    m.ValueKind == JsonValueKind.Object && m.TryGetProperty(name, out var id) && id.ValueKind == JsonValueKind.String &&
                    string.Equals(id.GetString(), settings.Model, StringComparison.Ordinal));
        }
        catch (HttpRequestException) { return false; }
        catch (IOException) { return false; }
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

    private static async Task<JsonDocument?> ReadBoundedJsonAsync(HttpContent content, CancellationToken ct)
    {
        // Content-Length is only an early rejection hint. The actual stream is
        // still bounded, including responses without a length header.
        if (content.Headers.ContentLength is > MaxProviderResponseBytes) return null;
        await using var stream = await content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var body = new MemoryStream();
        byte[] buffer = new byte[8192];
        while (true)
        {
            int remaining = MaxProviderResponseBytes - (int)body.Length;
            int read = await stream.ReadAsync(buffer.AsMemory(0, Math.Min(buffer.Length, remaining + 1)), ct)
                .ConfigureAwait(false);
            if (read == 0) break;
            if (read > remaining) return null;
            await body.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
        }

        // The standard local provider protocol uses UTF-8 JSON. Keep the
        // complete bounded body for parsing and existing completion validation.
        return JsonDocument.Parse(body.ToArray());
    }

    private static bool IsCompleteResponse(JsonElement root, string provider)
    {
        if (root.ValueKind != JsonValueKind.Object) return false;
        if (provider == "Ollama")
        {
            if (!root.TryGetProperty("done", out var done) || done.ValueKind != JsonValueKind.True ||
                root.EnumerateObject().Count(property => property.NameEquals("done")) != 1) return false;
            // Ollama's documented older non-streaming envelope has done=true without done_reason:
            // https://github.com/ollama/ollama/blob/main/docs/api.md#chat-request-no-streaming
            return HasStopReason(root, "done_reason", required: false);
        }
        if (!root.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0)
            return false;
        return choices[0].ValueKind == JsonValueKind.Object && HasStopReason(choices[0], "finish_reason", required: true);
    }

    private static bool HasStopReason(JsonElement response, string propertyName, bool required)
    {
        int count = 0;
        foreach (var property in response.EnumerateObject())
        {
            if (!property.NameEquals(propertyName)) continue;
            count++;
            if (count > 1 || property.Value.ValueKind != JsonValueKind.String || !property.Value.ValueEquals("stop")) return false;
        }
        return !required || count == 1;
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

