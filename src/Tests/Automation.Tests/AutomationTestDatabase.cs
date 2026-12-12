using Finbuckle.MultiTenant;
using Finbuckle.MultiTenant.Abstractions;
using GhaylAI.Framework.Core.Context;
using GhaylAI.Framework.Shared.Multitenancy;
using GhaylAI.Framework.Shared.Persistence;
using GhaylAI.Modules.Automation.Data;
using GhaylAI.Modules.Automation.Services;
using GhaylAI.Modules.Identity.Contracts.Services;
using GhaylAI.Modules.Knowledge.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Npgsql;
using NSubstitute;

namespace Automation.Tests;

internal sealed class AutomationTestDatabase : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    internal AutomationTestDatabase()
    {
        _connection.Open();
        using var automation = Create("tenant-a");
        automation.Database.EnsureCreated();
        using var knowledge = Knowledge("tenant-a");
        knowledge.GetService<IRelationalDatabaseCreator>().CreateTables();
    }

    internal AutomationDbContext Create(string tenant) => new(new Accessor(tenant),
        new DbContextOptionsBuilder<AutomationDbContext>().UseSqlite(_connection).ReplaceService<IModelCustomizer, UtcModelCustomizer>().Options,
        Settings(), Environment());
    internal static AutomationDbContext CreatePostgres(string connection, SaveChangesInterceptor? interceptor = null)
    {
        var settings = new NpgsqlConnectionStringBuilder(connection);
        if (settings.Host != "127.0.0.1" || settings.Database != "ghayl_automation_idempotency_test")
            throw new InvalidOperationException("Use a disposable loopback ghayl_automation_idempotency_test database.");
        var builder = new DbContextOptionsBuilder<AutomationDbContext>()
            .UseNpgsql(connection, provider => provider.EnableRetryOnFailure());
        if (interceptor is not null) builder.AddInterceptors(interceptor);
        return new(new Accessor("tenant-a"), builder.Options, Settings(), Environment());
    }

    internal KnowledgeDbContext Knowledge(string tenant) => new(new Accessor(tenant),
        new DbContextOptionsBuilder<KnowledgeDbContext>().UseSqlite(_connection).ReplaceService<IModelCustomizer, UtcModelCustomizer>().Options,
        Settings(), Environment());
    private static IOptions<DatabaseOptions> Settings() => Options.Create(new DatabaseOptions { Provider = "postgresql", ConnectionString = string.Empty });
    private static IHostEnvironment Environment()
    {
        var environment = Substitute.For<IHostEnvironment>();
        environment.EnvironmentName.Returns("Production");
        return environment;
    }
    internal static ICurrentUser Caller(string tenant, Guid actor)
    {
        var caller = Substitute.For<ICurrentUser>();
        caller.IsAuthenticated().Returns(true);
        caller.GetTenant().Returns(tenant);
        caller.GetUserId().Returns(actor);
        return caller;
    }
    internal static IUserPermissionService Permissions()
    {
        var permissions = Substitute.For<IUserPermissionService>();
        permissions.HasPermissionAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
        return permissions;
    }
    internal static AutomationAccess Access(AutomationDbContext db, Guid actor, IUserPermissionService? permissions = null) =>
        new(db, Caller(db.TenantInfo!.Id, actor), permissions ?? Permissions());
    public void Dispose() => _connection.Dispose();
    private sealed class Accessor(string tenant) : IMultiTenantContextAccessor<AppTenantInfo>
    {
        public IMultiTenantContext<AppTenantInfo> MultiTenantContext { get; } = new MultiTenantContext<AppTenantInfo>(new AppTenantInfo(tenant, tenant));
        IMultiTenantContext IMultiTenantContextAccessor.MultiTenantContext => MultiTenantContext;
    }
}

public sealed class UtcModelCustomizer(ModelCustomizerDependencies dependencies) : RelationalModelCustomizer(dependencies)
{
    public override void Customize(ModelBuilder modelBuilder, DbContext context)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        base.Customize(modelBuilder, context);
        var converter = new ValueConverter<DateTimeOffset, long>(value => value.UtcTicks, value => new DateTimeOffset(value, TimeSpan.Zero));
        foreach (var property in modelBuilder.Model.GetEntityTypes().SelectMany(type => type.GetProperties())
            .Where(property => (Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType) == typeof(DateTimeOffset))) property.SetValueConverter(converter);
    }
}
