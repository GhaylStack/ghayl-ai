using System.Data;
using GhaylAI.Framework.Core.Context;
using GhaylAI.Framework.Persistence;
using GhaylAI.Modules.Files.Contracts;
using GhaylAI.Modules.Files.Contracts.v1.DTOs;
using GhaylAI.Modules.Files.Data;
using GhaylAI.Modules.Files.Domain;
using GhaylAI.Modules.Files.Features.v1.Internal;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Files.Services;

internal sealed class PrivateFileReferenceReader(FilesDbContext db, ICurrentUser currentUser,
    FileAccessPolicyRegistry policies, AmbientDbTransactionRegistry transactions) : IPrivateFileReferenceReader
{
    public async Task<IReadOnlyDictionary<Guid, FileAssetDto>> ReadForCommitAsync(string ownerType, Guid ownerId,
        IReadOnlyCollection<Guid> fileIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fileIds);
        var userId = currentUser.GetUserId();
        if (userId == Guid.Empty || db.TenantInfo?.Id is not { Length: > 0 } tenant ||
            !string.Equals(currentUser.GetTenant(), tenant, StringComparison.Ordinal))
            throw FileReadAccess.Missing();

        var ids = fileIds.Distinct().ToArray();
        var policy = policies.Resolve(ownerType) ?? throw FileReadAccess.Missing();
        var assets = db.FileAssets.Where(f => ids.Contains(f.Id));
        if (!db.Database.IsRelational()) return await ReadAsync(assets).ConfigureAwait(false);

        var transaction = transactions.Find(db.Database.GetDbConnection())
            ?? throw new InvalidOperationException("File references require the owning write transaction.");
        if (db.Database.IsNpgsql())
        {
            // Lock in a consistent order. A concurrent update or delete must finish before this
            // read, or wait for the owning message transaction to commit.
            assets = db.FileAssets.FromSqlInterpolated($"""
                SELECT * FROM "files"."FileAssets"
                WHERE "TenantId" = {tenant} AND "OwnerId" = {ownerId} AND "Id" = ANY ({ids})
                ORDER BY "Id" FOR SHARE
                """);
        }
        else if (transaction.IsolationLevel != IsolationLevel.Serializable)
        {
            throw new InvalidOperationException("File references require serializable reads on this provider.");
        }

        await db.Database.UseTransactionAsync(transaction, cancellationToken).ConfigureAwait(false);
        try { return await ReadAsync(assets).ConfigureAwait(false); }
        finally { await db.Database.UseTransactionAsync(null, CancellationToken.None).ConfigureAwait(false); }

        async Task<IReadOnlyDictionary<Guid, FileAssetDto>> ReadAsync(IQueryable<FileAsset> source)
        {
            var files = await source.AsNoTracking().Where(f => f.OwnerId == ownerId &&
                f.Visibility == Visibility.Private && f.Status == FileAssetStatus.Available &&
                f.DeletedOnUtc == null).ToListAsync(cancellationToken).ConfigureAwait(false);
            if (files.Count != ids.Length) throw FileReadAccess.Missing();
            foreach (var file in files)
            {
                var context = new FileAccessContext(file.Id, file.OwnerType, file.OwnerId,
                    file.CreatedByUserId, (int)file.Visibility);
                if (!string.Equals(file.OwnerType, ownerType, StringComparison.OrdinalIgnoreCase) ||
                    !await policy.CanReadAsync(context, userId.ToString(), cancellationToken).ConfigureAwait(false))
                    throw FileReadAccess.Missing();
            }
            return files.ToDictionary(f => f.Id, f => FileAssetMapper.ToDto(f));
        }
    }
}
