using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Organizations.Authorization;
using GhaylAI.Modules.Organizations.Contracts.Authorization;
using GhaylAI.Modules.Organizations.Data;
using GhaylAI.Modules.Reporting.Contracts;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Organizations.Reporting;

public sealed class DirectoryScope(OrganizationAccess access, OrganizationsDbContext db, TimeProvider clock) : IReportDirectoryScope
{
    public async Task<ReportDirectoryScope> ReadAsync(Guid? unitId, int limit, CancellationToken cancellationToken = default)
    {
        var units = (await access.VisibleAsync(OrganizationsPermissions.ManageMembers, cancellationToken).ConfigureAwait(false)).Where(u => u.IsActive);
        if (unitId.HasValue) units = units.Where(u => u.Id == unitId);
        var now = clock.GetUtcNow();
        var rows = await (from member in db.Memberships.AsNoTracking()
                          join unit in units on member.OrganizationUnitId equals unit.Id
                          where member.EndedOnUtc == null && member.ValidFromUtc <= now && (member.ValidUntilUtc == null || member.ValidUntilUtc > now)
                          orderby unit.Name, unit.Id
                          select new ReportScopeMember(member.UserId, unit.Id, unit.Name))
            .Take(limit + 1).ToListAsync(cancellationToken).ConfigureAwait(false);
        if (rows.Count > limit) throw new ReportLimitException();
        bool all = !unitId.HasValue && await access.IsTenantAdminAsync(cancellationToken).ConfigureAwait(false);
        return new(all, rows);
    }
}
