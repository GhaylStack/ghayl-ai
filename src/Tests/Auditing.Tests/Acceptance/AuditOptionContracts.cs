using System.Reflection;
using Microsoft.Extensions.Configuration;
using GhaylAI.Modules.Auditing.Contracts;

namespace Auditing.Tests.Acceptance;

public sealed class AuditOptionContracts
{
    private const string Section = "Auditing:Retention";

    [Fact]
    public void RetentionExposesSevenWritableSettings()
    {
        var type = typeof(AuditRetentionOptions);
        Assert.True(type.IsPublic && type.IsSealed);
        Assert.Equal(typeof(object), type.BaseType);
        Assert.Empty(Assert.Single(type.GetConstructors()).GetParameters());
        Assert.Empty(type.GetFields());
        Assert.Collection(type.GetProperties().OrderBy(p => p.Name, StringComparer.Ordinal),
            p => CheckSetting<int>(p, "ActivityRetentionDays"),
            p => CheckSetting<string>(p, "Cron"),
            p => CheckSetting<int>(p, "DeleteBatchSize"),
            p => CheckSetting<bool>(p, "Enabled"),
            p => CheckSetting<int>(p, "EntityChangeRetentionDays"),
            p => CheckSetting<int>(p, "ExceptionRetentionDays"),
            p => CheckSetting<int>(p, "SecurityRetentionDays"));
    }

    [Fact]
    public void MissingRetentionSectionLeavesTheScheduleDormant()
    {
        using var config = new ConfigurationManager
        {
            ["Auditing:Enabled"] = "true",
            ["Retention:ActivityRetentionDays"] = "2"
        };
        Assert.Null(config.GetSection(Section).Get<AuditRetentionOptions>());
        var policy = new AuditRetentionOptions();
        Assert.False(policy.Enabled);
        Assert.Equal("30 3 * * *", policy.Cron);
        Assert.Equal(5000, policy.DeleteBatchSize);
        Assert.Equal((30, 90, 365, 180), Windows(policy));
    }

    [Fact]
    public void EveryRetentionCategoryHasAnIndependentConfigurationKey()
    {
        using var config = new ConfigurationManager
        {
            ["Auditing:Retention:Enabled"] = "true",
            ["Auditing:Retention:Cron"] = "17 4 * * 2",
            ["Auditing:Retention:DeleteBatchSize"] = "903",
            ["Auditing:Retention:ActivityRetentionDays"] = "11",
            ["Auditing:Retention:EntityChangeRetentionDays"] = "43",
            ["Auditing:Retention:ExceptionRetentionDays"] = "79",
            ["Auditing:Retention:SecurityRetentionDays"] = "211"
        };
        var policy = config.GetRequiredSection(Section).Get<AuditRetentionOptions>();
        Assert.NotNull(policy);
        Assert.True(policy.Enabled);
        Assert.Equal("17 4 * * 2", policy.Cron);
        Assert.Equal(903, policy.DeleteBatchSize);
        Assert.Equal((11, 43, 211, 79), Windows(policy));
    }

    [Fact]
    public void PartialBindingPreservesExplicitNumbersBeforeJobValidation()
    {
        using var config = new ConfigurationManager
        {
            ["Auditing:Retention:ActivityRetentionDays"] = "-3",
            ["Auditing:Retention:DeleteBatchSize"] = "0"
        };
        var policy = config.GetRequiredSection(Section).Get<AuditRetentionOptions>();
        Assert.NotNull(policy);
        Assert.False(policy.Enabled);
        Assert.Equal(0, policy.DeleteBatchSize);
        Assert.Equal((-3, 90, 365, 180), Windows(policy));
        policy.SecurityRetentionDays = 81;
        Assert.Equal((30, 90, 365, 180), Windows(new AuditRetentionOptions()));
    }

    private static (int, int, int, int) Windows(AuditRetentionOptions policy) =>
        (policy.ActivityRetentionDays, policy.EntityChangeRetentionDays,
            policy.SecurityRetentionDays, policy.ExceptionRetentionDays);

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
