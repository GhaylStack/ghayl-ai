using System.Diagnostics;
using GhaylAI.Framework.Web.Observability.OpenTelemetry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using StackExchange.Redis;
using Testcontainers.Redis;

namespace Integration.Tests.Tests.Observability;

public sealed class RedisCommandTracingTests
{
    [Fact]
    public async Task Get_Should_Export_A_Correlated_Redacted_Command_From_A_Real_Server()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using var container = new RedisBuilder("valkey/valkey:9.2.1-alpine").Build();
        await container.StartAsync(token);
        using var connection = await ConnectionMultiplexer.ConnectAsync(container.GetConnectionString());
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddSingleton<IConnectionMultiplexer>(connection);
        builder.AddHeroOpenTelemetry();
        using IHost host = builder.Build();
        using var parent = new Activity("redis-tracing-integration");
        parent.SetIdFormat(ActivityIdFormat.W3C).Start();
        var received = new TaskCompletionSource<Activity>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var listener = new ActivityListener
        {
            ShouldListenTo = static source => source.Name == "OpenTelemetry.Instrumentation.StackExchangeRedis",
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity =>
            {
                if (activity.TraceId == parent.TraceId && activity.GetTagItem("db.operation.name") as string == "GET")
                {
                    received.TrySetResult(activity);
                }
            },
        };
        ActivitySource.AddActivityListener(listener);
        await host.StartAsync(token);
        try
        {
            // Background services start asynchronously. Retry only a read-only command while awaiting the export.
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            while (!received.Task.IsCompleted)
            {
                _ = await connection.GetDatabase().StringGetAsync("ghayl-secret-key");
                await Task.Delay(100, timeout.Token);
            }

            Activity span = await received.Task;
            span.ParentSpanId.ShouldBe(parent.SpanId);
            span.Kind.ShouldBe(ActivityKind.Client);
            span.GetTagItem("db.system.name").ShouldBe("redis");
            span.GetTagItem("db.query.text").ShouldBeNull();
            span.DisplayName.ShouldBe("GET");
        }
        finally
        {
            await host.StopAsync(CancellationToken.None);
        }
    }
}
