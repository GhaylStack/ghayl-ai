using GhaylAI.Framework.Persistence;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Automation.Data;

public sealed class AutomationDbInitializer(AutomationDbContext db) : IDbInitializer
{
    public async Task MigrateAsync(CancellationToken cancellationToken)
    {
        if ((await db.Database.GetPendingMigrationsAsync(cancellationToken).ConfigureAwait(false)).Any())
            await db.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task SeedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
