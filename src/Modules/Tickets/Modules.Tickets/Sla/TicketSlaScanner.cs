using GhaylAI.Framework.Eventing.Abstractions;
using GhaylAI.Modules.Tickets.Contracts.Events;
using GhaylAI.Modules.Tickets.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace GhaylAI.Modules.Tickets.Sla;

public sealed class TicketSlaOptions
{
    public int BatchSize { get; set; } = 50;
    public int RetryMinutes { get; set; } = 5;
}

public sealed class TicketSlaScanner(TicketsDbContext db, TicketServiceLevels sla, IOutboxWriter outbox,
    IOptions<TicketSlaOptions> options)
{
    public async Task<int> ScanAsync(CancellationToken cancellationToken = default)
    {
        await using var tx = await sla.LockAsync(cancellationToken).ConfigureAwait(false);
        var now = sla.Now;
        var rows = await (from target in db.SlaTargets
            join ticket in db.Tickets.IgnoreAutoIncludes() on target.TicketId equals ticket.Id
            join policy in db.SlaPolicies on ticket.SlaPolicyId equals policy.Id
            where target.NextCheckAtUtc < now
            orderby target.NextCheckAtUtc, target.Id
            select new { target, ticket.AssignedToUserId, Policy = policy })
            .Take(options.Value.BatchSize).ToListAsync(cancellationToken).ConfigureAwait(false);

        foreach (var row in rows)
        {
            var target = row.target;
            if (target.BreachedAtUtc is null)
            {
                target.BreachedAtUtc = now;
                sla.Record(target.TicketId, "Breached", target.Kind, now);
            }
            target.NextCheckAtUtc = null;
            if (!row.Policy.Escalate)
            {
                target.Escalation = "Disabled";
                continue;
            }

            Guid? recipient = row.AssignedToUserId;
            if (!await sla.EligibleAsync(recipient, row.Policy.UnitId, cancellationToken).ConfigureAwait(false))
            {
                recipient = row.Policy.FallbackUserId;
                if (!await sla.EligibleAsync(recipient, row.Policy.UnitId, cancellationToken).ConfigureAwait(false)) recipient = null;
            }
            if (recipient is null)
            {
                if (target.Escalation != "AwaitingRecipient") sla.Record(target.TicketId, "AwaitingRecipient", target.Kind, now);
                target.Escalation = "AwaitingRecipient";
                target.NextCheckAtUtc = now.AddMinutes(options.Value.RetryMinutes);
                continue;
            }

            target.RecipientId = recipient;
            target.Escalation = "Escalated";
            sla.Record(target.TicketId, "Escalated", target.Kind, now, recipient: recipient);
            await outbox.AddAsync(new TicketSlaBreachedEvent(target.Id, now, sla.Tenant, target.TicketId.ToString(),
                "Tickets", target.TicketId, recipient.Value, target.Kind, target.DueAtUtc), cancellationToken).ConfigureAwait(false);
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
        return rows.Count;
    }
}
