using System.Data;
using GhaylAI.Modules.Knowledge.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace GhaylAI.Modules.Knowledge.Services;

/// <summary>Orders retained evidence reads and writes against every source mutation in the tenant.</summary>
internal static class KnowledgeEvidenceTransaction
{
    private enum Operation { History, FinalizeAnswer, ChangeSource }

    internal static Task<T> ReadHistoryAsync<T>(KnowledgeDbContext db, KnowledgeAccess access,
        Func<CancellationToken, Task<T>> action, CancellationToken ct)
        => RunAsync(db, access.RequireTenant(), Operation.History, action, ct);

    internal static Task<T> FinalizeAnswerAsync<T>(KnowledgeDbContext db, KnowledgeAccess access,
        Func<CancellationToken, Task<T>> action, CancellationToken ct)
        => RunAsync(db, access.RequireTenant(), Operation.FinalizeAnswer, action, ct);

    internal static Task<T> ChangeSourcesAsync<T>(KnowledgeDbContext db, KnowledgeAccess access,
        Func<CancellationToken, Task<T>> action, CancellationToken ct)
        => RunAsync(db, access.RequireTenant(), Operation.ChangeSource, action, ct);

    internal static Task ChangeSourcesAsync(KnowledgeDbContext db, KnowledgeAccess access,
        Func<CancellationToken, Task> action, CancellationToken ct)
        => ChangeSourcesAsync(db, access, async token =>
        {
            await action(token).ConfigureAwait(false);
            return true;
        }, ct);

    private static Task<T> RunAsync<T>(KnowledgeDbContext db, string tenant, Operation operation,
        Func<CancellationToken, Task<T>> action, CancellationToken ct)
    {
        // A single key also covers answers grounded in several collections. A hash collision
        // only serializes unrelated work. Authorization still uses tenant-filtered EF queries.
        bool shared = operation != Operation.ChangeSource;
        bool writes = operation != Operation.History;
        // SaveChanges flushes the whole context. Never commit or discard unrelated pending edits.
        if (writes && db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Finish pending Knowledge changes before starting another write.");
        bool postgres = db.Database.IsNpgsql();
        var isolation = postgres ? IsolationLevel.ReadCommitted : IsolationLevel.Serializable;
        if (db.Database.CurrentTransaction is { } existing)
        {
            // LocalConnectors owns the import and mapping transaction. Its owner commits or
            // rolls back both contexts. A pre-existing repeatable snapshot could hide a purge.
            if (existing.GetDbTransaction().IsolationLevel != isolation)
                throw new InvalidOperationException("Incompatible isolation level for Knowledge source changes.");
            return ParticipateAsync(db, tenant, shared, action, ct);
        }

        bool started = false;
        return db.Database.CreateExecutionStrategy().ExecuteAsync(async token =>
        {
            // Retry transaction setup only. An uncertain commit must never replay a tracked
            // mutation, duplicate a conversation turn or silently advance a revision twice.
            if (started) throw new InvalidOperationException("Verify the previous Knowledge transaction before retrying.");
            await using var transaction = await db.Database.BeginTransactionAsync(isolation, token).ConfigureAwait(false);
            await LockAsync(db, tenant, shared, token).ConfigureAwait(false);
            started = true;
            try
            {
                var result = await action(token).ConfigureAwait(false);
                await transaction.CommitAsync(token).ConfigureAwait(false);
                return result;
            }
            catch
            {
                // A later SaveChanges on this scoped context must not flush a rolled-back turn.
                if (writes) db.ChangeTracker.Clear();
                throw;
            }
        }, ct);
    }

    private static async Task<T> ParticipateAsync<T>(KnowledgeDbContext db, string tenant, bool shared,
        Func<CancellationToken, Task<T>> action, CancellationToken ct)
    {
        await LockAsync(db, tenant, shared, ct).ConfigureAwait(false);
        return await action(ct).ConfigureAwait(false);
    }

    private static async Task LockAsync(KnowledgeDbContext db, string tenant, bool shared, CancellationToken ct)
    {
        if (!db.Database.IsNpgsql()) return;
        // Read Committed refreshes the snapshot on the first query AFTER waiting.
        if (shared)
            await db.Database.ExecuteSqlAsync(
                $"SELECT pg_advisory_xact_lock_shared(hashtextextended({tenant}, 4713))", ct).ConfigureAwait(false);
        else
            await db.Database.ExecuteSqlAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({tenant}, 4713))", ct).ConfigureAwait(false);
    }
}
