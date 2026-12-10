using Finbuckle.MultiTenant;
using Finbuckle.MultiTenant.Abstractions;
using GhaylAI.Framework.Persistence;
using GhaylAI.Framework.Shared.Multitenancy;
using GhaylAI.Framework.Storage;
using GhaylAI.Modules.Files.Contracts.v1.DTOs;
using GhaylAI.Modules.Files.Data;
using GhaylAI.Modules.Files.Domain;
using GhaylAI.Modules.Files.Services;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GhaylAI.Modules.Files.Jobs;

/// <summary>
/// Upgrade step for legacy keys. Scan available public rows in bounded keyset pages, including
/// soft-deleted rows for restore. Recheck eligibility and the registered owner policy under the
/// file lock before copying. Rows needing operator review stay in place and remain candidates
/// for a later startup after remediation. Storage and database failures still trigger retries.
/// This job does not secure existing legacy locations or revoke earlier public URLs.
/// </summary>
public sealed partial class MigrateLegacyPublicFileKeysJob(
    IServiceScopeFactory scopeFactory,
    IOptions<FilesOptions> options,
    ILogger<MigrateLegacyPublicFileKeysJob> logger)
{
    private readonly int _batchSize = Math.Clamp(options.Value.LegacyKeyMigrationBatchSize, 1, 1000);

    private enum Outcome { Unchanged, Blocked, Moved, Failed }

    [AutomaticRetry(Attempts = 3, DelaysInSeconds = [60, 300, 1800])]
    [DisableConcurrentExecution(timeoutInSeconds: 600)]
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<AppTenantInfo> tenants;
        using (var scope = scopeFactory.CreateScope())
        {
            var tenantStore = scope.ServiceProvider.GetRequiredService<IMultiTenantStore<AppTenantInfo>>();
            tenants = (await tenantStore.GetAllAsync().ConfigureAwait(false)).MaterializeTenants();
        }

        var moved = 0;
        var failed = 0;
        foreach (var tenant in tenants)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (tenantMoved, tenantFailed) = await MigrateTenantAsync(tenant, cancellationToken).ConfigureAwait(false);
            moved += tenantMoved;
            failed += tenantFailed;
        }

        if (moved > 0)
        {
            LogMigrated(logger, moved, tenants.Count);
        }

        if (failed > 0)
        {
            // Surfaces to Hangfire so it retries with backoff; everything that did move stays moved.
            throw new InvalidOperationException(
                $"Legacy public-key migration left {failed} file(s) or tenant(s) unmigrated; see the preceding errors.");
        }
    }

    private async Task<(int Moved, int Failed)> MigrateTenantAsync(AppTenantInfo tenant, CancellationToken cancellationToken)
    {
        var moved = 0;
        var failed = 0;
        var blocked = 0;
        Guid? lastId = null;
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                // One scope per page. The tenant context goes on before anything resolves FilesDbContext:
                // BaseDbContext captures the tenant (and its connection string) at construction.
                using var scope = scopeFactory.CreateScope();
                scope.ServiceProvider.GetRequiredService<IMultiTenantContextSetter>()
                    .MultiTenantContext = new MultiTenantContext<AppTenantInfo>(tenant);
                var db = scope.ServiceProvider.GetRequiredService<FilesDbContext>();
                var relocator = scope.ServiceProvider.GetRequiredService<FileStorageRelocator>();

                var page = await LegacyPublicIdsAsync(db, lastId, cancellationToken).ConfigureAwait(false);
                if (page.Count == 0)
                {
                    break;
                }

                var policies = scope.ServiceProvider.GetRequiredService<FileAccessPolicyRegistry>();
                foreach (var id in page)
                {
                    var outcome = await TryRelocateAsync(relocator, policies, id, tenant.Id, cancellationToken).ConfigureAwait(false);
                    switch (outcome)
                    {
                        case Outcome.Moved: moved++; break;
                        case Outcome.Blocked: blocked++; break;
                        case Outcome.Failed: failed++; break;
                        case Outcome.Unchanged: break;
                        default: throw new InvalidOperationException("Unexpected legacy migration outcome.");
                    }
                }

                // Advance even when every row on the page needs review or failed.
                lastId = page[^1];
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // One tenant's database being unreachable must not keep the other tenants' files unmigrated.
            LogTenantFailed(logger, tenant.Id, ex.GetType().Name);
            failed++;
        }

        if (blocked > 0) LogBlocked(logger, tenant.Id, blocked);
        return (moved, failed);
    }

    // These four predicates are the filter of IX_FileAsset_LegacyKey (Visibility = 0, Status = 1), so
    // PostgreSQL can answer this from that (normally empty) partial index. Soft-deleted files are included, since a
    // restore must bring back a working public URL; the tenant filter stays on. Pending uploads are left
    // to FinalizeUpload, which relocates them when they complete.
    private Task<List<Guid>> LegacyPublicIdsAsync(FilesDbContext db, Guid? lastId, CancellationToken ct)
    {
        var query = db.FileAssets
            .IgnoreQueryFilters([QueryFilters.SoftDelete])
            .AsNoTracking()
            .Where(f => !EF.Functions.Like(f.StorageKey, StorageVisibilityRoot.Public + "%")
                && !EF.Functions.Like(f.StorageKey, StorageVisibilityRoot.Private + "%")
                && f.Visibility == Visibility.Public
                && f.Status == FileAssetStatus.Available);

        if (lastId is { } after)
        {
            query = query.Where(f => f.Id > after);
        }

        return query
            .OrderBy(f => f.Id)
            .Select(f => f.Id)
            .Take(_batchSize)
            .ToListAsync(ct);
    }

    private async Task<Outcome> TryRelocateAsync(
        FileStorageRelocator relocator, FileAccessPolicyRegistry policies, Guid fileAssetId, string? tenantId,
        CancellationToken cancellationToken)
    {
        try
        {
            var outcome = Outcome.Unchanged;
            var result = await relocator.ApplyAsync(fileAssetId, asset =>
            {
                // Each execution-strategy attempt reads the current row under the same lock as the copy.
                outcome = Outcome.Unchanged;
                if (asset.Visibility != Visibility.Public || asset.Status != FileAssetStatus.Available ||
                    StorageKeyBuilder.IsUnderVisibilityRoot(asset.StorageKey, Visibility.Public) ||
                    StorageKeyBuilder.IsUnderVisibilityRoot(asset.StorageKey, Visibility.Private))
                    return false;

                if (string.IsNullOrWhiteSpace(asset.OwnerType) ||
                    policies.Resolve(asset.OwnerType) is not { RequiresPrivateFiles: false })
                {
                    outcome = Outcome.Blocked;
                    return false;
                }

                outcome = Outcome.Moved;
                return true;
            }, cancellationToken).ConfigureAwait(false);
            return result is null ? Outcome.Unchanged : outcome;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogFileFailed(logger, fileAssetId, tenantId, ex.GetType().Name);
            return Outcome.Failed;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "[Files] tenant {TenantId} has {Count} legacy public file(s) blocked by owner policy. Review existing storage before cutover.")]
    private static partial void LogBlocked(ILogger logger, string? tenantId, int count);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "[Files] moved {Count} legacy public file(s) under public/ across {TenantCount} tenant(s)")]
    private static partial void LogMigrated(ILogger logger, int count, int tenantCount);

    [LoggerMessage(Level = LogLevel.Error,
        Message = "[Files] legacy public-key migration failed for tenant {TenantId} ({ErrorType}). The job is retried")]
    private static partial void LogTenantFailed(ILogger logger, string? tenantId, string errorType);

    [LoggerMessage(Level = LogLevel.Error,
        Message = "[Files] could not move legacy public file {FileAssetId} (tenant {TenantId}) ({ErrorType}). The job is retried")]
    private static partial void LogFileFailed(ILogger logger, Guid fileAssetId, string? tenantId, string errorType);
}
