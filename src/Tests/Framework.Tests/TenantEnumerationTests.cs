using GhaylAI.Framework.Shared.Multitenancy;

namespace Framework.Tests;

public sealed class TenantEnumerationTests
{
    [Fact]
    public void MaterializeTenants_Should_ReuseLoadedListsAndFinishDeferredReads()
    {
        // Arrange
        var first = new AppTenantInfo();
        var second = new AppTenantInfo();
        var tenants = new List<AppTenantInfo> { first, second };

        // Act
        var loaded = tenants.MaterializeTenants();
        var deferred = tenants.Where(t => t != first).MaterializeTenants();
        tenants.Clear();

        // Assert
        loaded.ShouldBeSameAs(tenants);
        deferred.Single().ShouldBeSameAs(second);
    }
}
