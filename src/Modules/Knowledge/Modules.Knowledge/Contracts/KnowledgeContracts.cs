namespace GhaylAI.Modules.Knowledge.Contracts;

public sealed record CollectionRequest(string Name, string? Description = null, string Visibility = "private",
    Guid[]? AllowedUserIds = null, int? Revision = null);

public sealed record CollectionDto(Guid Id, string Name, string Description, string Visibility, Guid OwnerId,
    IReadOnlyList<Guid> AllowedUserIds, bool CanManage, int DocumentCount, int Revision);

public sealed record TextDocumentRequest(string Title, string Text, Guid? DocumentId = null, int? ExpectedVersion = null);

public sealed record ConversationDto(Guid Id, string Title, Guid? CollectionId, DateTimeOffset UpdatedOnUtc);

public sealed record KnowledgeStatusDto(string RetrievalMode, string GenerationProvider, string Model,
    bool ModelAvailable, IReadOnlyList<string> SupportedFormats, long MaxUploadBytes, IReadOnlyList<string> Limitations,
    string? EmbeddingModel = null, bool? EmbeddingAvailable = null, OcrCapabilityDto? Ocr = null);

public sealed record OcrCapabilityDto(bool Enabled, bool ImagesAvailable, bool ScannedPdfAvailable,
    IReadOnlyList<string> Languages, string? Reason);

