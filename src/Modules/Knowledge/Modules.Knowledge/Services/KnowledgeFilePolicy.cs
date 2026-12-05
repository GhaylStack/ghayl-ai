using GhaylAI.Modules.Files.Contracts;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Knowledge.Services;

public sealed class KnowledgeFilePolicy(KnowledgeAccess access) : IFileAccessPolicy
{
    public string OwnerType => "KnowledgeDocument";
    public bool RequiresPrivateFiles => true;

    public async Task<bool> CanAttachAsync(Guid? ownerId, string currentUserId, CancellationToken cancellationToken)
    {
        if (currentUserId != access.Actor.ToString() || ownerId is null) return false;
        var owned = access.ReadableCollections().Where(c => c.OwnerId == access.Actor).Select(c => c.Id);
        return await access.ReadableDocuments().AnyAsync(d => d.Id == ownerId && owned.Contains(d.CollectionId), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<bool> CanReadAsync(FileAccessContext context, string currentUserId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        return currentUserId == access.Actor.ToString() && context.Visibility == 1 &&
            await access.ReadableDocuments().AnyAsync(d => d.Id == context.OwnerId, cancellationToken).ConfigureAwait(false);
    }

    public Task<bool> CanDeleteAsync(FileAccessContext context, string currentUserId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        return CanAttachAsync(context.OwnerId, currentUserId, cancellationToken);
    }

    public Task<bool> CanChangeVisibilityAsync(FileAccessContext context, string currentUserId, CancellationToken cancellationToken) =>
        Task.FromResult(false);
}

