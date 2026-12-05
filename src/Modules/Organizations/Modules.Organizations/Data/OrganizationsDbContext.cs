using Finbuckle.MultiTenant.Abstractions;
using GhaylAI.Framework.Persistence.Context;
using GhaylAI.Framework.Shared.Multitenancy;
using GhaylAI.Framework.Shared.Persistence;
using GhaylAI.Modules.Organizations.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GhaylAI.Modules.Organizations.Data;

public sealed class OrganizationsDbContext(
    IMultiTenantContextAccessor<AppTenantInfo> accessor,
    DbContextOptions<OrganizationsDbContext> options,
    IOptions<DatabaseOptions> settings,
    IHostEnvironment environment) : BaseDbContext(accessor, options, settings, environment)
{
    public const string Schema = "organizations";
    public DbSet<OrganizationUnitType> UnitTypes => Set<OrganizationUnitType>();
    public DbSet<OrganizationUnit> Units => Set<OrganizationUnit>();
    public DbSet<OrganizationMembership> Memberships => Set<OrganizationMembership>();
    public DbSet<OrganizationScopeGrant> Grants => Set<OrganizationScopeGrant>();
    public DbSet<OrganizationChange> History => Set<OrganizationChange>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);
        var types = modelBuilder.Entity<OrganizationUnitType>();
        types.Ignore(x => x.DomainEvents);
        var units = modelBuilder.Entity<OrganizationUnit>();
        units.Ignore(x => x.DomainEvents);
        var members = modelBuilder.Entity<OrganizationMembership>();
        members.Ignore(x => x.DomainEvents);
        var grants = modelBuilder.Entity<OrganizationScopeGrant>();
        grants.Ignore(x => x.DomainEvents);
        var changes = modelBuilder.Entity<OrganizationChange>();
        changes.Ignore(x => x.DomainEvents);
        types.HasIndex(x => new { x.TenantId, x.Name }).IsUnique();
        units.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
        units.HasOne<OrganizationUnitType>().WithMany().HasForeignKey(x => new { x.TenantId, x.TypeId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        units.HasOne<OrganizationUnit>().WithMany().HasForeignKey(x => new { x.TenantId, x.ParentId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        members.HasOne<OrganizationUnit>().WithMany().HasForeignKey(x => new { x.TenantId, x.OrganizationUnitId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        grants.HasOne<OrganizationUnit>().WithMany().HasForeignKey(x => new { x.TenantId, x.OrganizationUnitId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        changes.HasOne<OrganizationUnit>().WithMany().HasForeignKey(x => new { x.TenantId, x.OrganizationUnitId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        members.HasIndex(x => new { x.TenantId, x.UserId });
        grants.HasIndex(x => new { x.TenantId, x.UserId, x.Permission });
        base.OnModelCreating(modelBuilder);
    }
}
