using System.Reflection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using GhaylAI.Modules.Multitenancy;

namespace Multitenancy.Tests.Acceptance;

public sealed class TenantOptionContracts
{
    private const string Section = TenantBillingOptions.SectionName;

    [Fact]
    public void TenantBillingExposesAPlanAndTwoWritableWindows()
    {
        var type = typeof(TenantBillingOptions);
        Assert.True(type.IsPublic && type.IsSealed);
        Assert.Equal(typeof(object), type.BaseType);
        Assert.Empty(Assert.Single(type.GetConstructors()).GetParameters());
        Assert.Equal("SectionName", Assert.Single(type.GetFields()).Name);
        Assert.Equal("Billing", Section);
        Assert.Collection(type.GetProperties().OrderBy(p => p.Name, StringComparer.Ordinal),
            p => CheckSetting<string>(p, "DefaultPlanKey"),
            p => CheckSetting<int>(p, "ExpiryNotificationLeadDays"),
            p => CheckSetting<int>(p, "GracePeriodDays"));
    }

    [Fact]
    public void MissingBillingKeysLeavePlanAndWindowsAtTheirDefaults()
    {
        using var config = new ConfigurationManager
        {
            ["DefaultPlanKey"] = "other",
            ["TenantLifecycle:GracePeriodDays"] = "35",
            ["PasswordPolicy:ExpiryNotificationLeadDays"] = "42"
        };
        Assert.Equal(("free", 7, 7), Snapshot(new TenantBillingOptions()));
        Assert.Equal(("free", 7, 7), Snapshot(Resolve(config)));
    }

    [Fact]
    public void BillingKeysOverrideEachWindowAndPreservePlanCasing()
    {
        using var config = new ConfigurationManager
        {
            ["Billing:GracePeriodDays"] = "23",
            ["Billing:ExpiryNotificationLeadDays"] = "31",
            ["Billing:DefaultPlanKey"] = "Field-Study"
        };
        Assert.Equal(("Field-Study", 23, 31), Snapshot(Resolve(config)));
    }

    [Fact]
    public void ExplicitZeroGraceLeavesNotificationLeadUntouched()
    {
        using var config = new ConfigurationManager { ["Billing:GracePeriodDays"] = "0" };
        var options = Resolve(config);
        Assert.Equal(("free", 0, 7), Snapshot(options));
        options.ExpiryNotificationLeadDays = 16;
        Assert.Equal(("free", 0, 16), Snapshot(options));
        Assert.Equal(("free", 7, 7), Snapshot(new TenantBillingOptions()));
    }

    [Fact]
    public void ExplicitZeroNoticeSurvivesASecondPartialBind()
    {
        using var config = new ConfigurationManager { ["Billing:ExpiryNotificationLeadDays"] = "0" };
        var options = Resolve(config);
        Assert.Equal(("free", 7, 0), Snapshot(options));
        using var patch = new ConfigurationManager { ["Billing:GracePeriodDays"] = "12" };
        patch.GetRequiredSection(Section).Bind(options);
        Assert.Equal(("free", 12, 0), Snapshot(options));
    }

    private static TenantBillingOptions Resolve(ConfigurationManager config)
    {
        using var services = new ServiceCollection()
            .Configure<TenantBillingOptions>(config.GetSection(Section))
            .BuildServiceProvider();
        return services.GetRequiredService<IOptions<TenantBillingOptions>>().Value;
    }

    private static (string, int, int) Snapshot(TenantBillingOptions settings) =>
        (settings.DefaultPlanKey, settings.GracePeriodDays, settings.ExpiryNotificationLeadDays);

    private static void CheckSetting<T>(PropertyInfo property, string expected)
    {
        Assert.Equal(expected, property.Name);
        Assert.Equal(typeof(T), property.PropertyType);
        Assert.Empty(property.GetIndexParameters());
        Assert.True(property.GetMethod is { IsPublic: true, IsStatic: false });
        var setter = property.SetMethod;
        Assert.NotNull(setter);
        Assert.True(setter.IsPublic && !setter.IsStatic);
        Assert.Empty(setter.ReturnParameter.GetRequiredCustomModifiers());
    }
}
