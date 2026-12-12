using Finbuckle.MultiTenant;
using Finbuckle.MultiTenant.Abstractions;
using GhaylAI.Framework.Shared.Multitenancy;
using GhaylAI.Framework.Shared.Persistence;
using GhaylAI.Modules.Automation.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;

namespace GhaylAI.Api.Design;

/// <summary>Builds the migration model without starting the API or contacting a database.</summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1812", Justification = "EF Core tools instantiate IDesignTimeDbContextFactory implementations through reflection.")]
internal sealed class AutomationDesignTimeFactory : IDesignTimeDbContextFactory<AutomationDbContext>
{
    public AutomationDbContext CreateDbContext(string[] args)
    {
        const string connection = "Host=localhost;Database=ghaylai;Username=ghaylai";
        var options = new DbContextOptionsBuilder<AutomationDbContext>()
            .UseNpgsql(connection, postgres => postgres.MigrationsAssembly("GhaylAI.Migrations.PostgreSQL"))
            .Options;
        return new AutomationDbContext(new DesignTenantAccessor(), options,
            Options.Create(new DatabaseOptions
            {
                Provider = "POSTGRESQL", ConnectionString = connection,
                MigrationsAssembly = "GhaylAI.Migrations.PostgreSQL",
            }), new DesignEnvironment());
    }

    private sealed class DesignTenantAccessor : IMultiTenantContextAccessor<AppTenantInfo>
    {
        public IMultiTenantContext<AppTenantInfo> MultiTenantContext { get; } =
            new MultiTenantContext<AppTenantInfo>(new AppTenantInfo("design", "design"));
        IMultiTenantContext IMultiTenantContextAccessor.MultiTenantContext => MultiTenantContext;
    }

    private sealed class DesignEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Production";
        public string ApplicationName { get; set; } = "GhaylAI.Api";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
