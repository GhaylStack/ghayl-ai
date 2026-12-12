using Finbuckle.MultiTenant;
using Finbuckle.MultiTenant.Abstractions;
using GhaylAI.Framework.Core.Context;
using GhaylAI.Framework.Shared.Multitenancy;
using GhaylAI.Framework.Shared.Persistence;
using GhaylAI.Modules.Identity.Contracts.DTOs;
using GhaylAI.Modules.Identity.Contracts.Services;
using GhaylAI.Modules.Knowledge;
using GhaylAI.Modules.Knowledge.Data;
using GhaylAI.Modules.Knowledge.Domain;
using GhaylAI.Modules.Knowledge.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Knowledge.Tests;

internal sealed class KnowledgeTestDatabase : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    internal KnowledgeTestDatabase()
    {
        _connection.Open();
        using var db = Create("tenant-a");
        db.Database.EnsureCreated();
    }

    internal KnowledgeDbContext Create(string tenant)
    {
        var accessor = new TenantAccessor(tenant);
        var environment = Substitute.For<IHostEnvironment>();
        environment.EnvironmentName.Returns("Production");
        return new KnowledgeDbContext(accessor, new DbContextOptionsBuilder<KnowledgeDbContext>().UseSqlite(_connection)
            .ReplaceService<IModelCustomizer, SqliteUtcModelCustomizer>().Options,
            Options.Create(new DatabaseOptions { Provider = "postgresql", ConnectionString = string.Empty }), environment);
    }

    internal static KnowledgeDbContext CreatePostgres(string connection, SaveChangesInterceptor? interceptor = null)
    {
        var settings = new Npgsql.NpgsqlConnectionStringBuilder(connection);
        if (settings.Host != "127.0.0.1" || settings.Database != "ghayl_ordering_test")
            throw new InvalidOperationException("Use a disposable loopback ghayl_ordering_test database.");
        var builder = new DbContextOptionsBuilder<KnowledgeDbContext>()
            .UseNpgsql(connection, provider => provider.EnableRetryOnFailure());
        if (interceptor is not null) builder.AddInterceptors(interceptor);
        return new KnowledgeDbContext(new TenantAccessor("tenant-a"), builder.Options,
            Options.Create(new DatabaseOptions { Provider = "postgresql", ConnectionString = string.Empty }),
            Substitute.For<IHostEnvironment>());
    }

    internal static IUserPermissionService MeetingPermissions(Guid actor)
    {
        var permissions = Substitute.For<IUserPermissionService>();
        permissions.HasCurrentPermissionAsync(actor.ToString("D"), KnowledgePermissions.Manage, Arg.Any<CancellationToken>()).Returns(true);
        return permissions;
    }

    internal static ICurrentUser Caller(string tenant, Guid actor)
    {
        var caller = Substitute.For<ICurrentUser>();
        caller.IsAuthenticated().Returns(true);
        caller.GetTenant().Returns(tenant);
        caller.GetUserId().Returns(actor);
        return caller;
    }

    internal static KnowledgeDocuments Documents(KnowledgeDbContext db, Guid actor) =>
        new(db, new KnowledgeAccess(db, Caller(db.TenantInfo!.Id, actor)), new DocumentExtractor(Options.Create(new KnowledgeOptions())), TimeProvider.System);

    internal static KnowledgeCollections Collections(KnowledgeDbContext db, Guid actor)
    {
        var profiles = Substitute.For<IUserProfileService>();
        profiles.GetAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(c => new UserDto { Id = c.ArgAt<string>(0), IsActive = true });
        return new(db, new KnowledgeAccess(db, Caller(db.TenantInfo!.Id, actor)), profiles, TimeProvider.System);
    }

    internal static async Task<Guid> SeedAsync(KnowledgeDbContext db, Guid owner, string text, string visibility = "private", Guid? reader = null)
    {
        var collection = new KnowledgeCollectionRecord { TenantId = db.TenantInfo!.Id, Name = "Policies", OwnerId = owner, Visibility = visibility };
        db.Collections.Add(collection);
        if (reader is { } readerId) db.Members.Add(new KnowledgeCollectionMember { TenantId = db.TenantInfo.Id, CollectionId = collection.Id, UserId = readerId });
        await db.SaveChangesAsync();
        await Documents(db, owner).AddTextAsync(collection.Id, new("Records policy", text), CancellationToken.None);
        return collection.Id;
    }

    public void Dispose() => _connection.Dispose();

    private sealed class TenantAccessor(string tenant) : IMultiTenantContextAccessor<AppTenantInfo>
    {
        public IMultiTenantContext<AppTenantInfo> MultiTenantContext { get; } =
            new MultiTenantContext<AppTenantInfo>(new AppTenantInfo(tenant, tenant));

        IMultiTenantContext IMultiTenantContextAccessor.MultiTenantContext => MultiTenantContext;
    }

}

// Public for EF's service activation. SQLite lacks PostgreSQL's native DateTimeOffset ordering.
public sealed class SqliteUtcModelCustomizer(ModelCustomizerDependencies dependencies) : RelationalModelCustomizer(dependencies)
{
    public override void Customize(ModelBuilder modelBuilder, DbContext context)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        base.Customize(modelBuilder, context);
        var converter = new ValueConverter<DateTimeOffset, long>(value => value.UtcTicks, value => new DateTimeOffset(value, TimeSpan.Zero));
        foreach (var property in modelBuilder.Model.GetEntityTypes().SelectMany(type => type.GetProperties())
            .Where(property => property.ClrType == typeof(DateTimeOffset)))
            property.SetValueConverter(converter);
    }
}

