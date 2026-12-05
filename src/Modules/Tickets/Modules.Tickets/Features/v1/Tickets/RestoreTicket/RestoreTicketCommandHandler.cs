using GhaylAI.Modules.Tickets.Sla;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Framework.Persistence;
using GhaylAI.Modules.Tickets.Localization;
using GhaylAI.Modules.Tickets.Contracts.v1.Tickets;
using GhaylAI.Modules.Tickets.Data;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Tickets.Features.v1.Tickets.RestoreTicket;

public sealed class RestoreTicketCommandHandler(TicketsDbContext dbContext, TicketServiceLevels sla)
    : ICommandHandler<RestoreTicketCommand, Guid>
{
    public async ValueTask<Guid> Handle(RestoreTicketCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        await using var tx = await sla.LockAsync(cancellationToken).ConfigureAwait(false);
        var visible = await sla.VisibleAsync(cancellationToken).ConfigureAwait(false);
        var ticket = await visible
            .IgnoreQueryFilters([QueryFilters.SoftDelete])
            .FirstOrDefaultAsync(t => t.Id == command.TicketId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new NotFoundException($"Ticket {command.TicketId} not found.")
                .Localized<TicketsResources>("Tickets.TicketNotFound", command.TicketId);

        ticket.Restore();
        await dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
        return ticket.Id;
    }
}
