namespace Integration.Tests.Infrastructure;

[CollectionDefinition(Name)]
public sealed class GhaylCollectionDefinition : ICollectionFixture<GhaylWebApplicationFactory>
{
    public const string Name = "GhaylIntegration";
}

// The override tests assert the exact contents of the first page of users.
// Other suites populate the root tenant and can push its seeded administrator
// onto later pages. Use the same production-backed factory with its own data.
// The hosts share process-wide Hangfire and audit state, so run them sequentially.
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class TenantHeaderCollectionDefinition : ICollectionFixture<GhaylWebApplicationFactory>
{
    public const string Name = "TenantHeaderIntegration";
}
