using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace GhaylAI.Modules.Knowledge.Services;

public interface IKnowledgeEmbeddingClient
{
    string CacheIdentity { get; }
    Task<float[]> EmbedQueryAsync(string query, CancellationToken cancellationToken);
    Task<IReadOnlyList<float[]>> EmbedPassageAsync(string passage, CancellationToken cancellationToken);
    Task<bool> IsAvailableAsync(CancellationToken cancellationToken);
}

/// <summary>Local multilingual E5 adapter for llama.cpp. Full passages are covered by overlapping token windows.</summary>
public sealed class LocalEmbeddingClient(HttpClient http, IOptions<KnowledgeOptions> options) : IKnowledgeEmbeddingClient
{
    private const int MaximumResponseBytes = 1024 * 1024;
    private const int MaximumPassageWindows = 16;
    private int[]? _passagePrefix;

    public string CacheIdentity
    {
        get
        {
            var settings = GetSettings();
            return string.Create(CultureInfo.InvariantCulture,
                $"e5-windows-v1:{settings.Endpoint}:{settings.Model}:{settings.Dimensions}:{settings.MaxInputTokens}");
        }
    }

    public async Task<float[]> EmbedQueryAsync(string query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var settings = GetSettings();
        var tokens = await TokenizeAsync("query: " + query, cancellationToken).ConfigureAwait(false);
        if (tokens.Length > settings.MaxInputTokens)
            throw KnowledgeValidation.Invalid("The question exceeds the embedding token limit. Use a shorter, focused question.");
        return await EmbedTokensAsync(tokens, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<float[]>> EmbedPassageAsync(string passage, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(passage);
        var settings = GetSettings();
        var tokens = await TokenizeAsync("passage: " + passage, cancellationToken).ConfigureAwait(false);
        if (tokens.Length <= settings.MaxInputTokens)
            return [await EmbedTokensAsync(tokens, cancellationToken).ConfigureAwait(false)];
        if (_passagePrefix is null)
        {
            var prefix = await TokenizeAsync("passage: ", cancellationToken).ConfigureAwait(false);
            _passagePrefix = prefix[..^1];
        }
        var windows = SplitTokens(tokens, _passagePrefix, settings.MaxInputTokens);
        var result = new List<float[]>(windows.Count);
        foreach (var window in windows)
            result.Add(await EmbedTokensAsync(window, cancellationToken).ConfigureAwait(false));
        return result;
    }

    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken)
    {
        _ = GetSettings();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));
        using var request = CreateRequest(HttpMethod.Get, "models");
        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return false;
            using var payload = await ReadJsonAsync(response, timeout.Token).ConfigureAwait(false);
            return payload.RootElement.ValueKind == JsonValueKind.Object &&
                payload.RootElement.TryGetProperty("data", out var models) && models.ValueKind == JsonValueKind.Array &&
                models.EnumerateArray().Any(model => model.ValueKind == JsonValueKind.Object &&
                    model.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String &&
                    string.Equals(id.GetString(), options.Value.Embedding.Model, StringComparison.Ordinal));
        }
        catch (HttpRequestException) { return false; }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { return false; }
        catch (JsonException) { return false; }
    }

    private async Task<int[]> TokenizeAsync(string text, CancellationToken ct)
    {
        using var payload = await PostAsync("tokenize", new { content = text, add_special = true, parse_special = false }, ct).ConfigureAwait(false);
        if (payload.RootElement.ValueKind != JsonValueKind.Object ||
            !payload.RootElement.TryGetProperty("tokens", out var tokens) || tokens.ValueKind != JsonValueKind.Array ||
            tokens.GetArrayLength() is < 2 or > 8192)
            throw KnowledgeValidation.Unavailable("The local embedding tokenizer returned an invalid response.");
        var result = new int[tokens.GetArrayLength()];
        int index = 0;
        foreach (var token in tokens.EnumerateArray())
        {
            if (token.ValueKind != JsonValueKind.Number || !token.TryGetInt32(out int value) || value < 0)
                throw KnowledgeValidation.Unavailable("The local embedding tokenizer returned invalid tokens.");
            result[index++] = value;
        }
        return result;
    }

    private async Task<float[]> EmbedTokensAsync(int[] tokens, CancellationToken ct)
    {
        var settings = GetSettings();
        using var payload = await PostAsync("embeddings", new { model = settings.Model, input = tokens, encoding_format = "float" }, ct).ConfigureAwait(false);
        if (payload.RootElement.ValueKind != JsonValueKind.Object ||
            !payload.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array || data.GetArrayLength() != 1 ||
            data[0].ValueKind != JsonValueKind.Object || !data[0].TryGetProperty("embedding", out var vector) ||
            vector.ValueKind != JsonValueKind.Array || vector.GetArrayLength() != settings.Dimensions)
            throw KnowledgeValidation.Unavailable("The local embedding service returned unexpected vector dimensions.");
        var result = new float[settings.Dimensions];
        int index = 0;
        double norm = 0;
        foreach (var item in vector.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Number || !item.TryGetSingle(out float value) || !float.IsFinite(value))
                throw KnowledgeValidation.Unavailable("The local embedding service returned invalid vector values.");
            result[index++] = value;
            norm += (double)value * value;
        }
        if (norm == 0) throw KnowledgeValidation.Unavailable("The local embedding service returned an empty vector.");
        return result;
    }

    internal static IReadOnlyList<int[]> SplitTokens(int[] tokens, int[] prefix, int maximum)
    {
        if (tokens.Length <= maximum) return [tokens];
        if (prefix.Length < 1 || prefix.Length + 2 >= maximum || !tokens.AsSpan(0, prefix.Length).SequenceEqual(prefix))
            throw KnowledgeValidation.Unavailable("The local embedding tokenizer does not support the configured E5 prefix.");
        int payloadSize = maximum - prefix.Length - 1;
        int overlap = Math.Min(64, payloadSize / 4);
        int end = tokens.Length - 1;
        var result = new List<int[]>();
        for (int start = prefix.Length; start < end; start += payloadSize - overlap)
        {
            int count = Math.Min(payloadSize, end - start);
            var window = new int[prefix.Length + count + 1];
            prefix.CopyTo(window, 0);
            Array.Copy(tokens, start, window, prefix.Length, count);
            window[^1] = tokens[^1];
            result.Add(window);
            if (result.Count > MaximumPassageWindows)
                throw KnowledgeValidation.Invalid("A document chunk exceeds the local embedding window limit.");
            if (start + count == end) break;
        }
        return result;
    }

    private async Task<JsonDocument> PostAsync(string path, object body, CancellationToken ct)
    {
        var settings = GetSettings();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(settings.TimeoutSeconds));
        using var request = CreateRequest(HttpMethod.Post, path);
        request.Content = JsonContent.Create(body);
        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw KnowledgeValidation.Unavailable("The local embedding service could not complete this request. Select lexical search or restore the embedding service.");
            return await ReadJsonAsync(response, timeout.Token).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            throw KnowledgeValidation.Unavailable("The local embedding service is unavailable. Select lexical search or start the configured embedding service.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw KnowledgeValidation.Unavailable("The local embedding service timed out. Select lexical search or retry.");
        }
        catch (JsonException)
        {
            throw KnowledgeValidation.Unavailable("The local embedding service returned an invalid response.");
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Maintainability", "S1075:URIs should not be hardcoded",
        Justification = "These are fixed llama.cpp HTTP protocol routes resolved against the administrator-configured base URI, not filesystem paths or hardcoded hosts.")]
    private HttpRequestMessage CreateRequest(HttpMethod method, string path)
    {
        var settings = GetSettings();
        var address = new Uri(settings.Endpoint.AbsoluteUri.TrimEnd('/') + "/", UriKind.Absolute);
        var endpoint = new Uri(address, path == "tokenize" ? "../tokenize" : path);
        var request = new HttpRequestMessage(method, endpoint);
        if (!string.IsNullOrWhiteSpace(settings.ApiKey)) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey);
        return request;
    }

    private EmbeddingOptions GetSettings()
    {
        var settings = options.Value.Embedding;
        if (string.IsNullOrWhiteSpace(settings.Model) || !settings.Endpoint.IsAbsoluteUri ||
            settings.Endpoint.Scheme is not ("http" or "https") || !string.IsNullOrEmpty(settings.Endpoint.UserInfo) ||
            !string.IsNullOrEmpty(settings.Endpoint.Query) || !string.IsNullOrEmpty(settings.Endpoint.Fragment) ||
            !settings.Endpoint.AbsolutePath.TrimEnd('/').EndsWith("/v1", StringComparison.Ordinal) ||
            (!settings.AllowRemoteEndpoint && !settings.Endpoint.IsLoopback) || settings.Dimensions is < 1 or > 4096 ||
            settings.MaxInputTokens is < 64 or > 512 || settings.TimeoutSeconds is < 1 or > 120)
            throw KnowledgeValidation.Unavailable("The local embedding configuration is invalid. Remote endpoints require explicit administrator configuration.");
        return settings;
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response, CancellationToken ct)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        byte[] bytes = new byte[8192];
        int read;
        while ((read = await stream.ReadAsync(bytes, ct).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > MaximumResponseBytes)
                throw KnowledgeValidation.Unavailable("The local embedding service returned an oversized response.");
            await buffer.WriteAsync(bytes.AsMemory(0, read), ct).ConfigureAwait(false);
        }
        return JsonDocument.Parse(buffer.ToArray());
    }
}
