using Finbuckle.MultiTenant.Abstractions;
using GhaylAI.Framework.Persistence.Context;
using GhaylAI.Framework.Shared.Multitenancy;
using GhaylAI.Framework.Shared.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GhaylAI.Modules.Automation.Data;

public sealed class AutomationDbContext(IMultiTenantContextAccessor<AppTenantInfo> accessor,
    DbContextOptions<AutomationDbContext> options, IOptions<DatabaseOptions> settings, IHostEnvironment environment)
    : BaseDbContext(accessor, options, settings, environment)
{
    public const string Schema = "automation";
    public DbSet<AutomationWorkflow> Workflows => Set<AutomationWorkflow>();
    public DbSet<AutomationRun> Runs => Set<AutomationRun>();
    public DbSet<LocalConnector> Connectors => Set<LocalConnector>();
    public DbSet<ConnectorFile> ConnectorFiles => Set<ConnectorFile>();
    public DbSet<ConnectorSync> Syncs => Set<ConnectorSync>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);
        var workflow = modelBuilder.Entity<AutomationWorkflow>();
        workflow.Property(x => x.Name).HasMaxLength(160);
        workflow.Property(x => x.Revision).IsConcurrencyToken();
        workflow.HasIndex(x => new { x.TenantId, x.OwnerId });
        var runs = modelBuilder.Entity<AutomationRun>();
        runs.Property(x => x.WorkflowName).HasMaxLength(160);
        runs.Property(x => x.Status).HasMaxLength(24);
        runs.HasIndex(x => new { x.TenantId, x.OwnerId, x.WorkflowId });
        runs.HasOne<AutomationWorkflow>().WithMany().HasForeignKey(x => new { x.TenantId, x.WorkflowId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Cascade);
        var connectors = modelBuilder.Entity<LocalConnector>();
        connectors.Property(x => x.Name).HasMaxLength(160);
        connectors.Property(x => x.SourceId).HasMaxLength(80);
        connectors.Property(x => x.LastStatus).HasMaxLength(24);
        connectors.Property(x => x.Revision).IsConcurrencyToken();
        connectors.HasIndex(x => new { x.TenantId, x.SourceId, x.CollectionId }).IsUnique();
        var files = modelBuilder.Entity<ConnectorFile>();
        files.Property(x => x.RelativePath).HasMaxLength(1024);
        files.Property(x => x.ContentHash).HasMaxLength(64);
        files.HasIndex(x => new { x.TenantId, x.ConnectorId, x.RelativePath }).IsUnique();
        files.HasOne<LocalConnector>().WithMany().HasForeignKey(x => new { x.TenantId, x.ConnectorId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Cascade);
        var syncs = modelBuilder.Entity<ConnectorSync>();
        syncs.Property(x => x.Status).HasMaxLength(24);
        syncs.Property(x => x.ErrorCode).HasMaxLength(80);
        syncs.Property(x => x.FailedRelativePath).HasMaxLength(1024);
        syncs.HasIndex(x => new { x.TenantId, x.ConnectorId });
        syncs.HasOne<LocalConnector>().WithMany().HasForeignKey(x => new { x.TenantId, x.ConnectorId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Cascade);
        base.OnModelCreating(modelBuilder);
    }
}
