using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Knowledge.Data;
using GhaylAI.Modules.Knowledge.Domain;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Knowledge.Services;

internal enum SourceReviewAction { Submit, Approve, Reject, Withdraw, Revoke }
internal sealed record SourceReviewState(int Version, string Status, bool IsOwner, bool IsDirectActor);

internal sealed class KnowledgeSourceReviews(KnowledgeDbContext db, KnowledgeAccess access, TimeProvider clock)
{
    private sealed record CurrentSource(string Tenant, Guid Id, int Version, string Hash, Guid Owner);

    internal Task<SourceReviewState> ReadAsync(Guid id, int version, CancellationToken ct) =>
        KnowledgeEvidenceTransaction.ReadHistoryAsync(db, access, async token =>
        {
            var source = await CurrentAsync(id, version, token).ConfigureAwait(false);
            return Project(source, await RowAsync(source, token).ConfigureAwait(false));
        }, ct);

    internal Task<SourceReviewState> ChangeAsync(Guid id, int version, SourceReviewAction action, CancellationToken ct) =>
        KnowledgeEvidenceTransaction.ChangeSourcesAsync(db, access, async token =>
        {
            if (!access.IsDirectActor) throw new ForbiddenException();
            var source = await CurrentAsync(id, version, token).ConfigureAwait(false);
            bool ownerAction = action is SourceReviewAction.Submit or SourceReviewAction.Withdraw;
            if (ownerAction != (source.Owner == access.Actor)) throw new ForbiddenException();
            var row = await RowAsync(source, token).ConfigureAwait(false);
            var records = Rows(source);
            var now = clock.GetUtcNow();
            if (action == SourceReviewAction.Submit)
            {
                if (row is null)
                {
                    db.SourceReviews.Add(new KnowledgeSourceReview
                    {
                        TenantId = source.Tenant, DocumentId = source.Id, Version = source.Version,
                        ContentHash = source.Hash, SubmittedBy = access.Actor, SubmittedAt = now,
                    });
                    await db.SaveChangesAsync(token).ConfigureAwait(false);
                }
            }
            else if (row is null) throw KnowledgeValidation.Conflict("Submit this source version before reviewing it.");
            else if (action is SourceReviewAction.Withdraw or SourceReviewAction.Revoke)
            {
                if (row.Decision == "rejected")
                    throw KnowledgeValidation.Conflict("This source version already has a final review decision.");
                if (action == SourceReviewAction.Revoke && row.Decision != "approved")
                    throw KnowledgeValidation.Conflict("Only an approved source can be revoked.");
                if (row.WithdrawnBy is null)
                    await records.ExecuteUpdateAsync(set => set.SetProperty(r => r.WithdrawnBy, access.Actor)
                        .SetProperty(r => r.WithdrawnAt, now), token).ConfigureAwait(false);
            }
            else
            {
                if (row.SubmittedBy == access.Actor) throw new ForbiddenException();
                string decision = action switch
                {
                    SourceReviewAction.Approve => "approved",
                    SourceReviewAction.Reject => "rejected",
                    _ => throw new InvalidOperationException("Unknown source review decision."),
                };
                if (row.WithdrawnBy.HasValue || (row.DecidedBy.HasValue && (row.DecidedBy != access.Actor || row.Decision != decision)))
                    throw KnowledgeValidation.Conflict("This source version already has a final review decision.");
                if (row.DecidedBy is null)
                    await records.ExecuteUpdateAsync(set => set.SetProperty(r => r.Decision, decision)
                        .SetProperty(r => r.DecidedBy, access.Actor).SetProperty(r => r.DecidedAt, now), token).ConfigureAwait(false);
            }
            return Project(source, await RowAsync(source, token).ConfigureAwait(false));
        }, ct);

    private async Task<CurrentSource> CurrentAsync(Guid id, int version, CancellationToken ct)
    {
        var source = await (from doc in access.ReadableDocuments().AsNoTracking()
                            join collection in access.ReadableCollections() on new { doc.TenantId, Id = doc.CollectionId }
                                equals new { collection.TenantId, collection.Id }
                            where doc.Id == id
                            select new CurrentSource(doc.TenantId, doc.Id, doc.Version, doc.ContentHash, collection.OwnerId))
            .SingleOrDefaultAsync(ct).ConfigureAwait(false) ?? throw new NotFoundException();
        if (source.Version != version) throw KnowledgeValidation.Conflict("This source version has changed. Reopen the current source.");
        return source;
    }

    private IQueryable<KnowledgeSourceReview> Rows(CurrentSource source) =>
        db.SourceReviews.Where(r => r.TenantId == source.Tenant && r.DocumentId == source.Id && r.Version == source.Version);

    private async Task<KnowledgeSourceReview?> RowAsync(CurrentSource source, CancellationToken ct)
    {
        var row = await Rows(source).AsNoTracking().SingleOrDefaultAsync(ct).ConfigureAwait(false);
        if (row is not null && row.ContentHash != source.Hash)
            throw KnowledgeValidation.Conflict("The reviewed content no longer matches this source.");
        return row;
    }

    private SourceReviewState Project(CurrentSource source, KnowledgeSourceReview? row)
    {
        string status = row switch
        {
            null => "unsubmitted",
            { WithdrawnBy: not null } => "withdrawn",
            _ => row.Decision ?? "pending",
        };
        return new(source.Version, status, source.Owner == access.Actor, access.IsDirectActor);
    }
}
