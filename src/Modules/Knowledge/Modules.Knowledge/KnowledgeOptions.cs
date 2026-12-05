namespace GhaylAI.Modules.Knowledge;

public sealed class KnowledgeOptions
{
    public long MaxUploadBytes { get; set; } = 8 * 1024 * 1024;
    public int MaxExtractedCharacters { get; set; } = 500_000;
    public int MaxDocumentPages { get; set; } = 100;
    public GenerationOptions Generation { get; set; } = new();
}

public sealed class GenerationOptions
{
    public string Provider { get; set; } = "OpenAICompatible";
    public Uri Endpoint { get; set; } = new("http://127.0.0.1:8099/v1");
    public string Model { get; set; } = "ghayl-local";
    public string? ApiKey { get; set; }
    public int TimeoutSeconds { get; set; } = 120;
    public int MaxOutputTokens { get; set; } = 1200;
    public bool AllowRemoteEndpoint { get; set; }
}
