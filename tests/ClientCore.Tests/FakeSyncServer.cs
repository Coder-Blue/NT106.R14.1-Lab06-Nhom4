using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using NT106.R14._1_Lab06_Nhom4.Client;

namespace ClientCore.Tests;

public sealed class FakeSyncServer : IAsyncDisposable
{
    private const int MaxInboundLineBytes = 4 * 1024 * 1024;

    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _acceptLoop;
    private readonly List<ClientConnection> _connections = [];
    private readonly object _connectionsLock = new();
    private readonly List<string> _rawLines = [];
    private readonly List<TcpEnvelope> _envelopes = [];
    private readonly object _historyLock = new();
    private readonly Channel<string> _rawLineChannel = Channel.CreateUnbounded<string>();
    private readonly Channel<TcpEnvelope> _receivedChannel = Channel.CreateUnbounded<TcpEnvelope>();
    private int _acceptedConnections;
    private int _disposed;
    private Exception? _lastError;

    public FakeSyncServer()
    {
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _acceptLoop = Task.Run(AcceptLoopAsync);
    }

    public int Port { get; }
    public bool AutoPong { get; set; } = true;
    public Func<ClientConnection, TcpEnvelope, Task>? OnEnvelope { get; set; }
    public int AcceptedConnections => Volatile.Read(ref _acceptedConnections);
    public Exception? LastError => Volatile.Read(ref _lastError);

    public IReadOnlyList<string> AllRawLines
    {
        get
        {
            lock (_historyLock)
            {
                return _rawLines.ToArray();
            }
        }
    }

    public IReadOnlyList<TcpEnvelope> AllEnvelopes
    {
        get
        {
            lock (_historyLock)
            {
                return _envelopes.ToArray();
            }
        }
    }

    public ClientConnection? ActiveConnection
    {
        get
        {
            lock (_connectionsLock)
            {
                return _connections.LastOrDefault(c => !c.IsClosed);
            }
        }
    }

    public IReadOnlyList<ClientConnection> ActiveConnections
    {
        get
        {
            lock (_connectionsLock)
            {
                return _connections.Where(c => !c.IsClosed).ToArray();
            }
        }
    }

    public ValueTask<bool> WaitForReceivedAsync(CancellationToken cancellationToken = default)
        => _receivedChannel.Reader.WaitToReadAsync(cancellationToken);

    public bool TryReadReceived(out TcpEnvelope? envelope)
        => _receivedChannel.Reader.TryRead(out envelope);

    public ValueTask<bool> WaitForRawLineAsync(CancellationToken cancellationToken = default)
        => _rawLineChannel.Reader.WaitToReadAsync(cancellationToken);

    public bool TryReadRawLine(out string? line)
        => _rawLineChannel.Reader.TryRead(out line);

    public void DropActiveConnections()
    {
        foreach (ClientConnection connection in ActiveConnections)
        {
            connection.Close();
        }
    }

    public async Task SendJsonToAllAsync(string type, string payloadJson, CancellationToken cancellationToken = default)
    {
        ClientConnection[] connections = ActiveConnections.ToArray();
        var sends = connections.Select(async connection =>
        {
            try
            {
                await connection.SendAsync(type, payloadJson, cancellationToken).ConfigureAwait(false);
            }
            catch (IOException)
            {
                connection.Close();
            }
            catch (ObjectDisposedException)
            {
                connection.Close();
            }
            catch (SocketException)
            {
                connection.Close();
            }
        });
        await Task.WhenAll(sends).ConfigureAwait(false);
    }

    private async Task AcceptLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (SocketException)
            {
                if (_cts.IsCancellationRequested)
                {
                    break;
                }
                continue;
            }
            client.NoDelay = true;
            int id = Interlocked.Increment(ref _acceptedConnections);
            var connection = new ClientConnection(client, id);
            lock (_connectionsLock)
            {
                _connections.Add(connection);
            }
            connection.ReadTask = Task.Run(() => ReadLoopAsync(connection, _cts.Token));
        }
    }

    private async Task ReadLoopAsync(ClientConnection connection, CancellationToken cancellationToken)
    {
        var buffer = new byte[4096];
        using var lineBuffer = new MemoryStream();
        try
        {
            while (!cancellationToken.IsCancellationRequested && !connection.IsClosed)
            {
                int read = await connection.Stream.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }
                for (int i = 0; i < read; i++)
                {
                    byte value = buffer[i];
                    if (value == (byte)'\n')
                    {
                        string rawLine = Encoding.UTF8.GetString(lineBuffer.GetBuffer(), 0, (int)lineBuffer.Length);
                        lineBuffer.SetLength(0);
                        await ProcessLineAsync(connection, rawLine, cancellationToken).ConfigureAwait(false);
                        if (connection.IsClosed)
                        {
                            break;
                        }
                    }
                    else
                    {
                        lineBuffer.WriteByte(value);
                        if (lineBuffer.Length > MaxInboundLineBytes)
                        {
                            connection.Close();
                            break;
                        }
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (IOException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
        catch (SocketException)
        {
        }
        catch (Exception ex)
        {
            Volatile.Write(ref _lastError, ex);
            connection.Close();
        }
        finally
        {
            connection.MarkClosed();
            connection.DisposeSocket();
        }
    }

    private async Task ProcessLineAsync(ClientConnection connection, string rawLine, CancellationToken cancellationToken)
    {
        lock (_historyLock)
        {
            _rawLines.Add(rawLine);
        }
        _rawLineChannel.Writer.TryWrite(rawLine);

        TcpEnvelope? envelope = TryParseEnvelope(rawLine);
        if (envelope is null)
        {
            return;
        }
        lock (_historyLock)
        {
            _envelopes.Add(envelope);
        }
        _receivedChannel.Writer.TryWrite(envelope);

        if (envelope.Type == ProtocolMessageTypes.Ping)
        {
            if (AutoPong)
            {
                await connection.SendAsync(ProtocolMessageTypes.Pong, "{}", cancellationToken).ConfigureAwait(false);
            }
            return;
        }

        Func<ClientConnection, TcpEnvelope, Task>? handler = OnEnvelope;
        if (handler is not null)
        {
            await handler(connection, envelope).ConfigureAwait(false);
        }
    }

    private static TcpEnvelope? TryParseEnvelope(string rawLine)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(rawLine);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("type", out JsonElement typeElement))
            {
                return null;
            }
            string? type = typeElement.GetString();
            if (string.IsNullOrEmpty(type))
            {
                return null;
            }
            JsonElement payload = root.TryGetProperty("payload", out JsonElement payloadElement)
                ? payloadElement.Clone()
                : TestData.ParseJson("{}");
            return new TcpEnvelope(type, payload);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }
        _cts.Cancel();
        try
        {
            _listener.Stop();
        }
        catch (SocketException)
        {
        }
        ClientConnection[] connections;
        lock (_connectionsLock)
        {
            connections = _connections.ToArray();
        }
        foreach (ClientConnection connection in connections)
        {
            connection.Close();
        }
        try
        {
            await _acceptLoop.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
        Task[] readers = connections.Select(c => c.ReadTask).ToArray();
        try
        {
            await Task.WhenAll(readers).WaitAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
        }
        catch (Exception)
        {
        }
        _cts.Dispose();
    }
}

public sealed class ClientConnection
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private readonly TcpClient _client;
    private readonly NetworkStream _stream;
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private int _closed;

    internal ClientConnection(TcpClient client, int id)
    {
        _client = client;
        _stream = client.GetStream();
        Id = id;
    }

    public int Id { get; }
    public bool IsClosed => Volatile.Read(ref _closed) != 0;
    internal NetworkStream Stream => _stream;
    internal Task ReadTask { get; set; } = Task.CompletedTask;

    public async Task SendAsync(string type, string payloadJson, CancellationToken cancellationToken = default)
    {
        string line = $"{{\"type\":\"{type}\",\"payload\":{payloadJson}}}";
        await SendRawAsync(line, cancellationToken).ConfigureAwait(false);
    }

    public async Task SendRawAsync(string line, CancellationToken cancellationToken = default)
    {
        byte[] bytes = Utf8NoBom.GetBytes(line + "\n");
        await _sendLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await _stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
            await _stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _sendLock.Release();
        }
    }

    public void Close()
    {
        if (Interlocked.Exchange(ref _closed, 1) == 0)
        {
            try
            {
                _client.Close();
            }
            catch (Exception)
            {
            }
        }
    }

    internal void MarkClosed() => Interlocked.Exchange(ref _closed, 1);

    internal void DisposeSocket()
    {
        try
        {
            _client.Dispose();
        }
        catch (Exception)
        {
        }
    }
}
