#nullable enable

using System.Linq.Expressions;
using GhaylAI.Modules.Automation.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace GhaylAI.Modules.Automation.Services;

internal static class ConnectorRollback
{
    // Reuse the property selectors across failed imports.
    private static readonly Expression<Func<ConnectorSync, string?>> FailedPath = sync => sync.FailedRelativePath;
    private static readonly Expression<Func<ConnectorSync, int>> Imported = sync => sync.Imported;
    private static readonly Expression<Func<ConnectorSync, int>> Updated = sync => sync.Updated;
    private static readonly Expression<Func<ConnectorSync, int>> Unchanged = sync => sync.Unchanged;
    private static readonly Expression<Func<ConnectorSync, int>> Missing = sync => sync.Missing;

    internal static void PreserveProgress(EntityEntry<ConnectorSync> entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (entry.State is not (EntityState.Unchanged or EntityState.Modified))
        {
            throw new InvalidOperationException("The sync must be tracked as Unchanged or Modified after rollback.");
        }

        // EF may have accepted the file's save before the transaction rolled back.
        // Include progress in the cleanup update even when it matches EF's snapshot.
        entry.Property(FailedPath).IsModified = true;
        entry.Property(Imported).IsModified = true;
        entry.Property(Updated).IsModified = true;
        entry.Property(Unchanged).IsModified = true;
        entry.Property(Missing).IsModified = true;
    }
}
