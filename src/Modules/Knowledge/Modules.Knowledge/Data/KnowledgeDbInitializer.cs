using GhaylAI.Framework.Persistence;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Knowledge.Data;

public sealed class KnowledgeDbInitializer(KnowledgeDbContext db) : IDbInitializer
{
    public async Task MigrateAsync(CancellationToken cancellationToken)
    {
        if ((await db.Database.GetPendingMigrationsAsync(cancellationToken).ConfigureAwait(false)).Any())
        {
            await db.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public Task SeedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

