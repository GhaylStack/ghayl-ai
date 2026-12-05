using GhaylAI.Modules.Tickets.Contracts.v1.Tickets;
using GhaylAI.Modules.Tickets.Data;
using GhaylAI.Modules.Tickets.Sla;
using Microsoft.EntityFrameworkCore;
using Mediator;
using System.Net;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Tickets.Localization;
using GhaylAI.Modules.Tickets.Domain;

namespace GhaylAI.Modules.Tickets.Features.v1.Tickets.SaveSlaPolicy;

public sealed class SaveSlaPolicyCommandHandler(TicketServiceLevels sla, TicketsDbContext db) : ICommandHandler<SaveSlaPolicyCommand, Guid>
{
    public async ValueTask<Guid> Handle(SaveSlaPolicyCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await using var tx = await sla.LockAsync(cancellationToken).ConfigureAwait(false);
        string category = command.Category.Trim().ToUpperInvariant();
        var current = await db.SlaPolicies.SingleOrDefaultAsync(p => p.Current && p.Category == category && p.Priority == command.Priority, cancellationToken).ConfigureAwait(false);
        var units = await sla.UnitsAsync(cancellationToken).ConfigureAwait(false);
        if (!units.Contains(command.UnitId) || (current is not null && !units.Contains(current.UnitId))) throw new ForbiddenException();
        if ((current?.Version ?? 0) != command.ExpectedVersion)
            throw new CustomException("SLA policy revision conflict.", (IEnumerable<string>?)null, HttpStatusCode.Conflict).Localized<TicketsResources>("Tickets.SlaVersionConflict");
        if (command.Active && command.FallbackUserId.HasValue && !await sla.EligibleAsync(command.FallbackUserId, command.UnitId, cancellationToken).ConfigureAwait(false))
            throw new CustomException("Fallback recipient is ineligible.", (IEnumerable<string>?)null, HttpStatusCode.BadRequest).Localized<TicketsResources>("Tickets.SlaFallbackInvalid");
        if (current != null)
        {
            current.Current = false;
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        var policy = new SlaPolicy { TenantId = sla.Tenant, Name = command.Name.Trim(), Category = category, Priority = command.Priority,
            Version = command.ExpectedVersion + 1, Current = true, Active = command.Active, Escalate = command.Escalate,
            FirstResponseMinutes = command.FirstResponseMinutes, ResolutionMinutes = command.ResolutionMinutes,
            UnitId = command.UnitId, FallbackUserId = command.FallbackUserId, ChangedAtUtc = sla.Now, ChangedBy = sla.Actor };
        db.SlaPolicies.Add(policy);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
        return policy.Id;
    }
}
