using GhaylAI.Modules.Files.Contracts.v1.DTOs;

namespace GhaylAI.Modules.Files.Contracts;

/// <summary>Resolves authorized private attachments while the owning write transaction is open.</summary>
public interface IPrivateFileReferenceReader
{
    Task<IReadOnlyDictionary<Guid, FileAssetDto>> ReadForCommitAsync(string ownerType, Guid ownerId,
        IReadOnlyCollection<Guid> fileIds, CancellationToken cancellationToken);
}
