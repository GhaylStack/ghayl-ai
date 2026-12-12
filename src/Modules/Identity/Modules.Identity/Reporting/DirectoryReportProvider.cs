using GhaylAI.Modules.Identity.Contracts.Authorization;
using GhaylAI.Modules.Identity.Data;
using GhaylAI.Modules.Reporting.Contracts;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Identity.Reporting;

public sealed class DirectoryReportProvider(IdentityDbContext db, IReportDirectoryScope scope) : IReportDataProvider
{
    public string Id => "directory";
    public IReadOnlyList<string> Permissions { get; } = [IdentityPermissions.Users.View, "Permissions.Organizations.ManageMembers"];

    public async Task<ReportResult> ReadAsync(ReportParameters parameters, ReportWindow window, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(window);
        var visibility = await scope.ReadAsync(parameters.UnitId, window.ScopeLimit, cancellationToken).ConfigureAwait(false);
        var users = db.Users.AsNoTracking();
        var memberships = visibility.Memberships.ToLookup(m => m.UserId.ToString(), m => m.UnitName);
        if (!visibility.AllUsers)
        {
            var ids = memberships.Select(group => group.Key).ToArray();
            users = users.Where(u => ids.Contains(u.Id));
        }
        if (parameters.Status is not null)
        {
            bool active = parameters.Status == "Active";
            users = users.Where(u => u.IsActive == active);
        }
        long count = await users.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var page = await users.OrderBy(u => u.UserName).ThenBy(u => u.Id).Skip(window.Offset).Take(window.Size)
            .Select(u => new { u.Id, u.UserName, u.Email, u.IsActive }).ToListAsync(cancellationToken).ConfigureAwait(false);
        var selected = page.Select(u => u.Id).ToArray();
        var assignments = await (from link in db.UserRoles
                                 join role in db.Roles on link.RoleId equals role.Id
                                 where selected.Contains(link.UserId)
                                 orderby role.Name
                                 select new { link.UserId, role.Name }).ToListAsync(cancellationToken).ConfigureAwait(false);
        var roles = assignments.ToLookup(r => r.UserId, r => r.Name);
        return new(page.Select(u => new object?[] { u.UserName, u.Email, string.Join(", ", roles[u.Id]), u.IsActive,
            string.Join(", ", memberships[u.Id].Distinct()) }).ToList(), count, []);
    }
}
