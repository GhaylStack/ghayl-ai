using GhaylAI.Modules.Knowledge.Contracts;

namespace GhaylAI.Modules.Knowledge;

public sealed class KnowledgeOptions : IKnowledgeUploadLimit
{
    public long MaxUploadBytes { get; set; } = 8 * 1024 * 1024;
    public int MaxExtractedCharacters { get; set; } = 500_000;
    public int MaxDocumentPages { get; set; } = 100;
    public GenerationOptions Generation { get; set; } = new();
    public RetrievalOptions Retrieval { get; set; } = new();
    public EmbeddingOptions Embedding { get; set; } = new();
    public EmbeddingOptions? IndexCandidateEmbedding { get; set; }
    public OcrOptions Ocr { get; set; } = new();
}

public sealed class OcrOptions
{
    public bool Enabled { get; set; }
    public string TesseractPath { get; set; } = "tesseract";
    public string PdfToPpmPath { get; set; } = "pdftoppm";
    public string? TessdataDirectory { get; set; }
    public string[] Languages { get; set; } = ["ara", "eng"];
    public int MaxPages { get; set; } = 20;
    public int Dpi { get; set; } = 200;
    public int MaxImageDimension { get; set; } = 6000;
    public long MaxImagePixels { get; set; } = 16_000_000;
    public long MaxRasterBytes { get; set; } = 32 * 1024 * 1024;
    public int TimeoutSeconds { get; set; } = 120;
    public int PageTimeoutSeconds { get; set; } = 30;
    public int MaxConcurrentJobs { get; set; } = 1;
}

public sealed class RetrievalOptions
{
    public string Mode { get; set; } = "lexical";
    public int MaxSemanticCandidates { get; set; } = 2000;
    public int SemanticTimeoutSeconds { get; set; } = 180;
    public double MinimumSemanticScore { get; set; } = 0.72;
}

public sealed class EmbeddingOptions
{
    public Uri Endpoint { get; set; } = new("http://127.0.0.1:8100/v1");
    public string Model { get; set; } = "ghayl-embed";
    public string? ModelArtifactSha256 { get; set; }
    public string Profile { get; set; } = "E5";
    public string QueryInstruction { get; set; } = "Given a web search query, retrieve relevant passages that answer the query";
    public int Dimensions { get; set; } = 384;
    public int MaxInputTokens { get; set; } = 512;
    public int TimeoutSeconds { get; set; } = 30;
    public bool AllowRemoteEndpoint { get; set; }
    public string? ApiKey { get; set; }
}

public sealed class GenerationOptions
{
    public string Provider { get; set; } = "OpenAICompatible";
    public Uri Endpoint { get; set; } = new("http://127.0.0.1:8099/v1");
    public string Model { get; set; } = "ghayl-local";
    public string? ApiKey { get; set; }
    public int TimeoutSeconds { get; set; } = 120;
    public int MaxOutputTokens { get; set; } = 1200;
    public int MaxConcurrentRequests { get; set; } = 1;
    public bool AllowRemoteEndpoint { get; set; }
}

