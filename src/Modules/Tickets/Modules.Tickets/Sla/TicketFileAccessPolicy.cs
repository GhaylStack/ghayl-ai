using GhaylAI.Modules.Files.Contracts;
using GhaylAI.Modules.Identity.Contracts.Services;
using Microsoft.EntityFrameworkCore;
using P = GhaylAI.Modules.Tickets.Contracts.Authorization.TicketsPermissions.Tickets;

namespace GhaylAI.Modules.Tickets.Sla;

internal sealed class TicketFileAccessPolicy(TicketServiceLevels tickets, IUserPermissionService permissions) : IFileAccessPolicy
{
    public bool RequiresPrivateFiles => true;
    public string OwnerType => "Ticket";
    public async Task<bool> CanAttachAsync(Guid? ownerId, string currentUserId, CancellationToken cancellationToken) =>
        await CanViewAsync(ownerId, currentUserId, cancellationToken).ConfigureAwait(false) &&
        await permissions.HasPermissionAsync(currentUserId, P.Comment, cancellationToken).ConfigureAwait(false);
    public Task<bool> CanReadAsync(FileAccessContext context, string currentUserId, CancellationToken cancellationToken) =>
        CanViewAsync(context.OwnerId, currentUserId, cancellationToken);
    public async Task<bool> CanDeleteAsync(FileAccessContext context, string currentUserId, CancellationToken cancellationToken) =>
        context.CreatedByUserId == currentUserId && await CanAttachAsync(context.OwnerId, currentUserId, cancellationToken).ConfigureAwait(false);
    public Task<bool> CanChangeVisibilityAsync(FileAccessContext context, string currentUserId, CancellationToken cancellationToken) => Task.FromResult(false);
    private async Task<bool> CanViewAsync(Guid? id, string user, CancellationToken ct)
    {
        if (id is null || tickets.Actor.ToString() != user || !await permissions.HasPermissionAsync(user, P.View, ct).ConfigureAwait(false)) return false;
        return await (await tickets.VisibleAsync(ct).ConfigureAwait(false)).AnyAsync(t => t.Id == id, ct).ConfigureAwait(false);
    }
}