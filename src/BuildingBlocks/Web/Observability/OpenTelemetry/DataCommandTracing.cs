using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Hosting;
using StackExchange.Redis;
using StackExchange.Redis.Profiling;

namespace GhaylAI.Framework.Web.Observability.OpenTelemetry;

/// <summary>Bridges stable EF diagnostics and StackExchange.Redis profiling to the host's trace exporter.</summary>
internal sealed class DataCommandTracing(IConnectionMultiplexer? redis, OpenTelemetryOptions.DataOptions options) : BackgroundService
{
    internal const string EfSource = "OpenTelemetry.Instrumentation.EntityFrameworkCore";
    internal const string RedisSource = "OpenTelemetry.Instrumentation.StackExchangeRedis";
    private const int MaxPending = 8192;
    private readonly ActivitySource _efSource = new(EfSource);
    private readonly ActivitySource _redisSource = new(RedisSource);
    private readonly ConcurrentQueue<PendingCommand> _pending = new();
    private readonly ConcurrentDictionary<Guid, Activity> _commands = new();
    private int _count;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var subscriptions = new EfCommandListener(StartEf, EndEf);
        using var allListeners = DiagnosticListener.AllListeners.Subscribe(subscriptions);
        if (redis is null)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken).ConfigureAwait(false);
            return;
        }

        redis.RegisterProfiler(CreateSession);
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(250));
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                Drain();
            }
        }
        finally
        {
            redis.RegisterProfiler(static () => null);
            Drain();
        }
    }

    internal void StartEf(CommandEventData data)
    {
        if (!_efSource.HasListeners())
        {
            return;
        }

        string operation = data.ExecuteMethod.ToString();
        var tags = new ActivityTagsCollection
        {
            { "db.operation.name", operation },
            { "db.namespace", data.Connection.Database },
            { "db.system.name", data.Context?.Database.ProviderName switch
                {
                    "Npgsql.EntityFrameworkCore.PostgreSQL" => "postgresql",
                    "Microsoft.EntityFrameworkCore.SqlServer" => "microsoft.sql_server",
                    "Microsoft.EntityFrameworkCore.Sqlite" => "sqlite",
                    _ => "other_sql",
                } },
        };
        Activity? span = _efSource.StartActivity(operation, ActivityKind.Client,
            Activity.Current?.Context ?? default, tags, startTime: data.StartTime);
        if (span is null)
        {
            return;
        }

        if (!options.FilterEfStatements)
        {
            span.SetTag("db.query.text", data.Command.CommandText);
        }

        if (!_commands.TryAdd(data.CommandId, span))
        {
            span.Dispose();
        }
    }

    internal void EndEf(CommandEndEventData data)
    {
        if (!_commands.TryRemove(data.CommandId, out Activity? span))
        {
            return;
        }

        if (data is CommandErrorEventData error)
        {
            span.SetStatus(ActivityStatusCode.Error);
            span.SetTag("error.type", error.Exception.GetType().FullName);
        }

        span.SetEndTime((data.StartTime + data.Duration).UtcDateTime);
        span.Dispose();
    }

    private ProfilingSession? CreateSession()
    {
        if (!_redisSource.HasListeners())
        {
            return null;
        }

        // Each callback is for one command. Bound retained sessions even if the driver never completes it.
        if (Interlocked.Increment(ref _count) > MaxPending)
        {
            Interlocked.Decrement(ref _count);
            return null;
        }

        var session = new ProfilingSession();
        _pending.Enqueue(new PendingCommand(session, Activity.Current?.Context ?? default, Stopwatch.GetTimestamp()));
        return session;
    }

    private void Drain()
    {
        int remaining = _pending.Count;
        while (remaining-- > 0 && _pending.TryDequeue(out PendingCommand? pending))
        {
            bool complete = false;
            foreach (IProfiledCommand command in pending.Session.FinishProfiling())
            {
                RecordRedis(_redisSource, pending.Parent, command, options.FilterRedisCommands);
                complete = true;
            }

            if (complete || Stopwatch.GetElapsedTime(pending.Created) >= TimeSpan.FromMinutes(5))
            {
                Interlocked.Decrement(ref _count);
            }
            else
            {
                _pending.Enqueue(pending);
            }
        }
    }

    internal static void RecordRedis(ActivitySource source, ActivityContext parent, IProfiledCommand command, bool filterCommands)
    {
        // CommandString can contain keys or script text. By default emit only the command verb.
        string text = command.Command;
        int end = text.AsSpan().IndexOfAny(" \t\r\n".AsSpan());
        string operation = end < 0 ? text : text[..end];
        var tags = new ActivityTagsCollection
        {
            { "db.system.name", "redis" },
            { "db.operation.name", operation },
            { "db.namespace", command.Db.ToString(System.Globalization.CultureInfo.InvariantCulture) },
        };
        using Activity? span = source.StartActivity(operation, ActivityKind.Client, parent, tags, startTime: command.CommandCreated);
        if (span is not null)
        {
            if (!filterCommands)
            {
                span.SetTag("db.query.text", text);
            }

            span.SetEndTime(command.CommandCreated + command.ElapsedTime);
        }
    }

    public override void Dispose()
    {
        base.Dispose();
        foreach (Activity span in _commands.Values)
        {
            span.Dispose();
        }

        _commands.Clear();
        _efSource.Dispose();
        _redisSource.Dispose();
    }

    private sealed record PendingCommand(ProfilingSession Session, ActivityContext Parent, long Created);
}
