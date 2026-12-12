using GhaylAI.Framework.Shared.Constants;

namespace Framework.Tests;

public sealed class PermissionConstantsTests
{
    [Fact]
    public void Register_Should_PreserveEarlierViewsAndIgnoreDuplicateNames()
    {
        // Arrange
        var previous = PermissionConstants.All;
        var item = new GhaylPermission("Test only", "Read", Guid.NewGuid().ToString("N"), IsRoot: true);

        // Act
        PermissionConstants.Register([item]);
        var published = PermissionConstants.All;
        PermissionConstants.Register([item with { IsRoot = false }]);

        // Assert
        previous.ShouldNotContain(item);
        PermissionConstants.All.ShouldBeSameAs(published);
        published.Single(p => p.Name == item.Name).ShouldBe(item);
        PermissionConstants.Root.ShouldContain(item);
        PermissionConstants.Admin.ShouldNotContain(p => p.Name == item.Name);
    }
}
