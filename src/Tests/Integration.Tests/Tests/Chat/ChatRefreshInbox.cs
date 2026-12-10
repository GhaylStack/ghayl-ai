using System.Threading.Channels;
using Microsoft.AspNetCore.SignalR.Client;

namespace Integration.Tests.Tests.Chat;

internal sealed class ChatRefreshInbox : IDisposable
{
    private readonly Channel<bool> _received = Channel.CreateBounded<bool>(new BoundedChannelOptions(8) { FullMode = BoundedChannelFullMode.DropWrite });
    private readonly IDisposable _subscription;

    internal ChatRefreshInbox(HubConnection connection)
        => _subscription = connection.On("ChatMessagesChanged", () => { _received.Writer.TryWrite(true); });

    internal async Task<bool> ReceiveAsync(TimeSpan timeout)
    {
        using var deadline = new CancellationTokenSource(timeout);
        try
        {
            return await _received.Reader.ReadAsync(deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        {
            return false;
        }
    }

    public void Dispose() => _subscription.Dispose();
}
