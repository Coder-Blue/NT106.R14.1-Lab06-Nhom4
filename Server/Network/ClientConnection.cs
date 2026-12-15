using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Lab06.Shared.Protocol;

namespace Lab06.Server.Network;

// One reader loop and one writer loop per client. Outgoing frames go through a channel, so
// enqueueing never blocks the caller, even when this client's network is dead.
public sealed class ClientConnection : IAsyncDisposable
{
    private readonly TcpClient _tcpClient;
    private readonly NetworkStream _stream;
    private readonly Channel<string> _outgoing = Channel.CreateUnbounded<string>(
        new UnboundedChannelOptions { SingleReader = true });
    private readonly CancellationTokenSource _lifetime = new();

    public ClientConnection(TcpClient tcpClient)
    {
        _tcpClient = tcpClient;
        _tcpClient.NoDelay = true;
        _stream = tcpClient.GetStream();
        Name = TryGetRemoteName(tcpClient) ?? Id.ToString();
    }

    public Guid Id { get; } = Guid.NewGuid();

    public string Name { get; }

    public void Enqueue<TPayload>(string type, TPayload payload) => EnqueueLine(WireCodec.Encode(type, payload));

    public void EnqueueLine(string line) => _outgoing.Writer.TryWrite(line);

    public async Task RunAsync(
        Func<ClientConnection, Envelope, CancellationToken, Task> dispatchAsync,
        TimeSpan idleTimeout,
        CancellationToken serverToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(serverToken, _lifetime.Token);
        var writerTask = WriteLoopAsync(linked.Token);
        try
        {
            await ReadLoopAsync(dispatchAsync, idleTimeout, linked.Token);
        }
        finally
        {
            await _lifetime.CancelAsync();
            _outgoing.Writer.TryComplete();
            await writerTask;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _lifetime.CancelAsync();
        _tcpClient.Dispose();
        _lifetime.Dispose();
    }

    private static string? TryGetRemoteName(TcpClient tcpClient)
    {
        try
        {
            return tcpClient.Client.RemoteEndPoint?.ToString();
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
        {
            return null;
        }
    }

    private async Task ReadLoopAsync(
        Func<ClientConnection, Envelope, CancellationToken, Task> dispatchAsync,
        TimeSpan idleTimeout,
        CancellationToken cancellationToken)
    {
        var reader = new FrameReader(_stream);
        while (!cancellationToken.IsCancellationRequested)
        {
            string? line;
            using (var idle = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                // A pulled cable produces no FIN, so silence is the only signal: clients PING every second.
                idle.CancelAfter(idleTimeout);
                try
                {
                    line = await reader.ReadFrameAsync(idle.Token);
                }
                catch (OperationCanceledException)
                {
                    if (!cancellationToken.IsCancellationRequested)
                    {
                        ServerLog.Warn($"{Name}: no data for {idleTimeout.TotalSeconds:0}s, closing");
                    }

                    return;
                }
                catch (Exception ex) when (ex is IOException or SocketException or InvalidDataException)
                {
                    ServerLog.Warn($"{Name}: read failed: {ex.Message}");
                    return;
                }
            }

            if (line is null)
            {
                return;
            }

            Envelope envelope;
            try
            {
                envelope = WireCodec.Decode(line);
            }
            catch (Exception ex) when (ex is JsonException or InvalidDataException)
            {
                ServerLog.Warn($"{Name}: malformed frame ignored: {ex.Message}");
                continue;
            }

            await dispatchAsync(this, envelope, cancellationToken);
        }
    }

    private async Task WriteLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var line in _outgoing.Reader.ReadAllAsync(cancellationToken))
            {
                var bytes = Encoding.UTF8.GetBytes(line + "\n");
                await _stream.WriteAsync(bytes, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException)
        {
            ServerLog.Warn($"{Name}: write failed: {ex.Message}");
            await _lifetime.CancelAsync();
        }
    }
}
