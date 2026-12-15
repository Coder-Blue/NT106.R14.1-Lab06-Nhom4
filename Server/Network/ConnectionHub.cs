using System.Collections.Concurrent;
using Lab06.Shared.Protocol;

namespace Lab06.Server.Network;

public sealed class ConnectionHub
{
    private readonly ConcurrentDictionary<Guid, ClientConnection> _clients = new();

    public int Count => _clients.Count;

    public void Add(ClientConnection client) => _clients[client.Id] = client;

    public void Remove(ClientConnection client) => _clients.TryRemove(client.Id, out _);

    // Sent to every connected client, including the sender, so all of them take qty from the server.
    public void Broadcast<TPayload>(string type, TPayload payload)
    {
        var line = WireCodec.Encode(type, payload);
        foreach (var client in _clients.Values)
        {
            client.EnqueueLine(line);
        }
    }
}
