#nullable enable

using System.Data;
using System.Data.Common;
using System.Runtime.CompilerServices;
using GhaylAI.Modules.Knowledge.Contracts;
using GhaylAI.Modules.Knowledge.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace GhaylAI.Modules.Knowledge.Services;

internal sealed class KnowledgeWorkflowSession : IKnowledgeWorkflowSession
{
    // Direct context calls and DI calls must share the same reservation, including
    // during enlistment callbacks and if someone clears EF's transaction early.
    private static readonly ConditionalWeakTable<KnowledgeDbContext, object> ActiveImports = new();
    private readonly KnowledgeDbContext _db;

    public KnowledgeWorkflowSession(KnowledgeDbContext db)
    {
        ArgumentNullException.ThrowIfNull(db);
        _db = db;
    }

    public void RefreshReadState() => Refresh(_db);

    public ValueTask<IAsyncDisposable> JoinImportAsync(DbTransaction transaction, CancellationToken ct)
        => EnlistAsync(_db, transaction, ct);

    internal static void Refresh(KnowledgeDbContext db)
    {
        ArgumentNullException.ThrowIfNull(db);
        // The adapter has already checked the current actor, tenant and read permission.
        db.ChangeTracker.Clear();
    }

    internal static async ValueTask<IAsyncDisposable> EnlistAsync(
        KnowledgeDbContext db, DbTransaction transaction, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(transaction);
        ct.ThrowIfCancellationRequested();

        var transactionId = Guid.NewGuid();
        var reservation = new object();
        if (!ReferenceEquals(ActiveImports.GetValue(db, _ => reservation), reservation))
        {
            throw new InvalidOperationException("A Knowledge import is already in progress.");
        }

        try
        {
            RequireCompatibleTransaction(db, transaction);
            RequireCleanTracker(db);
            if (db.Database.CurrentTransaction is not null)
            {
                throw new InvalidOperationException("Knowledge already has an active transaction.");
            }

            ct.ThrowIfCancellationRequested();
            var joined = await db.Database.UseTransactionAsync(transaction, transactionId, ct)
                .ConfigureAwait(false);

            // An interceptor may cancel, change the selected transaction or leave pending edits.
            ct.ThrowIfCancellationRequested();
            RequireCleanTracker(db);
            RequireCompatibleTransaction(db, transaction);
            if (joined is null || joined.TransactionId != transactionId ||
                !ReferenceEquals(joined.GetDbTransaction(), transaction) ||
                !ReferenceEquals(db.Database.CurrentTransaction, joined))
            {
                throw new InvalidOperationException("Knowledge could not join the supplied transaction.");
            }

            ct.ThrowIfCancellationRequested();
            return new ImportLease(db, joined);
        }
        catch
        {
            try
            {
                // Only this attempt's non-owning EF wrapper may be released.
                if (db.Database.CurrentTransaction is { } current && current.TransactionId == transactionId)
                {
                    await DetachAsync(db, current).ConfigureAwait(false);
                }
            }
            finally
            {
                ActiveImports.Remove(db);
            }

            throw;
        }
    }

    private static void RequireCleanTracker(KnowledgeDbContext db)
    {
        var tracker = db.ChangeTracker;
        if (!tracker.AutoDetectChangesEnabled)
        {
            tracker.DetectChanges();
        }

        if (tracker.HasChanges())
        {
            throw new InvalidOperationException("Knowledge has pending changes.");
        }
    }

    private static void RequireCompatibleTransaction(KnowledgeDbContext db, DbTransaction transaction)
    {
        if (System.Transactions.Transaction.Current is not null ||
            System.Transactions.TransactionsDatabaseFacadeExtensions.GetEnlistedTransaction(db.Database) is not null)
        {
            throw new InvalidOperationException("Knowledge cannot join alongside an ambient or enlisted transaction.");
        }

        var connection = db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open || !ReferenceEquals(transaction.Connection, connection))
        {
            throw new InvalidOperationException("An active transaction on the shared connection is required.");
        }

        var requiredIsolation = db.Database.ProviderName switch
        {
            "Npgsql.EntityFrameworkCore.PostgreSQL" => IsolationLevel.ReadCommitted,
            "Microsoft.EntityFrameworkCore.Sqlite" => IsolationLevel.Serializable,
            _ => throw new InvalidOperationException("Unsupported Knowledge transaction provider.")
        };

        if (transaction.IsolationLevel != requiredIsolation)
        {
            throw new InvalidOperationException("Incompatible Knowledge transaction isolation.");
        }
    }

    private static async ValueTask DetachAsync(KnowledgeDbContext db, IDbContextTransaction joined)
    {
        if (!ReferenceEquals(db.Database.CurrentTransaction, joined))
        {
            return;
        }

        try
        {
            // UseTransactionAsync created this non-owning wrapper. Dispose only that wrapper.
            await joined.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            if (ReferenceEquals(db.Database.CurrentTransaction, joined))
            {
                await db.Database.UseTransactionAsync(null, CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    private sealed class ImportLease : IAsyncDisposable
    {
        private Func<ValueTask> _release;

        public ImportLease(KnowledgeDbContext context, IDbContextTransaction joined)
        {
            _release = () => ReleaseAsync(context, joined);
        }

        public ValueTask DisposeAsync()
        {
            // Only the first caller receives the closure holding the borrowed context and EF wrapper.
            var release = Interlocked.Exchange(ref _release, static () => ValueTask.CompletedTask);
            return release();
        }

        private static async ValueTask ReleaseAsync(KnowledgeDbContext context, IDbContextTransaction joined)
        {
            try
            {
                if (context.Database.CurrentTransaction is { } current && !ReferenceEquals(current, joined))
                {
                    return;
                }

                try
                {
                    // Discard even accepted entries after an owner rollback.
                    context.ChangeTracker.Clear();
                }
                finally
                {
                    await DetachAsync(context, joined).ConfigureAwait(false);
                }
            }
            finally
            {
                ActiveImports.Remove(context);
            }
        }
    }
}
