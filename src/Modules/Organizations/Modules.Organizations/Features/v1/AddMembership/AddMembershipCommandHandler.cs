using GhaylAI.Modules.Organizations.Contracts.v1;
using GhaylAI.Modules.Organizations.Domain;
using Mediator;
using Microsoft.EntityFrameworkCore;
using P = GhaylAI.Modules.Organizations.Contracts.Authorization.OrganizationsPermissions;

namespace GhaylAI.Modules.Organizations.Features.v1.AddMembership;

public sealed class AddMembershipCommandHandler(OrganizationWriter writer) : ICommandHandler<AddMembershipCommand, Guid>
{
    public ValueTask<Guid> Handle(AddMembershipCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return writer.WriteAsync(async () =>
        {
            var db = writer.Db;
            var unit = await writer.UnitAsync(command.Id, P.ManageMembers, cancellationToken).ConfigureAwait(false);
            if (!unit.IsActive) throw OrganizationErrors.Inactive();
            await writer.CheckUserAsync(command.UserId, cancellationToken).ConfigureAwait(false);
            var start = command.ValidFromUtc.ToUniversalTime();
            var end = command.ValidUntilUtc?.ToUniversalTime();
            // Half-open intervals permit an assignment to begin exactly when another ends.
            // A cancelled scheduled membership has no effective interval.
            if (await db.Memberships.AnyAsync(m => m.UserId == command.UserId &&
                (m.OrganizationUnitId == unit.Id || (command.IsPrimary && m.IsPrimary)) &&
                (end == null || m.ValidFromUtc < end) && (m.ValidUntilUtc == null || m.ValidUntilUtc > start) &&
                (m.EndedOnUtc == null || (m.EndedOnUtc > start && m.EndedOnUtc > m.ValidFromUtc)), cancellationToken).ConfigureAwait(false))
                throw OrganizationErrors.Overlap();
            var member = new OrganizationMembership
            {
                TenantId = writer.Access.RequireTenant(), OrganizationUnitId = unit.Id, UserId = command.UserId,
                IsPrimary = command.IsPrimary, ValidFromUtc = start, ValidUntilUtc = end
            };
            db.Memberships.Add(member);
            writer.Record(unit.Id, "MemberAdded", member.UserId);
            return member.Id;
        }, cancellationToken);
    }
}
