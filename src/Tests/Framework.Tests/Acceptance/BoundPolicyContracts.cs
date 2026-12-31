using System.Reflection;
using System.Runtime.CompilerServices;
using MailKit.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Linked = GhaylAI.Framework;

namespace Framework.Tests.Acceptance;

public sealed class BoundPolicyContracts
{
    [Fact]
    public void PublicOptionsKeepTheirPropertyOrderAndWriteAccess()
    {
        AssertMembers<Linked.Mailing.MailOptions>(
            "UseSendGrid", "From", "DisplayName", "Smtp", "SendGrid");
        AssertMembers<Linked.Mailing.SmtpOptions>(
            "Host", "Port", "UserName", "Password", "Security");
        AssertMembers<Linked.Mailing.SendGridOptions>(
            "ApiKey", "From", "DisplayName");
        AssertMembers<Linked.Web.Cors.CorsOptions>(
            "AllowAll", "AllowedOrigins", "AllowedHeaders", "AllowedMethods");
        AssertMembers<Linked.Web.Security.SecurityHeadersOptions>(
            "Enabled", "ExcludedPaths", "AllowInlineStyles", "ScriptSources", "StyleSources");
        AssertMembers<Linked.Web.HttpResilience.HttpResilienceOptions>(
            "Enabled", "MaxRetryAttempts", "MedianFirstRetryDelay", "TotalTimeout", "AttemptTimeout",
            "CircuitBreakerBreakDuration", "CircuitBreakerFailureRatio", "CircuitBreakerMinimumThroughput");
        AssertMembers<Linked.Web.Idempotency.IdempotencyOptions>(
            "HeaderName", "DefaultTtl", "ReservationTtl", "MaxKeyLength");
    }

    [Fact]
    public void AnEmptyMailSectionLeavesBothTransportsOptional()
    {
        using var source = new ConfigurationManager();
        using var provider = Register<Linked.Mailing.MailOptions>(source);
        var mail = provider.GetRequiredService<IOptions<Linked.Mailing.MailOptions>>().Value;

        Assert.False(mail.UseSendGrid);
        Assert.Null(mail.From);
        Assert.Null(mail.DisplayName);
        Assert.Null(mail.Smtp);
        Assert.Null(mail.SendGrid);

        var smtp = new Linked.Mailing.SmtpOptions();
        Assert.Null(smtp.Host);
        Assert.Equal(0, smtp.Port);
        Assert.Null(smtp.UserName);
        Assert.Null(smtp.Password);
        Assert.Equal(SecureSocketOptions.StartTls, smtp.Security);

        var external = new Linked.Mailing.SendGridOptions();
        Assert.Null(external.ApiKey);
        Assert.Null(external.From);
        Assert.Null(external.DisplayName);
    }

    [Fact]
    public void ANewScopeReadsUpdatedMailSettingsWithoutMutatingThePreviousSettings()
    {
        using var source = new ConfigurationManager
        {
            ["MailOptions:From"] = "team@example.invalid",
            ["MailOptions:DisplayName"] = "Dispatch",
            ["MailOptions:SMTP:Host"] = "first.example.invalid",
            ["MailOptions:SMTP:Port"] = "465",
            ["MailOptions:SendGrid:From"] = "service@example.invalid"
        };
        using var provider = Register<Linked.Mailing.MailOptions>(source);
        var before = Snapshot<Linked.Mailing.MailOptions>(provider);
        Assert.NotNull(before.Smtp);
        Assert.NotNull(before.SendGrid);
        Assert.False(before.UseSendGrid);
        Assert.Equal(465, before.Smtp.Port);
        Assert.Equal(SecureSocketOptions.StartTls, before.Smtp.Security);
        Assert.Null(before.SendGrid.DisplayName);

        source["MailOptions:UseSendGrid"] = "true";
        source["MailOptions:Smtp:Host"] = "second.example.invalid";
        source["MailOptions:Smtp:Security"] = "SslOnConnect";
        source["MailOptions:Smtp:UserName"] = "sender";
        source["MailOptions:SendGrid:DisplayName"] = "Alerts";
        var after = Snapshot<Linked.Mailing.MailOptions>(provider);

        Assert.True(after.UseSendGrid);
        Assert.NotNull(after.Smtp);
        Assert.NotNull(after.SendGrid);
        Assert.NotSame(before.Smtp, after.Smtp);
        Assert.NotSame(before.SendGrid, after.SendGrid);
        Assert.Equal("second.example.invalid", after.Smtp.Host);
        Assert.Equal(465, after.Smtp.Port);
        Assert.Equal("sender", after.Smtp.UserName);
        Assert.Equal(SecureSocketOptions.SslOnConnect, after.Smtp.Security);
        Assert.Equal("team@example.invalid", after.From);
        Assert.Equal("Dispatch", after.DisplayName);
        Assert.Equal("service@example.invalid", after.SendGrid.From);
        Assert.Equal("Alerts", after.SendGrid.DisplayName);

        after.SendGrid.From = null;
        Assert.Equal("first.example.invalid", before.Smtp.Host);
        Assert.Equal(SecureSocketOptions.StartTls, before.Smtp.Security);
        Assert.Null(before.Smtp.UserName);
        Assert.Equal("service@example.invalid", before.SendGrid.From);
        Assert.Null(before.SendGrid.DisplayName);
        Assert.False(before.UseSendGrid);
    }

    [Fact]
    public void DirectCorsBindingExtendsEachWildcardListIndependently()
    {
        var defaults = new Linked.Web.Cors.CorsOptions();
        Assert.True(defaults.AllowAll);
        Assert.Empty(defaults.AllowedOrigins);
        Assert.Equal("*", Assert.Single(defaults.AllowedHeaders));
        Assert.Equal("*", Assert.Single(defaults.AllowedMethods));
        Assert.NotSame(defaults.AllowedHeaders, defaults.AllowedMethods);
        defaults.AllowedHeaders[0] = "X-Local";

        using var source = new ConfigurationManager
        {
            ["CorsOptions:AllowAll"] = "false",
            ["CorsOptions:AllowedOrigins:0"] = "https://app.example.invalid",
            ["CorsOptions:AllowedHeaders:0"] = "X-Trace",
            ["CorsOptions:AllowedMethods:0"] = "PATCH"
        };
        using var provider = Register<Linked.Web.Cors.CorsOptions>(source);
        var first = Snapshot<Linked.Web.Cors.CorsOptions>(provider);
        Assert.False(first.AllowAll);
        Assert.Equal("https://app.example.invalid", Assert.Single(first.AllowedOrigins));
        Assert.Equal(["*", "X-Trace"], first.AllowedHeaders);
        Assert.Equal(["*", "PATCH"], first.AllowedMethods);
        first.AllowedMethods[0] = "POST";
        source["CorsOptions:AllowedHeaders:0"] = "X-Correlation";
        var second = Snapshot<Linked.Web.Cors.CorsOptions>(provider);

        Assert.Equal(["*", "X-Correlation"], second.AllowedHeaders);
        Assert.Equal(["*", "PATCH"], second.AllowedMethods);
        Assert.Equal(["*", "X-Trace"], first.AllowedHeaders);
        Assert.Equal("X-Local", Assert.Single(defaults.AllowedHeaders));
        Assert.Equal("*", Assert.Single(defaults.AllowedMethods));
    }

    [Fact]
    public async Task HeaderPolicyKeepsSegmentExclusionsAndSeparateSourceLists()
    {
        var defaults = new Linked.Web.Security.SecurityHeadersOptions();
        Assert.True(defaults.Enabled);
        Assert.True(defaults.AllowInlineStyles);
        Assert.Equal(["/scalar", "/openapi"], defaults.ExcludedPaths);
        Assert.Empty(defaults.ScriptSources);
        Assert.Empty(defaults.StyleSources);
        defaults.ExcludedPaths[0] = "/changed";

        using var source = new ConfigurationManager
        {
            ["SecurityHeadersOptions:ExcludedPaths:0"] = "/docs",
            ["SecurityHeadersOptions:AllowInlineStyles"] = "false",
            ["SecurityHeadersOptions:ScriptSources:0"] = "https://js.example.invalid",
            ["SecurityHeadersOptions:StyleSources:0"] = "https://css.example.invalid"
        };
        using var provider = Register<Linked.Web.Security.SecurityHeadersOptions>(source);
        var enabled = Snapshot<Linked.Web.Security.SecurityHeadersOptions>(provider);
        Assert.True(enabled.Enabled);
        Assert.False(enabled.AllowInlineStyles);
        Assert.Equal(["/scalar", "/openapi", "/docs"], enabled.ExcludedPaths);
        Assert.Equal("https://js.example.invalid", Assert.Single(enabled.ScriptSources));
        Assert.Equal("https://css.example.invalid", Assert.Single(enabled.StyleSources));
        Assert.Empty(await ContentPolicyAsync(enabled, "/DOCS/index"));
        Assert.Empty(await ContentPolicyAsync(enabled, "/scalar"));
        Assert.Empty(await ContentPolicyAsync(enabled, "/openapi/v1"));

        var policy = await ContentPolicyAsync(enabled, "/docstore");
        Assert.Contains("script-src 'self' https: https://js.example.invalid;", policy, StringComparison.Ordinal);
        Assert.Contains("style-src 'self' https://css.example.invalid;", policy, StringComparison.Ordinal);
        Assert.DoesNotContain("'unsafe-inline'", policy, StringComparison.Ordinal);

        source["SecurityHeadersOptions:Enabled"] = "false";
        var disabled = Snapshot<Linked.Web.Security.SecurityHeadersOptions>(provider);
        Assert.False(disabled.Enabled);
        Assert.Empty(await ContentPolicyAsync(disabled, "/docstore"));
        Assert.True(enabled.Enabled);
        Assert.Equal(policy, await ContentPolicyAsync(enabled, "/docstore"));
    }

    [Fact]
    public void BreakerOverridesLeaveTheRetryBudgetAndTimeoutsAtTheirDefaults()
    {
        var defaults = new Linked.Web.HttpResilience.HttpResilienceOptions();
        Assert.True(defaults.Enabled);
        Assert.Equal(3, defaults.MaxRetryAttempts);
        Assert.Equal(TimeSpan.FromSeconds(1), defaults.MedianFirstRetryDelay);
        Assert.Equal(TimeSpan.FromSeconds(30), defaults.TotalTimeout);
        Assert.Equal(TimeSpan.FromSeconds(10), defaults.AttemptTimeout);
        Assert.Equal(TimeSpan.FromSeconds(5), defaults.CircuitBreakerBreakDuration);
        Assert.Equal(0.5, defaults.CircuitBreakerFailureRatio);
        Assert.Equal(10, defaults.CircuitBreakerMinimumThroughput);

        using var source = new ConfigurationManager
        {
            ["HttpResilienceOptions:CircuitBreakerBreakDuration"] = "00:00:06.250",
            ["HttpResilienceOptions:CircuitBreakerFailureRatio"] = "0.25",
            ["HttpResilienceOptions:CircuitBreakerMinimumThroughput"] = "16"
        };
        var section = source.GetSection("HttpResilienceOptions");
        var first = section.Get<Linked.Web.HttpResilience.HttpResilienceOptions>();
        Assert.NotNull(first);
        Assert.True(first.Enabled);
        Assert.Equal(defaults.MaxRetryAttempts, first.MaxRetryAttempts);
        Assert.Equal(defaults.MedianFirstRetryDelay, first.MedianFirstRetryDelay);
        Assert.Equal(defaults.TotalTimeout, first.TotalTimeout);
        Assert.Equal(defaults.AttemptTimeout, first.AttemptTimeout);
        Assert.Equal(TimeSpan.FromMilliseconds(6250), first.CircuitBreakerBreakDuration);
        Assert.Equal(0.25, first.CircuitBreakerFailureRatio);
        Assert.Equal(16, first.CircuitBreakerMinimumThroughput);

        section["Enabled"] = "false";
        section["MaxRetryAttempts"] = "2";
        section["MedianFirstRetryDelay"] = "00:00:00.750";
        section["TotalTimeout"] = "00:00:18";
        section["AttemptTimeout"] = "00:00:04";
        var next = section.Get<Linked.Web.HttpResilience.HttpResilienceOptions>();
        Assert.NotNull(next);
        Assert.False(next.Enabled);
        Assert.Equal(2, next.MaxRetryAttempts);
        Assert.Equal(TimeSpan.FromMilliseconds(750), next.MedianFirstRetryDelay);
        Assert.Equal(TimeSpan.FromSeconds(18), next.TotalTimeout);
        Assert.Equal(TimeSpan.FromSeconds(4), next.AttemptTimeout);
        Assert.Equal(first.CircuitBreakerBreakDuration, next.CircuitBreakerBreakDuration);
        Assert.True(first.Enabled);
        Assert.Equal(3, first.MaxRetryAttempts);
    }

    [Fact]
    public void ReservationAndReplayLifetimesCanBeUpdatedSeparately()
    {
        using var source = new ConfigurationManager();
        using var provider = Register<Linked.Web.Idempotency.IdempotencyOptions>(source);
        var baseline = provider.GetRequiredService<IOptions<Linked.Web.Idempotency.IdempotencyOptions>>().Value;
        Assert.Equal("Idempotency-Key", baseline.HeaderName);
        Assert.Equal(128, baseline.MaxKeyLength);
        Assert.Equal(TimeSpan.FromHours(24), baseline.DefaultTtl);
        Assert.Equal(TimeSpan.FromMinutes(1), baseline.ReservationTtl);

        source["IdempotencyOptions:HeaderName"] = "X-Submission";
        source["IdempotencyOptions:MaxKeyLength"] = "64";
        source["IdempotencyOptions:DefaultTtl"] = "00:00:08.500";
        source["IdempotencyOptions:ReservationTtl"] = "00:00:08.500";
        var sharedLimit = Snapshot<Linked.Web.Idempotency.IdempotencyOptions>(provider);
        Assert.Equal("X-Submission", sharedLimit.HeaderName);
        Assert.Equal(64, sharedLimit.MaxKeyLength);
        Assert.Equal(TimeSpan.FromMilliseconds(8500), sharedLimit.DefaultTtl);
        Assert.Equal(sharedLimit.DefaultTtl, sharedLimit.ReservationTtl);

        source["IdempotencyOptions:ReservationTtl"] = "00:00:01.250";
        var shorter = Snapshot<Linked.Web.Idempotency.IdempotencyOptions>(provider);
        Assert.Equal(TimeSpan.FromMilliseconds(1250), shorter.ReservationTtl);
        Assert.Equal(sharedLimit.DefaultTtl, shorter.DefaultTtl);
        Assert.Equal(TimeSpan.FromMilliseconds(8500), sharedLimit.ReservationTtl);
        Assert.Equal(TimeSpan.FromMinutes(1), baseline.ReservationTtl);
        Assert.Equal("Idempotency-Key", baseline.HeaderName);
    }

    private static ServiceProvider Register<T>(IConfiguration source) where T : class
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(source);
        services.AddOptions<T>().BindConfiguration(typeof(T).Name);
        return services.BuildServiceProvider();
    }

    private static T Snapshot<T>(ServiceProvider provider) where T : class
    {
        using var scope = provider.CreateScope();
        return scope.ServiceProvider.GetRequiredService<IOptionsSnapshot<T>>().Value;
    }

    private static async Task<string> ContentPolicyAsync(
        Linked.Web.Security.SecurityHeadersOptions settings, string path)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        var middleware = new Linked.Web.Security.SecurityHeadersMiddleware(
            static _ => Task.CompletedTask, Options.Create(settings));
        await middleware.InvokeAsync(context);
        return context.Response.Headers["Content-Security-Policy"].ToString();
    }

    private static void AssertMembers<T>(params string[] names) where T : class, new()
    {
        var model = typeof(T);
        Assert.True(model.IsPublic);
        Assert.True(model.IsSealed);
        Assert.Empty(Assert.Single(model.GetConstructors()).GetParameters());
        var properties = model.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .OrderBy(static property => property.MetadataToken)
            .ToArray();
        Assert.Equal(names, properties.Select(static property => property.Name));
        foreach (var property in properties)
        {
            Assert.True(property.GetMethod?.IsPublic);
            var setter = property.SetMethod;
            Assert.NotNull(setter);
            Assert.True(setter.IsPublic);
            var modifiers = setter.ReturnParameter.GetRequiredCustomModifiers();
            if (model == typeof(Linked.Web.Cors.CorsOptions))
            {
                Assert.Contains(typeof(IsExternalInit), modifiers);
            }
            else
            {
                Assert.DoesNotContain(typeof(IsExternalInit), modifiers);
            }
        }
    }
}
