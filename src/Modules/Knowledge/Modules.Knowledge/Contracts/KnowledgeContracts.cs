namespace GhaylAI.Modules.Knowledge.Contracts;

public sealed record CollectionRequest(string Name, string? Description = null, string Visibility = "private",
    Guid[]? AllowedUserIds = null, int? Revision = null);

public sealed record CollectionDto(Guid Id, string Name, string Description, string Visibility, Guid OwnerId,
    IReadOnlyList<Guid> AllowedUserIds, bool CanManage, int DocumentCount, int Revision);

public sealed record TextDocumentRequest(string Title, string Text, Guid? DocumentId = null, int? ExpectedVersion = null);

public sealed record DocumentDto(Guid Id, Guid CollectionId, string Title, string FileName, string ContentType,
    int Version, string Status, int ChunkCount, DateTimeOffset CreatedOnUtc);

public sealed record SectionDto(Guid ChunkId, string Text, int? PageNumber, string Section, int Ordinal);

public sealed record DocumentDetailDto(Guid Id, Guid CollectionId, string Title, string FileName, string ContentType,
    int Version, string Status, int ChunkCount, DateTimeOffset CreatedOnUtc, IReadOnlyList<SectionDto> Sections);

public sealed record SearchRequest(string Query, Guid? CollectionId = null, int Limit = 5, string? Mode = null);

public sealed record CitationDto(int Number, Guid DocumentId, int DocumentVersion, string Title, string FileName,
    Guid ChunkId, int? PageNumber, string Section, string Quote, double Score, string SourceUrl);

public sealed record AskRequest(string Question, Guid? CollectionId = null, string Task = "answer",
    Guid? DocumentId = null, Guid? ConversationId = null, string Language = "ar", string? RetrievalMode = null,
    int? ExpectedDocumentVersion = null);

public sealed record AnswerDto(string Answer, bool Refused, string? Reason, IReadOnlyList<CitationDto> Citations,
    Guid ConversationId, string Model, string GenerationMode, string RetrievalMode = "lexical");

public sealed record ConversationDto(Guid Id, string Title, Guid? CollectionId, DateTimeOffset UpdatedOnUtc);

public sealed record ConversationMessageDto(Guid Id, string Question, string Answer, string Task,
    DateTimeOffset CreatedOnUtc, IReadOnlyList<CitationDto> Citations, bool AccessRevoked);

public sealed record ConversationDetailDto(Guid Id, string Title, Guid? CollectionId,
    IReadOnlyList<ConversationMessageDto> Messages);

public sealed record KnowledgeStatusDto(string RetrievalMode, string GenerationProvider, string Model,
    bool ModelAvailable, IReadOnlyList<string> SupportedFormats, long MaxUploadBytes, IReadOnlyList<string> Limitations,
    string? EmbeddingModel = null, bool? EmbeddingAvailable = null, OcrCapabilityDto? Ocr = null);

public sealed record OcrCapabilityDto(bool Enabled, bool ImagesAvailable, bool ScannedPdfAvailable,
    IReadOnlyList<string> Languages, string? Reason);

