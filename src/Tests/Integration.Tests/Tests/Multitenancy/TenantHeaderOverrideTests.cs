#pragma warning disable S1144 // Unused private members — populated by JSON
#pragma warning disable S3459 // Unassigned members — populated by JSON
using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Finbuckle.MultiTenant;
using Finbuckle.MultiTenant.Abstractions;
using GhaylAI.Framework.Caching;
using GhaylAI.Framework.Shared.Constants;
using GhaylAI.Framework.Shared.Multitenancy;
using GhaylAI.Modules.Identity.Caching;
using GhaylAI.Modules.Identity.Contracts.Services;
using Integration.Tests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;

namespace Integration.Tests.Tests.Multitenancy;

/// <summary>
/// Regression coverage for the tenant resolution chain. A root operator must be
/// able to scope a request to another tenant by sending the `tenant` header
/// (e.g. for cross-tenant user search before impersonation). A tenant operator
/// must NOT be able to do the same — that would let them browse other tenants'
/// data simply by setting a header.
///
/// These tests pin the contract enforced by the RootOperatorHeaderOverride
/// delegate strategy in <c>MultitenancyModule</c>.
/// </summary>
[Collection(TenantHeaderCollectionDefinition.Name)]
public sealed class TenantHeaderOverrideTests : IAsyncLifetime
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private readonly GhaylWebApplicationFactory _factory;
    private readonly AuthHelper _auth;

    private string _tenantA = default!;
    private string _tenantAAdminEmail = default!;
    private string _tenantB = default!;
    private string _tenantBAdminEmail = default!;

    public TenantHeaderOverrideTests(GhaylWebApplicationFactory factory)
    {
        _factory = factory;
        _auth = new AuthHelper(factory);
    }

    public async ValueTask InitializeAsync()
    {
        var unique = Guid.NewGuid().ToString("N")[..8];
        _tenantA = $"thot-a-{unique}";
        _tenantB = $"thot-b-{unique}";
        _tenantAAdminEmail = $"admin-a-{unique}@thot.com";
        _tenantBAdminEmail = $"admin-b-{unique}@thot.com";

        using var rootClient = await _auth.CreateRootAdminClientAsync();
        await CreateTenantAsync(rootClient, _tenantA, _tenantAAdminEmail);
        await CreateTenantAsync(rootClient, _tenantB, _tenantBAdminEmail);
        await TenantProvisioningWait.WaitForProvisioningAsync(rootClient, _tenantA);
        await TenantProvisioningWait.WaitForProvisioningAsync(rootClient, _tenantB);

        // Provisioning can report "Completed" a tick before the seeded admin user is queryable; a
        // successful token issuance cross-checks the user exists, avoiding a first-test race on empty lists.
        _ = await GetTokenWithRetryAsync(_tenantAAdminEmail, TestConstants.DefaultPassword, _tenantA);
        _ = await GetTokenWithRetryAsync(_tenantBAdminEmail, TestConstants.DefaultPassword, _tenantB);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task RootOperator_Should_TargetOtherTenant_When_HeaderProvided()
    {
        // Arrange — root admin is in `root` but sends `tenant: <tenantA>` header
        // to scope this single request to tenant A.
        var rootToken = await _auth.GetRootAdminTokenAsync();
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", rootToken.AccessToken);
        client.DefaultRequestHeaders.Add("tenant", _tenantA);

        // Act — search users with no filter. Should return tenant A's admin user.
        var response = await client.GetAsync($"{TestConstants.IdentityBasePath}/users/search?PageNumber=1&PageSize=50");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var page = await response.Content.ReadFromJsonAsync<PagedResult<SearchUserDto>>(Json);
        page.ShouldNotBeNull();
        // Tenant A's admin should be visible.
        page.Items.ShouldContain(u => u.Email == _tenantAAdminEmail);
        // Root-tenant users (admin@root.com) must NOT leak through.
        page.Items.ShouldNotContain(u => u.Email == TestConstants.RootAdminEmail);
        // Tenant B's users must NOT leak through.
        page.Items.ShouldNotContain(u => u.Email == _tenantBAdminEmail);
    }

    [Fact]
    public async Task PermissionCache_Should_Keep_Each_SameId_Subject_In_Its_Owning_Tenant()
    {
        var subject = Guid.NewGuid().ToString();
        var cache = _factory.Services.GetRequiredService<HybridCache>();
        var first = CacheKeys.UserPermissions(_tenantA, subject);
        var second = CacheKeys.UserPermissions(_tenantB, subject);
        var root = CacheKeys.UserPermissions(TestConstants.RootTenantId, subject);
        var legacy = CacheKeys.UserPermissions(subject);
        var http = _factory.Services.GetRequiredService<IHttpContextAccessor>();
        var priorHttp = http.HttpContext;
        try
        {
            await cache.SetAsync(first, new PermissionSet(["fixture.first"]));
            await cache.SetAsync(second, new PermissionSet(["fixture.second"]));
            await cache.SetAsync(root, new PermissionSet(["fixture.root"]));
            await cache.SetAsync(legacy, new PermissionSet(["fixture.legacy"]));
            http.HttpContext = null;
            await VerifyAsync(_tenantA, "fixture.first");
            await VerifyAsync(_tenantB, "fixture.second");

            // An impersonated session uses the effective subject's tenant.
            http.HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity([
                    new Claim(ClaimTypes.NameIdentifier, subject), new Claim(CustomClaims.Tenant, _tenantB),
                    new Claim(ClaimConstants.ActorSubject, subject), new Claim(ClaimConstants.ActorTenant, TestConstants.RootTenantId)
                ], "fixture"))
            };
            await VerifyAsync(_tenantB, "fixture.second");
            // The root caller targets B. Read its home grants and invalidate the target identity after a mutation.
            http.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity([
                new Claim(ClaimTypes.NameIdentifier, subject), new Claim(CustomClaims.Tenant, TestConstants.RootTenantId)
            ], "fixture"));
            await VerifyAsync(_tenantB, "fixture.root", invalidateTarget: true);
            await VerifyAsync(_tenantB, "fixture.root");
            http.HttpContext = null;
            await VerifyAsync(_tenantA, "fixture.first");
            (await cache.GetOrCreateAsync(second, _ => ValueTask.FromResult(PermissionSet.Empty))).Values.ShouldBeEmpty();
            (await cache.GetOrCreateAsync(legacy, _ => ValueTask.FromResult(PermissionSet.Empty))).Values.ShouldBeEmpty();
        }
        finally
        {
            http.HttpContext = priorHttp;
            await cache.RemoveAsync(first);
            await cache.RemoveAsync(second);
            await cache.RemoveAsync(root);
            await cache.RemoveAsync(legacy);
        }

        async Task VerifyAsync(string tenantId, string expected, bool invalidateTarget = false)
        {
            await using var scope = _factory.Services.CreateAsyncScope();
            var services = scope.ServiceProvider;
            var tenant = await services.GetRequiredService<IMultiTenantStore<AppTenantInfo>>().GetAsync(tenantId);
            var setter = services.GetRequiredService<IMultiTenantContextSetter>();
            var previous = services.GetRequiredService<IMultiTenantContextAccessor<AppTenantInfo>>().MultiTenantContext;
            try
            {
                setter.MultiTenantContext = new MultiTenantContext<AppTenantInfo>(tenant);
                var service = services.GetRequiredService<IUserPermissionService>();
                var permissions = await service.GetPermissionsAsync(subject, CancellationToken.None);
                permissions.ShouldNotBeNull().Single().ShouldBe(expected);
                if (invalidateTarget) await service.InvalidatePermissionCacheAsync(subject, CancellationToken.None);
            }
            finally { setter.MultiTenantContext = previous; }
        }
    }

    [Fact]
    public async Task RootOperator_Should_TargetOtherTenant_When_PermissionCacheIsCold()
    {
        // Arrange — evict the root admin's cached permission set, as its 2-minute local expiry (or any
        // role/group invalidation) does. The request targets tenant A, while this actor belongs to root.
        var rootToken = await _auth.GetRootAdminTokenAsync();
        var rootUserId = new JwtSecurityTokenHandler().ReadJwtToken(rootToken.AccessToken)
            .Claims.First(c => c.Type is ClaimTypes.NameIdentifier or "nameid").Value;
        await _factory.Services.GetRequiredService<HybridCache>()
            .RemoveAsync(CacheKeys.UserPermissions(TestConstants.RootTenantId, rootUserId));

        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", rootToken.AccessToken);
        client.DefaultRequestHeaders.Add("tenant", _tenantA);

        // Act
        var response = await client.GetAsync($"{TestConstants.IdentityBasePath}/users/search?PageNumber=1&PageSize=50");

        // Assert — the root user does not exist in tenant A, so a load under the request's tenant 401s.
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var page = await response.Content.ReadFromJsonAsync<PagedResult<SearchUserDto>>(Json);
        page.ShouldNotBeNull();
        page.Items.ShouldContain(u => u.Email == _tenantAAdminEmail);
    }

    [Fact]
    public async Task RootOperator_Should_UseOwnTenant_When_NoHeaderSent()
    {
        // Arrange — bare CreateRootAdminClient sends `tenant: root`; claim matches header, so the
        // override no-ops and resolution scopes to the root tenant.
        using var rootClient = await _auth.CreateRootAdminClientAsync();

        // Act
        var response = await rootClient.GetAsync($"{TestConstants.IdentityBasePath}/users/search?PageNumber=1&PageSize=50");

        // Assert — root admin is in the result set; tenant A / B admins are not.
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var page = await response.Content.ReadFromJsonAsync<PagedResult<SearchUserDto>>(Json);
        page.ShouldNotBeNull();
        page.Items.ShouldContain(u => u.Email == TestConstants.RootAdminEmail);
        page.Items.ShouldNotContain(u => u.Email == _tenantAAdminEmail);
    }

    [Fact]
    public async Task TenantAdmin_HeaderOverride_Should_BeIgnored()
    {
        // Arrange — tenant A's admin sends a `tenant: B` header; the override is gated by claim==root,
        // so it must fail closed and the query stays in tenant A.
        var tenantAToken = await GetTokenWithRetryAsync(_tenantAAdminEmail, TestConstants.DefaultPassword, _tenantA);
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", tenantAToken.AccessToken);
        client.DefaultRequestHeaders.Add("tenant", _tenantB);

        // Act
        var response = await client.GetAsync($"{TestConstants.IdentityBasePath}/users/search?PageNumber=1&PageSize=50");

        // Assert — still resolves to tenant A (claim wins): A's admin present, B's absent. This flips
        // if the override ever leaked to non-root callers.
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var page = await response.Content.ReadFromJsonAsync<PagedResult<SearchUserDto>>(Json);
        page.ShouldNotBeNull();
        page.Items.ShouldContain(u => u.Email == _tenantAAdminEmail);
        page.Items.ShouldNotContain(u => u.Email == _tenantBAdminEmail);
    }

    [Fact]
    public async Task TenantAdmin_Should_AccessOwnTenant_Normally()
    {
        // Arrange — sanity check that the new strategy doesn't break the
        // normal (no-override) path for tenant operators.
        using var tenantAClient = await _auth.CreateAuthenticatedClientAsync(
            _tenantAAdminEmail, TestConstants.DefaultPassword, _tenantA);

        // Act
        var response = await tenantAClient.GetAsync($"{TestConstants.IdentityBasePath}/users/search?PageNumber=1&PageSize=50");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var page = await response.Content.ReadFromJsonAsync<PagedResult<SearchUserDto>>(Json);
        page.ShouldNotBeNull();
        page.Items.ShouldContain(u => u.Email == _tenantAAdminEmail);
    }

    // ─── helpers ────────────────────────────────────────────────────────

    private async Task<TokenResult> GetTokenWithRetryAsync(string email, string password, string tenant, int maxRetries = 30)
    {
        Exception? last = null;
        for (var i = 0; i < maxRetries; i++)
        {
            try
            {
                return await _auth.GetTokenAsync(email, password, tenant);
            }
            catch (HttpRequestException ex)
            {
                last = ex;
                await Task.Delay(500);
            }
        }
        throw last ?? new InvalidOperationException("token issuance failed");
    }

    private static async Task CreateTenantAsync(HttpClient rootClient, string tenantId, string adminEmail)
    {
        var response = await rootClient.PostAsJsonAsync(TestConstants.TenantsBasePath, new
        {
            id = tenantId,
            name = $"THOT {tenantId}",
            connectionString = (string?)null,
            adminEmail,
            adminPassword = TestConstants.DefaultPassword,
            issuer = $"{tenantId}.issuer",
        });
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    private sealed class SearchUserDto
    {
        public string? Id { get; set; }
        public string? UserName { get; set; }
        public string? Email { get; set; }
    }
}
