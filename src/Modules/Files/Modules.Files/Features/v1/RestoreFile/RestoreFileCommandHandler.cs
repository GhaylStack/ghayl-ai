using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Files.Contracts.v1.Commands;
using GhaylAI.Modules.Files.Data;
using GhaylAI.Modules.Files.Localization;
using GhaylAI.Framework.Core.Context;
using GhaylAI.Framework.Persistence;
using GhaylAI.Modules.Files.Services;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Files.Features.v1.RestoreFile;

public sealed class RestoreFileCommandHandler(FilesDbContext db, FileAccessPolicyRegistry? policies = null, ICurrentUser? caller = null)
    : ICommandHandler<RestoreFileCommand, Unit>
{
    public async ValueTask<Unit> Handle(RestoreFileCommand cmd, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cmd);

        // IgnoreQueryFilters because the SoftDelete filter would otherwise hide the row.
        var f = await db.FileAssets
            .IgnoreQueryFilters([QueryFilters.SoftDelete])
            .FirstOrDefaultAsync(x => x.Id == cmd.FileAssetId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new NotFoundException("file not found").Localized<FilesResources>("Files.FileNotFound");

        if (policies?.Resolve(f.OwnerType) is { RequiresPrivateFiles: true } policy &&
            (caller is null || !await policy.CanAttachAsync(f.OwnerId, caller.GetUserId().ToString(), cancellationToken).ConfigureAwait(false)))
            throw new ForbiddenException();
        if (!f.IsDeleted)
        {
            return Unit.Value; // idempotent — already live
        }

        f.Restore();
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }
}
