using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using NT106.R14._1_Lab06_Nhom4.Client;

namespace ClientCore.Tests;

public static class TestUtil
{
    private static readonly JsonSerializerOptions WireOptions = CreateWireOptions();

    public static JsonElement Json(string raw) => JsonDocument.Parse(raw).RootElement.Clone();

    public static JsonElement EmptyObject() => JsonSerializer.SerializeToElement(new Dictionary<string, object>());

    public static async Task WaitUntilAsync(Func<bool> condition, int timeoutMs = 6000)
    {
        Stopwatch stopwatch = Stopwatch.StartNew();
        while (!condition())
        {
            if (stopwatch.ElapsedMilliseconds > timeoutMs)
            {
                throw new TimeoutException($"Condition not met within {timeoutMs} ms.");
            }

            await Task.Delay(20);
        }
    }

    public static int UnusedLoopbackPort()
    {
        TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    public static TempDirectory NewTempDirectory() => new();

    private static JsonSerializerOptions CreateWireOptions() =>
        new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
}

public sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        Path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "nt106-f2-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch
        {
        }
    }
}

public sealed class FakeSyncServer : IAsyncDisposable
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions WireOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _acceptTask;
    private readonly object _gate = new();
    private readonly List<FakeConnection> _connections = [];
    private readonly ConcurrentQueue<TcpEnvelope> _received = new();
    private readonly ConcurrentQueue<string> _rawLines = new();

    public FakeSyncServer()
    {
        _listener.Start();
        _acceptTask = Task.Run(AcceptLoopAsync);
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public bool AutoPong { get; set; } = true;

    public Func<TcpEnvelope, FakeConnection, Task>? OnEnvelope { get; set; }

    public IReadOnlyList<TcpEnvelope> Received => [.. _received];

    public IReadOnlyList<string> RawLines => [.. _rawLines];

    public FakeConnection? Latest
    {
        get
        {
            lock (_gate)
            {
                return _connections.Count > 0 ? _connections[^1] : null;
            }
        }
    }

    public IReadOnlyList<FakeConnection> Connections
    {
        get
        {
            lock (_gate)
            {
                return [.. _connections];
            }
        }
    }

    public async Task BroadcastAsync(TcpEnvelope envelope)
    {
        foreach (FakeConnection connection in Connections)
        {
            try
            {
                await connection.SendAsync(envelope);
            }
            catch
            {
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        _listener.Stop();
        foreach (FakeConnection connection in Connections)
        {
            connection.Close();
        }

        try
        {
            await _acceptTask;
        }
        catch
        {
        }

        _cts.Dispose();
    }

    private async Task AcceptLoopAsync()
    {
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                TcpClient client = await _listener.AcceptTcpClientAsync(_cts.Token);
                FakeConnection connection = new(client);
                lock (_gate)
                {
                    _connections.Add(connection);
                }

                _ = Task.Run(() => ReadLoopAsync(connection));
            }
        }
        catch
        {
        }
    }

    private async Task ReadLoopAsync(FakeConnection connection)
    {
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                string? line = await connection.Reader.ReadLineAsync(_cts.Token);
                if (line is null)
                {
                    break;
                }

                _rawLines.Enqueue(line);
                TcpEnvelope? envelope;
                try
                {
                    envelope = JsonSerializer.Deserialize<TcpEnvelope>(line, WireOptions);
                }
                catch (JsonException)
                {
                    break;
                }

                if (envelope is null)
                {
                    break;
                }

                _received.Enqueue(envelope);
                if (envelope.Type == ProtocolMessageTypes.Ping)
                {
                    if (AutoPong)
                    {
                        await connection.SendAsync(
                            new TcpEnvelope(ProtocolMessageTypes.Pong, TestUtil.EmptyObject()));
                    }

                    continue;
                }

                if (OnEnvelope is not null)
                {
                    await OnEnvelope(envelope, connection);
                }
            }
        }
        catch
        {
        }
        finally
        {
            connection.Close();
        }
    }
}

public sealed class FakeConnection
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions WireOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly TcpClient _client;
    private readonly StreamWriter _writer;
    private readonly SemaphoreSlim _sendGate = new(1, 1);

    public FakeConnection(TcpClient client)
    {
        _client = client;
        NetworkStream stream = client.GetStream();
        Reader = new StreamReader(stream, Utf8NoBom, false, 4096, true);
        _writer = new StreamWriter(stream, Utf8NoBom, 4096, true) { NewLine = "\n", AutoFlush = false };
    }

    public StreamReader Reader { get; }

    public Task SendAsync(TcpEnvelope envelope) =>
        SendRawAsync(JsonSerializer.Serialize(envelope, WireOptions));

    public async Task SendRawAsync(string line)
    {
        await _sendGate.WaitAsync();
        try
        {
            await _writer.WriteAsync(line + "\n");
            await _writer.FlushAsync();
        }
        finally
        {
            _sendGate.Release();
        }
    }

    public void Close()
    {
        try
        {
            _client.Close();
        }
        catch
        {
        }
    }
}
