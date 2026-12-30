using System.Diagnostics;
using System.Security.Claims;
using Finbuckle.MultiTenant;
using Finbuckle.MultiTenant.Abstractions;
using GhaylAI.Framework.Core.Context;
using GhaylAI.Framework.Shared.Multitenancy;
using GhaylAI.Framework.Shared.Storage;
using GhaylAI.Framework.Web.Exceptions;
using GhaylAI.Framework.Web.Localization;
using GhaylAI.Modules.Automation;
using GhaylAI.Modules.Automation.Data;
using GhaylAI.Modules.Identity.Contracts.DTOs;
using GhaylAI.Modules.Identity.Contracts.Services;
using GhaylAI.Modules.Knowledge;
using GhaylAI.Modules.Knowledge.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Automation.Tests;

// A fresh host, SQLite store and operator-owned directory for each case.
// Both product modules supply all their services, including retrieval and localization.
internal sealed class AutomationFailureFixture : IDisposable
{
    internal const string Tenant = "l1-tenant";
    internal static readonly Guid Owner = new("37000000-0000-4000-8000-000000000001");
    internal DirectoryInfo Root { get; } = Directory.CreateTempSubdirectory("ghayl-l1-");
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly IHost _host;
    private readonly IServiceScope _scope;
    private readonly LocalIdentity _operator = new();

    internal AutomationFailureFixture()
    {
        _connection.Open();
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        new KnowledgeModule().ConfigureServices(builder);
        new AutomationModule().ConfigureServices(builder);
        var services = builder.Services;
        services.AddLogging();
        services.AddMetrics();
        services.AddSingleton(_ => new DiagnosticListener("Microsoft.AspNetCore"));
        services.AddSingleton<DiagnosticSource>(sp => sp.GetRequiredService<DiagnosticListener>());
        services.AddHeroLocalization(builder.Configuration);
        services.AddExceptionHandler<GlobalExceptionHandler>();
        services.AddProblemDetails();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IMultiTenantContextAccessor<AppTenantInfo>>(_operator);
        services.AddSingleton<ICurrentUser>(_operator);
        services.AddSingleton<IUserPermissionService>(_operator);
        services.AddSingleton<IUserProfileService>(_operator);
        services.AddSingleton(OptionsFor<AutomationDbContext>());
        services.AddSingleton(OptionsFor<KnowledgeDbContext>());
        services.Configure<AutomationOptions>(options =>
        {
            options.AllowedRoots = [Root.FullName];
            options.LocalSources =
            [
                new() { Id = "files", Path = Root.FullName, TenantIds = [Tenant] },
                new() { Id = "other", Path = Root.FullName, TenantIds = [Tenant] },
                new() { Id = "denied", Path = Root.FullName, TenantIds = ["elsewhere"] },
                new() { Id = "relative", Path = "relative", TenantIds = [Tenant] },
                new() { Id = "missing", Path = Path.Combine(Root.FullName, "absent"), TenantIds = [Tenant] },
            ];
            options.MaxFilesPerSync = 1;
            options.MaxDirectoryDepth = 0;
            options.MaxTotalBytesPerSync = 32;
        });
        _host = builder.Build();
        _scope = NewScope();
        Get<AutomationDbContext>().Database.EnsureCreated();
        Get<KnowledgeDbContext>().GetService<IRelationalDatabaseCreator>().CreateTables();
    }

    private DbContextOptions<T> OptionsFor<T>() where T : DbContext =>
        new DbContextOptionsBuilder<T>().UseSqlite(_connection).ReplaceService<IModelCustomizer, UtcModelCustomizer>().Options;

    internal IServiceScope NewScope() => _host.Services.CreateScope();
    internal void GrantAsk() => _operator.GrantAsk();
    internal T Get<T>() where T : notnull => _scope.ServiceProvider.GetRequiredService<T>();
    internal IServiceProvider Services => _host.Services;

    public void Dispose()
    {
        _scope.Dispose();
        _host.Dispose();
        _connection.Dispose();
        Root.Delete(recursive: true);
    }

    // The test host has one local principal with explicit claims and no profile directory.
    // A request for profile data would be an unexpected side effect of the owner-only operations.
    private sealed class LocalIdentity : IMultiTenantContextAccessor<AppTenantInfo>, ICurrentUser,
        IUserPermissionService, IUserProfileService
    {
        private readonly ClaimsIdentity _actor = new(
        [
            new Claim(ClaimTypes.NameIdentifier, Owner.ToString()), new Claim("tenant", Tenant),
            new Claim("grant", AutomationPermissions.Read), new Claim("grant", AutomationPermissions.Manage),
            new Claim("grant", AutomationPermissions.Execute), new Claim("grant", AutomationPermissions.Connectors),
            new Claim("grant", KnowledgePermissions.Read), new Claim("grant", KnowledgePermissions.Manage),
        ], "local");

        public IMultiTenantContext<AppTenantInfo> MultiTenantContext { get; } =
            new MultiTenantContext<AppTenantInfo>(new AppTenantInfo(Tenant, Tenant));
        IMultiTenantContext IMultiTenantContextAccessor.MultiTenantContext => MultiTenantContext;
        public string? Name => _actor.Name;
        public string? GetUserEmail() => _actor.FindFirst(ClaimTypes.Email)?.Value;
        public Guid GetUserId() => Guid.Parse(_actor.FindFirst(ClaimTypes.NameIdentifier)!.Value);
        public string? GetTenant() => _actor.FindFirst("tenant")?.Value;
        public bool IsAuthenticated() => _actor.IsAuthenticated;
        public bool IsInRole(string role) => _actor.HasClaim(ClaimTypes.Role, role);
        public IEnumerable<Claim> GetUserClaims() => _actor.Claims;
        internal void GrantAsk() => _actor.AddClaim(new Claim("grant", KnowledgePermissions.Ask));

        public Task<List<string>?> GetPermissionsAsync(string userId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(_actor.HasClaim(ClaimTypes.NameIdentifier, userId)
                ? _actor.FindAll("grant").Select(claim => claim.Value).ToList() : null);
        }

        public Task<bool> HasPermissionAsync(string userId, string permission, CancellationToken cancellationToken = default) =>
            HasCurrentPermissionAsync(userId, permission, cancellationToken);

        public Task<bool> HasCurrentPermissionAsync(string userId, string permission, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(_actor.HasClaim(ClaimTypes.NameIdentifier, userId) && _actor.HasClaim("grant", permission));
        }

        public Task InvalidatePermissionCacheAsync(string userId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<UserDto> GetAsync(string userId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<List<UserDto>> GetListAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<int> GetCountAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task UpdateAsync(string userId, string firstName, string lastName, string phoneNumber, FileUploadRequest image,
            bool deleteCurrentImage, string? locale, IReadOnlyList<string>? expectedConcurrencyStamps, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task SetImageUrlAsync(string userId, string? imageUrl, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> ExistsWithEmailAsync(string email, string? exceptId = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> ExistsWithNameAsync(string name, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> ExistsWithPhoneNumberAsync(string phoneNumber, string? exceptId = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
