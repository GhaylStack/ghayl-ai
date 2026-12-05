using System.Diagnostics;
using GhaylAI.Framework.Web.Observability.OpenTelemetry;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using StackExchange.Redis.Profiling;

namespace Framework.Tests.Web;

public sealed class DataCommandTracingTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Redis_Should_Preserve_Parent_Timing_And_Redaction(bool filter)
    {
        using var source = new ActivitySource("Framework.Tests.Redis." + Guid.NewGuid().ToString("N"));
        Activity? observed = null;
        using var listener = Capture(source.Name, activity => observed = activity);
        var parent = new ActivityContext(ActivityTraceId.CreateRandom(), ActivitySpanId.CreateRandom(), ActivityTraceFlags.Recorded);
        var command = Substitute.For<IProfiledCommand>();
        command.Command.Returns("GET example-sensitive-key");
        command.Db.Returns(3);
        DateTime started = DateTime.UtcNow.AddSeconds(-1);
        command.CommandCreated.Returns(started);
        command.ElapsedTime.Returns(TimeSpan.FromMilliseconds(12));

        DataCommandTracing.RecordRedis(source, parent, command, filter);

        observed.ShouldNotBeNull();
        observed.ParentSpanId.ShouldBe(parent.SpanId);
        observed.TraceId.ShouldBe(parent.TraceId);
        observed.DisplayName.ShouldBe("GET");
        observed.Kind.ShouldBe(ActivityKind.Client);
        observed.Duration.ShouldBe(TimeSpan.FromMilliseconds(12));
        observed.GetTagItem("db.namespace").ShouldBe("3");
        observed.GetTagItem("db.query.text").ShouldBe(filter ? null : "GET example-sensitive-key");
    }

    [Fact]
    public void Ef_Should_Trace_Real_Commands_And_Errors_Without_Exposing_Parameters()
    {
        using var parent = new Activity("framework-observability-test");
        parent.SetIdFormat(ActivityIdFormat.W3C).Start();
        var spans = new List<Activity>();
        using var capture = Capture(DataCommandTracing.EfSource, activity =>
        {
            if (activity.TraceId == parent.TraceId)
            {
                spans.Add(activity);
            }
        });
        using var telemetry = new DataCommandTracing(null, new OpenTelemetryOptions.DataOptions());
        using var observer = new EfCommandListener(telemetry.StartEf, telemetry.EndEf);
        using var subscription = DiagnosticListener.AllListeners.Subscribe(observer);
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var context = new DbContext(new DbContextOptionsBuilder().UseSqlite(connection).Options);
        _ = context.Database.ExecuteSqlRaw("SELECT 1");
        Should.Throw<SqliteException>(() => context.Database.ExecuteSqlRaw("SELECT * FROM no_such_table"));

        spans.ShouldContain(span => span.Status != ActivityStatusCode.Error && span.Kind == ActivityKind.Client);
        spans.ShouldContain(span => span.Status == ActivityStatusCode.Error && span.GetTagItem("error.type") != null);
        spans.ShouldAllBe(span => span.GetTagItem("db.query.text") == null);
        spans.ShouldAllBe(span => (string?)span.GetTagItem("db.system.name") == "sqlite");
    }

    private static ActivityListener Capture(string source, Action<Activity> stopped)
    {
        var listener = new ActivityListener
        {
            ShouldListenTo = candidate => candidate.Name == source,
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = stopped,
        };
        ActivitySource.AddActivityListener(listener);
        return listener;
    }
}
