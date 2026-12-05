using System.Net;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Framework.Eventing.Abstractions;
using GhaylAI.Modules.Identity.Contracts.Services;
using GhaylAI.Modules.Workflows.Contracts.Events;
using GhaylAI.Modules.Workflows.Data;
using GhaylAI.Modules.Workflows.Domain;
using GhaylAI.Modules.Workflows.Localization;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Workflows.Features;

public sealed class WorkflowWriter(WorkflowsDbContext db, WorkflowAccess access, TimeProvider clock,
    IOutboxWriter outbox, IUserProfileService users)
{
    internal WorkflowsDbContext Db => db;
    internal WorkflowAccess Access => access;
    internal DateTimeOffset Now => clock.GetUtcNow();
    internal static CustomException Conflict() => new CustomException("The workflow action conflicts with the current state.",
        (IEnumerable<string>?)null, HttpStatusCode.Conflict).Localized<WorkflowsResources>("Workflow.Conflict");
    internal static CustomException Missing() => new CustomException("Workflow record unavailable.",
        (IEnumerable<string>?)null, HttpStatusCode.NotFound).Localized<WorkflowsResources>("Workflow.Missing");

    internal async ValueTask<Guid> WriteAsync(Func<Task<Guid>> change, CancellationToken ct)
    {
        string tenant = access.Tenant;
        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        // The Organizations writer takes this same lock before moving a unit or changing a scope grant.
        await db.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({tenant}, 4104))", ct).ConfigureAwait(false);
        Guid result = await change().ConfigureAwait(false);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        await tx.CommitAsync(ct).ConfigureAwait(false);
        return result;
    }

    internal void Record(WorkflowRequest request, string action, string status, string? comment = null,
        WorkflowAccess.Authority? authority = null)
    {
        request.Status = status;
        request.Revision++;
        db.Decisions.Add(new WorkflowDecision
        {
            TenantId = access.Tenant, RequestId = request.Id, Revision = request.Revision, Step = request.Step,
            Action = action, Status = status, At = Now, ActorId = access.Actor, GrantorId = authority?.Grantor,
            DelegationId = authority?.Delegation, Comment = comment?.Trim()
        });
    }

    internal async Task NotifyAsync(WorkflowRequest request, WorkflowDefinition version, string action, CancellationToken ct)
    {
        var recipients = new HashSet<Guid> { request.RequesterId };
        if (request.Status == "Pending")
        {
            var path = WorkflowProjection.Definition(version);
            var step = path.Steps[request.Step];
            IEnumerable<Guid> candidates;
            if (step.AssigneeKind == "User")
            {
                var now = Now;
                var delegates = await db.Delegations.AsNoTracking().Where(d => d.UnitId == request.UnitId &&
                    d.GrantorId == step.TargetId && d.RevokedAt == null && d.StartsAt <= now && d.EndsAt > now)
                    .Select(d => d.DelegateId).Distinct().ToListAsync(ct).ConfigureAwait(false);
                candidates = delegates.Append(step.TargetId);
            }
            else
            {
                var profiles = await users.GetListAsync(ct).ConfigureAwait(false);
                candidates = profiles.Where(p => p.IsActive && p.Id != null).Select(p => Guid.Parse(p.Id!));
            }

            foreach (Guid user in candidates)
                if (await access.ResolveAsync(user, request, path, null, ct).ConfigureAwait(false) is not null)
                    recipients.Add(user);
        }

        foreach (Guid recipient in recipients)
            await outbox.AddAsync(new WorkflowNotificationEvent(Guid.CreateVersion7(), Now.UtcDateTime, access.Tenant,
                request.Id.ToString(), "Workflows", request.Id, recipient, action, request.Revision), ct).ConfigureAwait(false);
    }
}
