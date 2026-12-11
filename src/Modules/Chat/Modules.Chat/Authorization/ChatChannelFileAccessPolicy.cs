using GhaylAI.Modules.Chat.Contracts.Authorization;
using GhaylAI.Modules.Chat.Data;
using GhaylAI.Modules.Files.Contracts;
using GhaylAI.Modules.Files.Contracts.v1.DTOs;
using GhaylAI.Modules.Identity.Contracts.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GhaylAI.Modules.Chat.Authorization;

/// <summary>
/// IFileAccessPolicy for chat-channel attachments (OwnerType=ChatChannel).
///
/// - Attach: caller must be a current member of the target channel (ownerId).
/// - Read: members with channel view permission can access standalone uploads and files linked to a live message.
/// - Delete: uploader-only. Message moderation can revoke attachment reads without deleting the asset.
///
/// Tenant scoping is enforced upstream by Finbuckle.
/// </summary>
public sealed class ChatChannelFileAccessPolicy(ChatDbContext db, IUserPermissionService permissions,
    IServiceScopeFactory scopeFactory) : IFileAccessPolicy
{
    /// <summary>Owner-type token clients pass on RequestUploadUrl (and that we read here).</summary>
    public const string OwnerTypeName = "ChatChannel";

    public string OwnerType => OwnerTypeName;
    public bool RequiresPrivateFiles => true;

    public Task<bool> CanChangeVisibilityAsync(FileAccessContext context, string currentUserId, CancellationToken cancellationToken) =>
        Task.FromResult(false);

    public async Task<bool> CanAttachAsync(Guid? ownerId, string currentUserId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(currentUserId)) return false;
        if (ownerId is not { } channelId) return false;
        return await db.Channels.AsNoTracking()
            .AnyAsync(c => c.Id == channelId && c.Members.Any(m => m.UserId == currentUserId), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<bool> CanReadAsync(FileAccessContext context, string currentUserId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (string.IsNullOrEmpty(currentUserId)) return false;
        if (context.Visibility != (int)Visibility.Private || context.OwnerId is not { } channelId) return false;
        if (!await HasViewPermissionAsync(currentUserId, cancellationToken).ConfigureAwait(false))
            return false;

        var linkedMessages = db.Messages.Where(m => m.ChannelId == channelId &&
            m.Attachments.Any(a => a.FileAssetId == context.FileAssetId));
        return await db.Channels.AsNoTracking()
            .AnyAsync(c => c.Id == channelId && c.Members.Any(m => m.UserId == currentUserId) &&
                (!linkedMessages.Any() || linkedMessages.Any(m => m.DeletedAtUtc == null)), cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<bool> HasViewPermissionAsync(string userId, CancellationToken cancellationToken)
    {
        if (!db.Database.IsSqlServer() || db.Database.CurrentTransaction is null)
            return await permissions.HasPermissionAsync(userId, ChatPermissions.Channels.View, cancellationToken)
                .ConfigureAwait(false);

        // A cache miss uses Identity's database connection. Give it an independent connection
        // to the current tenant while Files and Chat hold the SQL Server message transaction.
        await using var scope = scopeFactory.CreateAsyncScope();
        var scopedChat = scope.ServiceProvider.GetRequiredService<ChatDbContext>();
        if (db.TenantInfo?.Id is not { Length: > 0 } tenant ||
            !string.Equals(scopedChat.TenantInfo?.Id, tenant, StringComparison.Ordinal))
            return false;
        return await scope.ServiceProvider.GetRequiredService<IUserPermissionService>()
            .HasPermissionAsync(userId, ChatPermissions.Channels.View, cancellationToken).ConfigureAwait(false);
    }

    public Task<bool> CanDeleteAsync(FileAccessContext context, string currentUserId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        return Task.FromResult(
            !string.IsNullOrEmpty(currentUserId)
            && string.Equals(currentUserId, context.CreatedByUserId, StringComparison.Ordinal));
    }
}
