using System.Net;
using System.Net.Sockets;

namespace Lab06.Server.Network;

public sealed class TcpServer(int port, ConnectionHub hub, MessageRouter router, TimeSpan idleTimeout)
{
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var listener = new TcpListener(IPAddress.Any, port);
        listener.Start();
        ServerLog.Info($"Listening on 0.0.0.0:{port}");
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var tcpClient = await listener.AcceptTcpClientAsync(cancellationToken);
                _ = HandleClientAsync(tcpClient, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            listener.Stop();
        }
    }

    // Each client runs on its own task, so a slow snapshot for one client never blocks the others.
    private async Task HandleClientAsync(TcpClient tcpClient, CancellationToken cancellationToken)
    {
        ClientConnection client;
        try
        {
            client = new ClientConnection(tcpClient);
        }
        catch (Exception ex) when (ex is SocketException or InvalidOperationException or ObjectDisposedException)
        {
            ServerLog.Warn($"Connection dropped during accept: {ex.Message}");
            tcpClient.Dispose();
            return;
        }

        await using var ownedClient = client;
        hub.Add(client);
        ServerLog.Info($"{client.Name}: connected ({hub.Count} online)");
        try
        {
            await client.RunAsync(router.DispatchAsync, idleTimeout, cancellationToken);
        }
        catch (Exception ex)
        {
            ServerLog.Warn($"{client.Name}: connection error: {ex.Message}");
        }
        finally
        {
            hub.Remove(client);
            ServerLog.Info($"{client.Name}: disconnected ({hub.Count} online)");
        }
    }
}
