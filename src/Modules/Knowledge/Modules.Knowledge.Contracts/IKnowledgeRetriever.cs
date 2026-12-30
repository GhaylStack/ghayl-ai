#nullable enable

using GhaylAI.Modules.Knowledge.Contracts;

namespace GhaylAI.Modules.Knowledge.Services;

public interface IKnowledgeRetriever
{
    string Mode => "lexical";

    Task<IReadOnlyList<CitationDto>> RetrieveAsync(
        SearchRequest request,
        CancellationToken cancellationToken);
}
