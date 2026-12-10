using System.Data;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Chat.Data;
using GhaylAI.Modules.Chat.Localization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace GhaylAI.Modules.Chat.Services;

internal static class ChatMessageWriteTransaction
{
    internal static Task PersistAsync(ChatDbContext db, Guid channelId, string userId,
        Func<CancellationToken, Task> persist, CancellationToken cancellationToken)
    {
        if (!db.Database.IsRelational()) return RecheckAndPersistAsync(cancellationToken);

        if (db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Finish pending Chat writes before sending a message.");
        if (db.TenantInfo?.Id is not { Length: > 0 } tenant)
            throw ChannelNotFound();

        bool postgres = db.Database.IsNpgsql();
        bool writeStarted = false;
        return db.Database.CreateExecutionStrategy().ExecuteAsync(async ct =>
        {
            if (writeStarted)
                throw new InvalidOperationException("Verify the previous message write before retrying.");

            await using var transaction = await db.Database.BeginTransactionAsync(
                postgres ? IsolationLevel.ReadCommitted : IsolationLevel.Serializable, ct).ConfigureAwait(false);
            if (postgres)
            {
                // Membership changes and archive update this same channel row before they commit.
                await db.Database.ExecuteSqlAsync($"""
                    SELECT "Id" FROM "chat"."Channels"
                    WHERE "TenantId" = {tenant} AND "Id" = {channelId} AND "IsDeleted" = FALSE
                    FOR UPDATE
                    """, ct).ConfigureAwait(false);
            }

            try
            {
                writeStarted = true;
                await RecheckAndPersistAsync(ct).ConfigureAwait(false);
                await transaction.CommitAsync(ct).ConfigureAwait(false);
            }
            catch
            {
                // A later SaveChanges must not write the message from a rolled-back transaction.
                db.ChangeTracker.Clear();
                throw;
            }
        }, cancellationToken);

        async Task RecheckAndPersistAsync(CancellationToken ct)
        {
            bool isMember = await db.Channels.AnyAsync(channel => channel.Id == channelId &&
                channel.Members.Any(member => member.UserId == userId), ct).ConfigureAwait(false);
            if (!isMember) throw ChannelNotFound();
            await persist(ct).ConfigureAwait(false);
        }
    }

    private static CustomException ChannelNotFound()
        => new NotFoundException("Channel not found.").Localized<ChatResources>("Chat.ChannelNotFound");
}
