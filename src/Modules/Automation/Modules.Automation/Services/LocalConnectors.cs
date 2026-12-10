using System.Security.Cryptography;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Automation.Contracts;
using GhaylAI.Modules.Automation.Data;
using GhaylAI.Modules.Knowledge.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;

namespace GhaylAI.Modules.Automation.Services;

public sealed class LocalConnectors(AutomationDbContext db, KnowledgeDbContext knowledgeDb, AutomationAccess access,
    IAutomationKnowledge knowledge, LocalSourcePolicy sources, AutomationConcurrency concurrency,
    IOptions<AutomationOptions> options, TimeProvider clock)
{
    public async Task<IReadOnlyList<SourceDto>> ListSourcesAsync(CancellationToken ct)
    {
        await access.RequireAsync(AutomationPermissions.Connectors, ct).ConfigureAwait(false);
        return sources.List(access.RequireTenant());
    }

    public async Task<IReadOnlyList<ConnectorDto>> ListAsync(CancellationToken ct)
    {
        await access.RequireAsync(AutomationPermissions.Connectors, ct).ConfigureAwait(false);
        return (await Owned().AsNoTracking().OrderBy(c => c.Name).Take(100).ToArrayAsync(ct).ConfigureAwait(false)).Select(ToDto).ToArray();
    }

    public async Task<ConnectorDto> SaveAsync(Guid? id, ConnectorRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await access.RequireAsync(AutomationPermissions.Connectors, ct).ConfigureAwait(false);
        string name = AutomationErrors.Text(request.Name, 160);
        _ = sources.Resolve(access.RequireTenant(), request.SourceId);
        await knowledge.EnsureCollectionAsync(request.CollectionId, true, ct).ConfigureAwait(false);
        var connector = id.HasValue ? await RequireAsync(id.Value, ct).ConfigureAwait(false)
            : new LocalConnector { TenantId = access.RequireTenant(), OwnerId = access.Actor, SourceId = request.SourceId, CollectionId = request.CollectionId };
        if (id.HasValue)
        {
            if (request.Revision != connector.Revision) throw AutomationErrors.Conflict("automation_revision_changed");
            if (request.SourceId != connector.SourceId || request.CollectionId != connector.CollectionId)
                throw AutomationErrors.Invalid("automation_connector_scope_immutable");
            await EnsureNotRunningAsync(connector.Id, ct).ConfigureAwait(false);
            connector.Revision++;
        }
        else
        {
            if (await db.Connectors.AnyAsync(c => c.SourceId == request.SourceId && c.CollectionId == request.CollectionId, ct).ConfigureAwait(false))
                throw AutomationErrors.Conflict("automation_connector_exists");
            db.Connectors.Add(connector);
        }
        connector.Name = name;
        await SaveChangesAsync(ct).ConfigureAwait(false);
        return ToDto(connector);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        await access.RequireAsync(AutomationPermissions.Connectors, ct).ConfigureAwait(false);
        var connector = await RequireAsync(id, ct).ConfigureAwait(false);
        await EnsureNotRunningAsync(id, ct).ConfigureAwait(false);
        db.Connectors.Remove(connector);
        await SaveChangesAsync(ct).ConfigureAwait(false);
        // Imported knowledge remains in the owned collection. Deletion never modifies the source filesystem.
    }

    public async Task<IReadOnlyList<ConnectorSyncDto>> HistoryAsync(Guid id, CancellationToken ct)
    {
        await access.RequireAsync(AutomationPermissions.Connectors, ct).ConfigureAwait(false);
        await RequireAsync(id, ct).ConfigureAwait(false);
        return (await db.Syncs.AsNoTracking().Where(s => s.ConnectorId == id).OrderByDescending(s => s.StartedOnUtc)
            .Take(50).ToArrayAsync(ct).ConfigureAwait(false)).Select(ToDto).ToArray();
    }

    public async Task<ConnectorSyncDto> SyncAsync(Guid id, CancellationToken ct)
    {
        await access.RequireAsync(AutomationPermissions.Connectors, ct).ConfigureAwait(false);
        var connector = await RequireAsync(id, ct).ConfigureAwait(false);
        await knowledge.EnsureCollectionAsync(connector.CollectionId, true, ct).ConfigureAwait(false);
        await EnsureNotRunningAsync(id, ct).ConfigureAwait(false);
        if (!await concurrency.TrySyncAsync(ct).ConfigureAwait(false)) throw AutomationErrors.Conflict("automation_busy");
        try { return await ExecuteSyncAsync(connector, ct).ConfigureAwait(false); }
        finally { concurrency.ReleaseSync(); }
    }

    private async Task<ConnectorSyncDto> ExecuteSyncAsync(LocalConnector connector, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(TimeoutSeconds));
        connector.Revision++;
        connector.LastStatus = "running";
        var sync = new ConnectorSync { TenantId = access.RequireTenant(), ConnectorId = connector.Id, StartedOnUtc = clock.GetUtcNow() };
        db.Syncs.Add(sync);
        // Optimistic revision claims the connector across API instances before any file is imported.
        await SaveChangesAsync(ct).ConfigureAwait(false);
        try
        {
            var files = sources.Scan(access.RequireTenant(), connector.SourceId, timeout.Token);
            var mappings = await db.ConnectorFiles.Where(f => f.ConnectorId == connector.Id)
                .ToArrayAsync(timeout.Token).ConfigureAwait(false);
            Dictionary<string, ConnectorFile> known;
            try
            {
                known = mappings.ToDictionary(mapping => mapping.RelativePath, StringComparer.OrdinalIgnoreCase);
            }
            catch (ArgumentException)
            {
                throw AutomationErrors.Conflict("automation_source_duplicate_path");
            }
            var present = files.Select(f => f.RelativePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
            sync.Missing = known.Keys.Count(path => !present.Contains(path));
            foreach (var file in files)
            {
                sync.FailedRelativePath = file.RelativePath;
                await access.RequireAsync(AutomationPermissions.Connectors, timeout.Token).ConfigureAwait(false);
                await knowledge.EnsureCollectionAsync(connector.CollectionId, true, timeout.Token).ConfigureAwait(false);
                byte[] bytes = await sources.ReadAsync(access.RequireTenant(), connector.SourceId, file, timeout.Token).ConfigureAwait(false);
                string hash = Convert.ToHexString(SHA256.HashData(bytes));
                known.TryGetValue(file.RelativePath, out var mapping);
                Guid? documentId = mapping?.DocumentId;
                bool current = false;
                if (mapping is not null)
                {
                    try
                    {
                        var document = await knowledge.ReadDocumentAsync(mapping.DocumentId, null, timeout.Token).ConfigureAwait(false);
                        current = document.Version == mapping.DocumentVersion;
                    }
                    catch (NotFoundException) { documentId = null; }
                }
                if (mapping is not null && mapping.ContentHash == hash && current) { sync.Unchanged++; continue; }
                await ImportAsync(connector, file, bytes, hash, mapping, documentId, timeout.Token).ConfigureAwait(false);
                if (documentId.HasValue) sync.Updated++; else sync.Imported++;
            }
            sync.Status = "completed";
            sync.FailedRelativePath = null;
        }
        catch (OperationCanceledException) { sync.Status = "cancelled"; sync.ErrorCode = "automation_cancelled"; }
        catch (Exception error) when (error is CustomException or IOException or UnauthorizedAccessException or DbUpdateException)
        {
            sync.Status = "failed";
            sync.ErrorCode = error is CustomException custom && custom.Message.StartsWith("automation_", StringComparison.Ordinal)
                ? custom.Message : KnowledgeWorkflows.ErrorCode(error);
        }
        sync.CompletedOnUtc = clock.GetUtcNow();
        connector.LastSyncedOnUtc = sync.CompletedOnUtc;
        connector.LastStatus = sync.Status;
        using var saveTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await SaveChangesAsync(saveTimeout.Token).ConfigureAwait(false);
        return ToDto(sync);
    }

    private async Task ImportAsync(LocalConnector connector, ApprovedSourceFile file, byte[] bytes, string hash,
        ConnectorFile? mapping, Guid? documentId, CancellationToken ct)
    {
        // Both contexts use the platform's scoped connection. Import and source mapping commit together,
        // so retrying after a crash cannot create a second document for an already imported path.
        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        await knowledgeDb.Database.UseTransactionAsync(transaction.GetDbTransaction(), ct).ConfigureAwait(false);
        ConnectorFile? tracked = mapping;
        try
        {
            using var stream = new MemoryStream(bytes, false);
            var document = await knowledge.ImportAsync(connector.CollectionId, stream, Path.GetFileName(file.FullPath), documentId, ct).ConfigureAwait(false);
            if (tracked is null)
            {
                tracked = new ConnectorFile { TenantId = access.RequireTenant(), ConnectorId = connector.Id };
                db.ConnectorFiles.Add(tracked);
            }
            tracked.RelativePath = file.RelativePath;
            tracked.DocumentId = document.Id;
            tracked.DocumentVersion = document.Version;
            tracked.ContentHash = hash;
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            using var rollbackTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await transaction.RollbackAsync(rollbackTimeout.Token).ConfigureAwait(false);
            if (tracked is not null) db.Entry(tracked).State = EntityState.Detached;
            throw;
        }
        finally { await knowledgeDb.Database.UseTransactionAsync(null, CancellationToken.None).ConfigureAwait(false); }
    }

    private IQueryable<LocalConnector> Owned()
    {
        string tenant = access.RequireTenant();
        return db.Connectors.Where(c => c.TenantId == tenant && c.OwnerId == access.Actor);
    }
    private async Task<LocalConnector> RequireAsync(Guid id, CancellationToken ct) =>
        await Owned().SingleOrDefaultAsync(c => c.Id == id, ct).ConfigureAwait(false) ?? throw new NotFoundException();
    private async Task EnsureNotRunningAsync(Guid id, CancellationToken ct)
    {
        if (await db.Syncs.AnyAsync(s => s.ConnectorId == id && s.Status == "running" &&
            s.StartedOnUtc > clock.GetUtcNow().AddSeconds(-TimeoutSeconds - 30), ct).ConfigureAwait(false))
            throw AutomationErrors.Conflict("automation_connector_running");
    }
    private int TimeoutSeconds => Math.Clamp(options.Value.ExecutionTimeoutSeconds, 10, 600);
    private static ConnectorDto ToDto(LocalConnector c) => new(c.Id, c.Name, c.SourceId, c.CollectionId, c.Revision, c.LastSyncedOnUtc, c.LastStatus);
    private ConnectorSyncDto ToDto(ConnectorSync s) => new(s.Id, s.ConnectorId,
        s.Status == "running" && s.StartedOnUtc < clock.GetUtcNow().AddSeconds(-TimeoutSeconds - 30) ? "interrupted" : s.Status,
        s.StartedOnUtc, s.CompletedOnUtc, s.Imported, s.Updated, s.Unchanged, s.Missing, s.ErrorCode, s.FailedRelativePath);
    private async Task SaveChangesAsync(CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct).ConfigureAwait(false); }
        catch (DbUpdateException) { throw AutomationErrors.Conflict("automation_revision_changed"); }
    }
}
