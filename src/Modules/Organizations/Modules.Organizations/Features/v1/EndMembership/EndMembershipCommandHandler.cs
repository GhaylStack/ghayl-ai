using GhaylAI.Modules.Organizations.Contracts.v1;
using Mediator;
using Microsoft.EntityFrameworkCore;
using P = GhaylAI.Modules.Organizations.Contracts.Authorization.OrganizationsPermissions;

namespace GhaylAI.Modules.Organizations.Features.v1.EndMembership;

public sealed class EndMembershipCommandHandler(OrganizationWriter writer) : ICommandHandler<EndMembershipCommand, Guid>
{
    public ValueTask<Guid> Handle(EndMembershipCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return writer.WriteAsync(async () =>
        {
            var db = writer.Db;
            var unit = await writer.UnitAsync(command.Id, P.ManageMembers, cancellationToken).ConfigureAwait(false);
            var member = await db.Memberships.SingleOrDefaultAsync(m => m.Id == command.RecordId &&
                m.OrganizationUnitId == unit.Id, cancellationToken).ConfigureAwait(false) ?? throw OrganizationErrors.Missing();
            if (member.EndedOnUtc is null)
            {
                member.EndedOnUtc = writer.Now;
                writer.Record(unit.Id, "MemberEnded", member.UserId);
            }
            return member.Id;
        }, cancellationToken);
    }
}
