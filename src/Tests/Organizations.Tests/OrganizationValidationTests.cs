using GhaylAI.Framework.Shared.Constants;
using GhaylAI.Modules.Organizations.Contracts;
using GhaylAI.Modules.Organizations.Contracts.Authorization;
using GhaylAI.Modules.Organizations.Contracts.v1;
using GhaylAI.Modules.Organizations.Features.v1.SearchUnits;
using GhaylAI.Modules.Organizations.Localization;
using Microsoft.Extensions.Localization;
using NSubstitute;
using Shouldly;
using Xunit;

namespace Organizations.Tests;

public sealed class OrganizationValidationTests
{
    [Theory]
    [InlineData(0, 50, false)]
    [InlineData(1, 201, false)]
    [InlineData(2, 20, true)]
    public void Pagination_is_bounded(int page, int size, bool valid)
    {
        var localizer = Substitute.For<IStringLocalizer<OrganizationsResources>>();
        localizer[Arg.Any<string>()].Returns(call => new LocalizedString(call.Arg<string>(), call.Arg<string>()));
        new SearchUnitsQueryValidator(localizer).Validate(new SearchUnitsQuery(null, null, null, page, size)).IsValid.ShouldBe(valid);
    }

    [Theory]
    [InlineData(OrganizationsPermissions.AccessAll)]
    [InlineData(OrganizationsPermissions.ManageGrants)]
    [InlineData("Permissions.Users.Update")]
    public void Administrative_and_unadopted_permissions_cannot_be_delegated(string permission) =>
        OrganizationsPermissions.CanScope(permission, []).ShouldBeFalse();

    [Fact]
    public void A_future_module_must_register_and_explicitly_opt_in_its_permission()
    {
        var permission = new GhaylPermission("View sample records", "View", "Example.Records");
        PermissionConstants.Register([permission]);
        var provider = Substitute.For<IOrganizationScopePermissions>();
        provider.Permissions.Returns([permission.Name, OrganizationsPermissions.AccessAll]);
        OrganizationsPermissions.CanScope(permission.Name, []).ShouldBeFalse();
        OrganizationsPermissions.CanScope(permission.Name, [provider]).ShouldBeTrue();
        OrganizationsPermissions.CanScope(OrganizationsPermissions.AccessAll, [provider]).ShouldBeFalse();
    }
}
