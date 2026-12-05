using GhaylAI.Framework.Core.Context;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Identity.Contracts.Services;
using GhaylAI.Modules.Organizations.Contracts;
using GhaylAI.Modules.Tickets.Data;
using GhaylAI.Modules.Tickets.Domain;
using GhaylAI.Modules.Tickets.Contracts.Dtos;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using P = GhaylAI.Modules.Tickets.Contracts.Authorization.TicketsPermissions.Tickets;

namespace GhaylAI.Modules.Tickets.Sla;

public sealed class TicketServiceLevels(TicketsDbContext db, ICurrentUser caller, IOrganizationParticipants organizations,
    IOrganizationDuty duty, IUserProfileService profiles, IUserPermissionService permissions, TimeProvider clock)
{
    internal DateTime Now => clock.GetUtcNow().UtcDateTime;
    internal Guid Actor => caller.GetUserId();
    internal string Tenant => db.TenantInfo?.Id ?? throw new ForbiddenException();

    internal async Task<IDbContextTransaction> LockAsync(CancellationToken ct)
    {
        string tenant = Tenant;
        var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            // Organizations uses the same lock for membership, scope and hierarchy mutations.
            await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({tenant}, 4104))", ct).ConfigureAwait(false);
            return tx;
        }
        catch
        {
            await tx.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    internal async Task<Guid[]> UnitsAsync(CancellationToken ct)
    {
        if (!caller.IsAuthenticated() || caller.GetTenant() != Tenant ||
            !await permissions.HasPermissionAsync(Actor.ToString(), P.View, ct).ConfigureAwait(false)) return [];
        var units = await organizations.ListActiveUnitsAsync(P.View, ct).ConfigureAwait(false);
        return units.Select(u => u.Id).ToArray();
    }

    internal async Task<IQueryable<Ticket>> VisibleAsync(CancellationToken ct)
    {
        if (!await db.SlaPolicies.AnyAsync(ct).ConfigureAwait(false)) return db.Tickets.Where(t => t.SlaPolicyId == null);
        var units = await UnitsAsync(ct).ConfigureAwait(false);
        return db.Tickets.Where(t => t.SlaUnitId == null || units.Contains(t.SlaUnitId.Value));
    }

    internal async Task<bool> EligibleAsync(Guid? user, Guid unit, CancellationToken ct)
    {
        if (user is not { } id) return false;
        try
        {
            var profile = await profiles.GetAsync(id.ToString(), ct).ConfigureAwait(false);
            return profile.IsActive && await duty.IsEligibleAsync(Tenant, id, unit, P.View, ct).ConfigureAwait(false) &&
                await duty.IsEligibleAsync(Tenant, id, unit, P.Respond, ct).ConfigureAwait(false);
        }
        catch (NotFoundException)
        {
            return false;
        }
    }

    internal async Task PinAsync(Ticket ticket, string? category, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(category)) return;
        string key = category.Trim().ToUpperInvariant();
        var policy = await db.SlaPolicies.SingleOrDefaultAsync(p => p.Category == key && p.Priority == ticket.Priority && p.Current && p.Active, ct).ConfigureAwait(false);
        if (policy is not null && !(await UnitsAsync(ct).ConfigureAwait(false)).Contains(policy.UnitId))
            throw new ForbiddenException();
        ticket.SetServiceLevel(key, policy);
        if (policy is not null) Record(ticket.Id, "Applied", null, Now, Actor);
    }

    internal async Task RespondAsync(Ticket ticket, Guid author, DateTime now, CancellationToken ct)
    {
        if (ticket.SlaUnitId is not { } unit || author == ticket.ReporterUserId || !caller.IsAuthenticated()) return;
        var target = ticket.SlaTargets.Single(t => t.Kind == SlaTarget.Response);
        if (target.ActualAtUtc.HasValue || !await EligibleAsync(author, unit, ct).ConfigureAwait(false)) return;
        target.Complete(now);
        Record(ticket.Id, "Responded", target.Kind, now, author);
    }

    internal void ResolutionChanged(Ticket ticket, TicketStatus previous, DateTime now)
    {
        if (previous == ticket.Status || ticket.SlaPolicyId is null) return;
        var target = ticket.SlaTargets.Single(t => t.Kind == SlaTarget.Resolution);
        if (ticket.Status == TicketStatus.Resolved) target.Complete(now);
        else target.Resume();
        Record(ticket.Id, ticket.Status == TicketStatus.Resolved ? "Resolved" : "Reopened", target.Kind, now, Actor);
    }

    internal void Record(Guid ticketId, string action, string? target, DateTime at, Guid? actor = null, Guid? recipient = null) =>
        db.SlaHistory.Add(new SlaHistory { TenantId = Tenant, TicketId = ticketId, Action = action, Target = target,
            AtUtc = at, ActorId = actor, RecipientId = recipient });
}

internal sealed class TicketScopePermissions : IOrganizationScopePermissions
{
    public IReadOnlyCollection<string> Permissions { get; } = [P.View, P.Respond];
}
