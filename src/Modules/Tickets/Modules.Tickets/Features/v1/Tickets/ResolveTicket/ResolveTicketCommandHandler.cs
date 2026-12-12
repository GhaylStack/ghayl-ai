using GhaylAI.Modules.Tickets.Sla;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Tickets.Contracts.v1.Tickets;
using GhaylAI.Modules.Tickets.Localization;
using GhaylAI.Modules.Tickets.Data;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Tickets.Features.v1.Tickets.ResolveTicket;

public sealed class ResolveTicketCommandHandler(TicketsDbContext dbContext, TicketServiceLevels sla)
    : ICommandHandler<ResolveTicketCommand, Guid>
{
    public async ValueTask<Guid> Handle(ResolveTicketCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        await using var tx = await sla.LockAsync(cancellationToken).ConfigureAwait(false);
        var visible = await sla.VisibleAsync(cancellationToken).ConfigureAwait(false);
        var ticket = await visible
            .FirstOrDefaultAsync(t => t.Id == command.TicketId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new NotFoundException($"Ticket {command.TicketId} not found.")
                .Localized<TicketsResources>("Tickets.TicketNotFound", command.TicketId);

        var previous = ticket.Status;
        var now = sla.Now;
        ticket.Resolve(command.ResolutionNote, now);
        sla.ResolutionChanged(ticket, previous, now);
        await dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
        return ticket.Id;
    }
}
