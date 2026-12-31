using System.Reflection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using GhaylAI.Modules.Identity;
using GhaylAI.Modules.Identity.Data;

namespace Identity.Tests.Acceptance;

public sealed class IdentityOptionContracts
{
    private const string BillingSection = TenantGraceOptions.SectionName;
    private const string PolicySection = "PasswordPolicy";

    [Fact]
    public void GraceUsesTheBillingConstantAndOneWritableInteger()
    {
        var type = typeof(TenantGraceOptions);
        Assert.True(type.IsPublic && type.IsSealed);
        Assert.Equal(typeof(object), type.BaseType);
        Assert.Empty(Assert.Single(type.GetConstructors()).GetParameters());
        Assert.Equal("SectionName", Assert.Single(type.GetFields()).Name);
        Assert.Equal("Billing", BillingSection);
        CheckSetting<int>(Assert.Single(type.GetProperties()), "GracePeriodDays");
    }

    [Fact]
    public void PasswordPolicyRemainsExtensibleAndWritable()
    {
        var type = typeof(PasswordPolicyOptions);
        Assert.True(type.IsPublic && !type.IsSealed && !type.IsAbstract);
        Assert.Equal(typeof(object), type.BaseType);
        Assert.Empty(Assert.Single(type.GetConstructors()).GetParameters());
        Assert.Empty(type.GetFields());
        Assert.Collection(type.GetProperties().OrderBy(p => p.Name, StringComparer.Ordinal),
            p => CheckSetting<bool>(p, "EnforcePasswordExpiry"),
            p => CheckSetting<int>(p, "PasswordExpiryDays"),
            p => CheckSetting<int>(p, "PasswordExpiryWarningDays"),
            p => CheckSetting<int>(p, "PasswordHistoryCount"));
    }

    [Fact]
    public void UnrelatedConfigurationLeavesBothConstructedAndResolvedDefaultsIntact()
    {
        using var config = new ConfigurationManager
        {
            ["PasswordPolicy:GracePeriodDays"] = "300",
            ["Billing:EnforcePasswordExpiry"] = "false",
            ["PasswordHistoryCount"] = "41"
        };
        using var services = Register(config);
        Assert.Equal(7, new TenantGraceOptions().GracePeriodDays);
        Assert.Equal(7, services.GetRequiredService<IOptions<TenantGraceOptions>>().Value.GracePeriodDays);
        Assert.Equal((5, 90, 14, true), Snapshot(new PasswordPolicyOptions()));
        Assert.Equal((5, 90, 14, true), Snapshot(services.GetRequiredService<IOptions<PasswordPolicyOptions>>().Value));
    }

    [Fact]
    public void IdentityReadsOnlyItsOwnKeysFromTheSharedBillingSection()
    {
        using var config = new ConfigurationManager
        {
            ["Billing:GracePeriodDays"] = "23",
            ["Billing:ExpiryNotificationLeadDays"] = "31",
            ["Billing:DefaultPlanKey"] = "field-study",
            ["PasswordPolicy:PasswordExpiryDays"] = "65",
            ["PasswordPolicy:PasswordExpiryWarningDays"] = "4",
            ["PasswordPolicy:PasswordHistoryCount"] = "9",
            ["PasswordPolicy:EnforcePasswordExpiry"] = "false"
        };
        using var services = Register(config);
        var grace = services.GetRequiredService<IOptions<TenantGraceOptions>>().Value;
        var policy = services.GetRequiredService<IOptions<PasswordPolicyOptions>>().Value;
        Assert.Equal(23, grace.GracePeriodDays);
        Assert.Equal((9, 65, 4, false), Snapshot(policy));
    }

    [Fact]
    public void ExplicitZeroSurvivesPartialConfiguration()
    {
        using var config = new ConfigurationManager
        {
            ["Billing:GracePeriodDays"] = "0",
            ["PasswordPolicy:PasswordExpiryWarningDays"] = "0",
            ["PasswordPolicy:PasswordHistoryCount"] = "0"
        };
        using var services = Register(config);
        var grace = services.GetRequiredService<IOptions<TenantGraceOptions>>().Value;
        var policy = services.GetRequiredService<IOptions<PasswordPolicyOptions>>().Value;
        Assert.Equal(0, grace.GracePeriodDays);
        Assert.Equal((0, 90, 0, true), Snapshot(policy));
        grace.GracePeriodDays = 18;
        policy.EnforcePasswordExpiry = false;
        Assert.Equal(7, new TenantGraceOptions().GracePeriodDays);
        Assert.Equal((5, 90, 14, true), Snapshot(new PasswordPolicyOptions()));
    }

    [Fact]
    public void MalformedGraceFailsIndependentlyOfPasswordSettings()
    {
        using var config = new ConfigurationManager
        {
            ["Billing:GracePeriodDays"] = "one week",
            ["PasswordPolicy:PasswordExpiryDays"] = "32"
        };
        using var services = Register(config);
        var grace = services.GetRequiredService<IOptions<TenantGraceOptions>>();
        Assert.Throws<InvalidOperationException>(() => grace.Value);
        Assert.Equal((5, 32, 14, true), Snapshot(services.GetRequiredService<IOptions<PasswordPolicyOptions>>().Value));
    }

    private static ServiceProvider Register(ConfigurationManager config) =>
        new ServiceCollection()
            .Configure<TenantGraceOptions>(config.GetSection(BillingSection))
            .Configure<PasswordPolicyOptions>(config.GetSection(PolicySection))
            .BuildServiceProvider();

    private static (int, int, int, bool) Snapshot(PasswordPolicyOptions policy) =>
        (policy.PasswordHistoryCount, policy.PasswordExpiryDays,
            policy.PasswordExpiryWarningDays, policy.EnforcePasswordExpiry);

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
