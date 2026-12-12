using Finbuckle.MultiTenant.Abstractions;
using GhaylAI.Framework.Persistence.Context;
using GhaylAI.Framework.Shared.Multitenancy;
using GhaylAI.Framework.Shared.Persistence;
using GhaylAI.Modules.Workflows.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GhaylAI.Modules.Workflows.Data;

public sealed class WorkflowsDbContext(
    IMultiTenantContextAccessor<AppTenantInfo> accessor,
    DbContextOptions<WorkflowsDbContext> options,
    IOptions<DatabaseOptions> settings,
    IHostEnvironment environment) : BaseDbContext(accessor, options, settings, environment)
{
    public const string Schema = "workflows";
    public DbSet<WorkflowDefinition> Definitions => Set<WorkflowDefinition>();
    public DbSet<WorkflowRequest> Requests => Set<WorkflowRequest>();
    public DbSet<WorkflowDecision> Decisions => Set<WorkflowDecision>();
    public DbSet<WorkflowDelegation> Delegations => Set<WorkflowDelegation>();
    public DbSet<WorkflowAttachment> Attachments => Set<WorkflowAttachment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);
        var definitions = modelBuilder.Entity<WorkflowDefinition>();
        definitions.Ignore(x => x.DomainEvents);
        definitions.Property(x => x.StepsJson).HasColumnType("jsonb");
        definitions.HasIndex(x => new { x.TenantId, x.FamilyId, x.Version }).IsUnique();
        definitions.HasIndex(x => new { x.TenantId, x.FamilyId }).HasFilter("\"Active\"").IsUnique();
        var requests = modelBuilder.Entity<WorkflowRequest>();
        requests.Ignore(x => x.DomainEvents);
        requests.Property(x => x.Revision).IsConcurrencyToken();
        requests.HasIndex(x => new { x.TenantId, x.RequesterId });
        requests.HasIndex(x => new { x.TenantId, x.Status });
        requests.HasOne<WorkflowDefinition>().WithMany().HasForeignKey(x => new { x.TenantId, x.VersionId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        var decisions = modelBuilder.Entity<WorkflowDecision>();
        decisions.Ignore(x => x.DomainEvents);
        decisions.HasIndex(x => new { x.TenantId, x.RequestId, x.Revision }).IsUnique();
        decisions.HasOne<WorkflowRequest>().WithMany().HasForeignKey(x => new { x.TenantId, x.RequestId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        var delegations = modelBuilder.Entity<WorkflowDelegation>();
        delegations.Ignore(x => x.DomainEvents);
        delegations.HasIndex(x => new { x.TenantId, x.DelegateId, x.UnitId });
        var attachments = modelBuilder.Entity<WorkflowAttachment>();
        attachments.Ignore(x => x.DomainEvents);
        attachments.HasIndex(x => new { x.TenantId, x.FileId }).IsUnique();
        attachments.HasOne<WorkflowRequest>().WithMany().HasForeignKey(x => new { x.TenantId, x.RequestId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        base.OnModelCreating(modelBuilder);
    }
}
