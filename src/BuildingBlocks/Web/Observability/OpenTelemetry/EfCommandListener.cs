using System.Diagnostics;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace GhaylAI.Framework.Web.Observability.OpenTelemetry;

internal sealed class EfCommandListener(Action<CommandEventData> start, Action<CommandEndEventData> end) :
    IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>, IDisposable
{
    private readonly List<IDisposable> _subscriptions = [];
    private readonly Lock _gate = new();
    private bool _disposed;

    public void OnNext(DiagnosticListener value)
    {
        if (!string.Equals(value.Name, "Microsoft.EntityFrameworkCore", StringComparison.Ordinal))
        {
            return;
        }

        lock (_gate)
        {
            if (!_disposed)
            {
                _subscriptions.Add(value.Subscribe(this, static name =>
                    name is "Microsoft.EntityFrameworkCore.Database.Command.CommandExecuting"
                        or "Microsoft.EntityFrameworkCore.Database.Command.CommandExecuted"
                        or "Microsoft.EntityFrameworkCore.Database.Command.CommandError"
                        or "Microsoft.EntityFrameworkCore.Database.Command.CommandCanceled"));
            }
        }
    }

    public void OnNext(KeyValuePair<string, object?> value)
    {
        if (value.Value is CommandEndEventData data)
        {
            end(data);
        }
        else if (value.Value is CommandEventData executing)
        {
            start(executing);
        }
    }

    public void OnCompleted() { /* Each subscription is owned and disposed by this observer. */ }
    public void OnError(Exception error) { /* EF command failures arrive as CommandError events. */ }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            foreach (IDisposable subscription in _subscriptions)
            {
                subscription.Dispose();
            }

            _subscriptions.Clear();
        }
    }
}
