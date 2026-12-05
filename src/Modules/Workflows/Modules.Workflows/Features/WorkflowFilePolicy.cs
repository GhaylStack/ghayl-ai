using GhaylAI.Modules.Files.Contracts;
using GhaylAI.Modules.Workflows.Data;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Workflows.Features;

public sealed class WorkflowFilePolicy(WorkflowsDbContext db, WorkflowAccess access) : IFileAccessPolicy
{
    public string OwnerType => "WorkflowRequest";
    public bool RequiresPrivateFiles => true;

    public async Task<bool> CanAttachAsync(Guid? ownerId, string currentUserId, CancellationToken cancellationToken)
    {
        if (currentUserId != access.Actor.ToString()) return false;
        var request = await db.Requests.AsNoTracking().SingleOrDefaultAsync(r => r.Id == ownerId, cancellationToken).ConfigureAwait(false);
        return request?.Status is "Draft" or "Returned" && await access.OwnerAsync(request, cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> CanReadAsync(FileAccessContext context, string currentUserId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (currentUserId != access.Actor.ToString()) return false;
        var request = await db.Requests.AsNoTracking().SingleOrDefaultAsync(r => r.Id == context.OwnerId, cancellationToken).ConfigureAwait(false);
        return request is not null && await access.CanReadAsync(request, cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> CanDeleteAsync(FileAccessContext context, string currentUserId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        return await CanAttachAsync(context.OwnerId, currentUserId, cancellationToken).ConfigureAwait(false) &&
            !await db.Attachments.AnyAsync(a => a.FileId == context.FileAssetId, cancellationToken).ConfigureAwait(false);
    }

    public Task<bool> CanChangeVisibilityAsync(FileAccessContext context, string currentUserId, CancellationToken cancellationToken)
        => Task.FromResult(false);
}
