using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;

namespace Tutoring.Api.Features.LiveLessons.Whiteboard;

// The API currently runs as one instance. Keep the actual connections so deletion
// can abort them on the server without depending on a cooperative client.
public sealed class WhiteboardConnections
{
    private readonly ConcurrentDictionary<string, Connection> _connections = new();

    public void Add(Guid accountId, HubCallerContext context)
    {
        _connections[context.ConnectionId] = new Connection(accountId, context);
    }

    public void Remove(string connectionId)
    {
        _connections.TryRemove(connectionId, out _);
    }

    public void Disconnect(Guid accountId)
    {
        foreach (var connection in _connections.Values)
        {
            if (connection.AccountId == accountId)
            {
                connection.Context.Abort();
            }
        }
    }

    private sealed record Connection(Guid AccountId, HubCallerContext Context);
}
