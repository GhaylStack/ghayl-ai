using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Identity.Contracts.Services;
using GhaylAI.Modules.Knowledge.Contracts;
using GhaylAI.Modules.Knowledge.Data;
using GhaylAI.Modules.Knowledge.Domain;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Knowledge.Services;

public sealed class KnowledgeCollections(KnowledgeDbContext db, KnowledgeAccess access, IUserProfileService profiles, TimeProvider clock)
{
    public async Task<IReadOnlyList<CollectionDto>> ListAsync(CancellationToken ct)
    {
        var items = await access.ReadableCollections().AsNoTracking().OrderBy(c => c.Name).ToListAsync(ct).ConfigureAwait(false);
        var result = new List<CollectionDto>(items.Count);
        foreach (var item in items) result.Add(await ProjectAsync(item, ct).ConfigureAwait(false));
        return result;
    }

    public async Task<CollectionDto> CreateAsync(CollectionRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        string tenant = access.RequireTenant();
        var memberIds = await ValidateAsync(request, ct).ConfigureAwait(false);
        var item = new KnowledgeCollectionRecord
        {
            TenantId = tenant, OwnerId = access.Actor, Name = request.Name.Trim(),
            Description = request.Description?.Trim() ?? string.Empty, Visibility = request.Visibility,
            CreatedOnUtc = clock.GetUtcNow(),
        };
        db.Collections.Add(item);
        AddMembers(item, memberIds);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return await ProjectAsync(item, ct).ConfigureAwait(false);
    }

    public async Task<CollectionDto> UpdateAsync(Guid id, CollectionRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var item = await access.RequireCollectionAsync(id, true, ct).ConfigureAwait(false);
        if (request.Revision is null || request.Revision != item.Revision)
            throw KnowledgeValidation.Conflict("The collection changed. Reload it before saving access changes.");
        // Validate identity profiles before taking the Knowledge lock. The identity context
        // may share the scoped connection and does not participate in this transaction.
        var memberIds = await ValidateAsync(request, ct).ConfigureAwait(false);
        return await KnowledgeEvidenceTransaction.ChangeSourcesAsync(db, access,
            token => UpdateAccessAsync(id, request, memberIds, token), ct).ConfigureAwait(false);
    }

    private async Task<CollectionDto> UpdateAccessAsync(Guid id, CollectionRequest request, Guid[] memberIds, CancellationToken ct)
    {
        var item = await access.RequireCollectionAsync(id, true, ct).ConfigureAwait(false);
        if (request.Revision != item.Revision)
            throw KnowledgeValidation.Conflict("The collection changed. Reload it before saving access changes.");
        var existingMembers = await db.Members.Where(m => m.CollectionId == id).ToListAsync(ct).ConfigureAwait(false);
        var removed = existingMembers.Where(m => !memberIds.Contains(m.UserId)).ToArray();
        if (request.Visibility == "private" && (item.Visibility == "tenant" || removed.Length > 0))
        {
            // A tenant-wide grant can cover readers who never had an explicit membership.
            var denied = db.Conversations.Where(c => c.OwnerId != item.OwnerId);
            if (item.Visibility == "tenant")
            {
                if (memberIds.Length > 0) denied = denied.Where(c => !memberIds.Contains(c.OwnerId));
            }
            else
            {
                var removedIds = removed.Select(m => m.UserId).ToArray();
                denied = denied.Where(c => removedIds.Contains(c.OwnerId));
            }

            await KnowledgeHistory.StageAccessPurgeAsync(db, id, denied.Select(c => c.Id), ct).ConfigureAwait(false);
        }

        item.Name = request.Name.Trim();
        item.Description = request.Description?.Trim() ?? string.Empty;
        item.Visibility = request.Visibility;
        item.Revision++;
        db.Members.RemoveRange(removed);
        AddMembers(item, memberIds.Except(existingMembers.Select(m => m.UserId)));
        try
        {
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw KnowledgeValidation.Conflict("The collection changed. Reload it before saving access changes.");
        }
        return await ProjectAsync(item, ct).ConfigureAwait(false);
    }

    public Task DeleteAsync(Guid id, CancellationToken ct)
        => KnowledgeEvidenceTransaction.ChangeSourcesAsync(db, access, token => DeleteCollectionAsync(id, token), ct);

    private async Task DeleteCollectionAsync(Guid id, CancellationToken ct)
    {
        var item = await access.RequireCollectionAsync(id, true, ct).ConfigureAwait(false);
        var documentIds = await db.Documents.Where(d => d.CollectionId == id).Select(d => d.Id).ToArrayAsync(ct).ConfigureAwait(false);
        await KnowledgeHistory.StageDocumentPurgeAsync(db, documentIds.ToHashSet(), ct).ConfigureAwait(false);
        db.Collections.Remove(item);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    private async Task<Guid[]> ValidateAsync(CollectionRequest request, CancellationToken ct)
    {
        _ = KnowledgeValidation.RequiredText(request.Name, 160, "Name");
        if (request.Description?.Length > 2000 || request.Visibility is not ("private" or "tenant"))
            throw KnowledgeValidation.Invalid("Visibility must be private or tenant; the description may contain at most 2000 characters.");
        var members = (request.AllowedUserIds ?? []).Where(id => id != access.Actor).Distinct().ToArray();
        if (members.Length > 100) throw KnowledgeValidation.Invalid("A collection may grant access to at most 100 individual users.");
        foreach (Guid id in members)
        {
            try
            {
                var profile = await profiles.GetAsync(id.ToString(), ct).ConfigureAwait(false);
                if (!profile.IsActive) throw KnowledgeValidation.Invalid("An access recipient is unavailable in this institution.");
            }
            catch (NotFoundException)
            {
                throw KnowledgeValidation.Invalid("An access recipient is unavailable in this institution.");
            }
        }
        return members;
    }

    private void AddMembers(KnowledgeCollectionRecord collection, IEnumerable<Guid> userIds)
    {
        foreach (Guid userId in userIds)
            db.Members.Add(new KnowledgeCollectionMember { TenantId = access.RequireTenant(), CollectionId = collection.Id, UserId = userId });
    }

    private async Task<CollectionDto> ProjectAsync(KnowledgeCollectionRecord item, CancellationToken ct)
    {
        bool canManage = item.OwnerId == access.Actor;
        Guid[] members = canManage
            ? await db.Members.Where(m => m.CollectionId == item.Id).Select(m => m.UserId).ToArrayAsync(ct).ConfigureAwait(false)
            : [];
        int count = await db.Documents.CountAsync(d => d.CollectionId == item.Id, ct).ConfigureAwait(false);
        return new(item.Id, item.Name, item.Description, item.Visibility, item.OwnerId, members, canManage, count, item.Revision);
    }
}

