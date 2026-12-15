using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace NT106.R14._1_Lab06_Nhom4.Client;

public sealed class TcpSyncClient : IAsyncDisposable
{
    public static readonly TimeSpan ConnectTimeout = TimeSpan.FromMilliseconds(2000);
    public static readonly TimeSpan HeartbeatInterval = TimeSpan.FromMilliseconds(1500);
    public static readonly TimeSpan PongTimeout = TimeSpan.FromMilliseconds(3000);
    public static readonly TimeSpan ReconnectDelay = TimeSpan.FromMilliseconds(2000);
    public const int SocketTimeoutMilliseconds = 2500;
    public const int MaxFrameBytes = 1024 * 1024;

    private static readonly TimeSpan PongCheckInterval = TimeSpan.FromMilliseconds(200);
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private readonly object _gate = new();
    private CancellationTokenSource? _lifetimeCts;
    private Task? _loopTask;
    private Session? _session;
    private long _generation;
    private volatile bool _isConnected;

    public event Action<bool>? OnConnectionStatusChanged;

    public event Action<TcpEnvelope>? OnMessageReceived;

    public event Action<string>? OnLog;

    public bool IsConnected => _isConnected;

    public bool IsRunning
    {
        get
        {
            lock (_gate)
            {
                return _loopTask is { IsCompleted: false };
            }
        }
    }

    public void Start(ClientConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Validate();
        ClientConfig snapshot = new()
        {
            ServerIp = config.ServerIp.Trim(),
            ServerPort = config.ServerPort,
            BranchId = config.BranchId.Trim(),
        };

        CancellationTokenSource cts = new();
        bool notifyOffline;
        long generation;
        lock (_gate)
        {
            _generation++;
            generation = _generation;
            _lifetimeCts?.Cancel();
            _lifetimeCts = cts;
            notifyOffline = _isConnected;
            if (notifyOffline)
            {
                _isConnected = false;
            }
        }

        if (notifyOffline)
        {
            Publish(OnConnectionStatusChanged, false, nameof(OnConnectionStatusChanged));
        }

        lock (_gate)
        {
            if (generation != _generation || !ReferenceEquals(_lifetimeCts, cts))
            {
                cts.Dispose();
                return;
            }

            _loopTask = Task.Run(() => ConnectionLoopAsync(snapshot, generation, cts.Token));
        }
    }

    public async Task StopAsync()
    {
        CancellationTokenSource? cts;
        Task? loop;
        Session? session;
        long generation;
        lock (_gate)
        {
            cts = _lifetimeCts;
            loop = _loopTask;
            session = _session;
            generation = _generation;
            _lifetimeCts = null;
            _loopTask = null;
            _session = null;
        }

        cts?.Cancel();
        session?.Close();
        if (loop is not null)
        {
            try
            {
                await loop.ConfigureAwait(false);
            }
            catch
            {
            }
        }

        SetConnectedIfCurrent(false, generation);
        cts?.Dispose();
    }

    public async Task<bool> SendAsync(TcpEnvelope envelope, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        Session? session;
        lock (_gate)
        {
            session = _session;
        }

        if (session is null || !_isConnected)
        {
            return false;
        }

        try
        {
            await SendRawAsync(session, envelope, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Publish(OnLog, $"Send failed: {ex.Message}", nameof(OnLog));
            session.Close();
            return false;
        }
    }

    public ValueTask DisposeAsync() => new(StopAsync());

    private async Task ConnectionLoopAsync(ClientConfig config, long generation, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            Session? session = null;
            try
            {
                TcpClient client = new();
                try
                {
                    using CancellationTokenSource connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    connectCts.CancelAfter(ConnectTimeout);
                    await client.ConnectAsync(config.ServerIp, config.ServerPort, connectCts.Token)
                        .ConfigureAwait(false);
                }
                catch
                {
                    client.Dispose();
                    throw;
                }

                client.NoDelay = true;
                client.ReceiveTimeout = SocketTimeoutMilliseconds;
                client.SendTimeout = SocketTimeoutMilliseconds;
                NetworkStream stream = client.GetStream();
                StreamReader reader = new(
                    stream,
                    Utf8NoBom,
                    detectEncodingFromByteOrderMarks: false,
                    bufferSize: 4096,
                    leaveOpen: true);
                StreamWriter writer = new(stream, Utf8NoBom, bufferSize: 4096, leaveOpen: true)
                {
                    NewLine = "\n",
                    AutoFlush = false,
                };
                session = new Session(client, stream, reader, writer);
                lock (_gate)
                {
                    if (generation != _generation)
                    {
                        session.Close();
                        break;
                    }

                    _session = session;
                }

                Interlocked.Exchange(ref session.LastPongTicks, Stopwatch.GetTimestamp());
                SetConnectedIfCurrent(true, generation);
                Publish(OnLog, $"Connected to {config.ServerIp}:{config.ServerPort}.", nameof(OnLog));
                using CancellationTokenSource sessionCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                Task readerTask = ReaderLoopAsync(session, sessionCts.Token);
                Task heartbeatTask = HeartbeatLoopAsync(session, sessionCts.Token);
                Task completed = await Task.WhenAny(readerTask, heartbeatTask).ConfigureAwait(false);
                sessionCts.Cancel();
                session.Close();
                await LogCompletedAsync(completed, ct).ConfigureAwait(false);
                await IgnoreAsync(readerTask).ConfigureAwait(false);
                await IgnoreAsync(heartbeatTask).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (OperationCanceledException)
            {
                Publish(OnLog, $"Connection to {config.ServerIp}:{config.ServerPort} timed out.", nameof(OnLog));
            }
            catch (Exception ex)
            {
                Publish(OnLog, $"Connection error: {ex.Message}", nameof(OnLog));
            }
            finally
            {
                if (session is not null)
                {
                    session.Close();
                    lock (_gate)
                    {
                        if (ReferenceEquals(_session, session))
                        {
                            _session = null;
                        }
                    }
                }

                SetConnectedIfCurrent(false, generation);
            }

            if (ct.IsCancellationRequested)
            {
                break;
            }

            try
            {
                await Task.Delay(ReconnectDelay, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        SetConnectedIfCurrent(false, generation);
    }

    private async Task ReaderLoopAsync(Session session, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            string? line = await session.Reader.ReadLineAsync(ct).ConfigureAwait(false);
            if (line is null)
            {
                throw new IOException("Server closed the connection.");
            }

            if (line.Length == 0)
            {
                continue;
            }

            if (line.Length > MaxFrameBytes)
            {
                throw new InvalidDataException($"Frame exceeds {MaxFrameBytes} characters.");
            }

            TcpEnvelope? envelope;
            try
            {
                envelope = JsonSerializer.Deserialize<TcpEnvelope>(line, JsonDefaults.Wire);
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException("Malformed JSON frame.", ex);
            }

            if (envelope is null || string.IsNullOrWhiteSpace(envelope.Type))
            {
                throw new InvalidDataException("Envelope type is missing.");
            }

            if (string.Equals(envelope.Type, ProtocolMessageTypes.Pong, StringComparison.Ordinal))
            {
                Interlocked.Exchange(ref session.LastPongTicks, Stopwatch.GetTimestamp());
                continue;
            }

            Publish(OnMessageReceived, envelope, nameof(OnMessageReceived));
        }
    }

    private async Task HeartbeatLoopAsync(Session session, CancellationToken ct)
    {
        TcpEnvelope ping = new(ProtocolMessageTypes.Ping, JsonDefaults.EmptyPayload());
        while (!ct.IsCancellationRequested)
        {
            await SendRawAsync(session, ping, ct).ConfigureAwait(false);
            Stopwatch interval = Stopwatch.StartNew();
            while (interval.Elapsed < HeartbeatInterval)
            {
                ThrowIfPongTimedOut(session);
                TimeSpan remaining = HeartbeatInterval - interval.Elapsed;
                TimeSpan delay = remaining < PongCheckInterval ? remaining : PongCheckInterval;
                if (delay > TimeSpan.Zero)
                {
                    await Task.Delay(delay, ct).ConfigureAwait(false);
                }
            }

            ThrowIfPongTimedOut(session);
        }
    }

    private static void ThrowIfPongTimedOut(Session session)
    {
        long lastPong = Interlocked.Read(ref session.LastPongTicks);
        if (Stopwatch.GetElapsedTime(lastPong) > PongTimeout)
        {
            throw new TimeoutException($"No PONG within {PongTimeout.TotalMilliseconds:F0} ms.");
        }
    }

    private static async Task SendRawAsync(Session session, TcpEnvelope envelope, CancellationToken ct)
    {
        string json = JsonSerializer.Serialize(envelope, JsonDefaults.Wire);
        if (json.Length > MaxFrameBytes)
        {
            throw new InvalidDataException($"Frame exceeds {MaxFrameBytes} characters.");
        }

        await session.SendGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            using CancellationTokenSource timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(SocketTimeoutMilliseconds);
            try
            {
                await session.Writer.WriteAsync(json.AsMemory(), timeoutCts.Token).ConfigureAwait(false);
                await session.Writer.WriteAsync("\n".AsMemory(), timeoutCts.Token).ConfigureAwait(false);
                await session.Writer.FlushAsync(timeoutCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new TimeoutException("Socket send timed out.");
            }
        }
        finally
        {
            session.SendGate.Release();
        }
    }

    private async Task LogCompletedAsync(Task completed, CancellationToken ct)
    {
        try
        {
            await completed.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            if (!ct.IsCancellationRequested)
            {
                Publish(OnLog, $"Connection lost: {ex.Message}", nameof(OnLog));
            }
        }
    }

    private static async Task IgnoreAsync(Task task)
    {
        try
        {
            await task.ConfigureAwait(false);
        }
        catch
        {
        }
    }

    private void SetConnectedIfCurrent(bool connected, long generation)
    {
        bool changed = false;
        lock (_gate)
        {
            if (generation != _generation || _isConnected == connected)
            {
                return;
            }

            _isConnected = connected;
            changed = true;
        }

        if (changed)
        {
            Publish(OnConnectionStatusChanged, connected, nameof(OnConnectionStatusChanged));
        }
    }

    private void Publish<T>(Action<T>? handlers, T argument, string eventName)
    {
        if (handlers is null)
        {
            return;
        }

        foreach (Action<T> handler in handlers.GetInvocationList().Cast<Action<T>>())
        {
            try
            {
                handler(argument);
            }
            catch (Exception ex)
            {
                if (eventName != nameof(OnLog))
                {
                    RaiseLogSafely($"{eventName} handler failed: {ex.Message}");
                }
            }
        }
    }

    private void RaiseLogSafely(string message)
    {
        Action<string>? handlers = OnLog;
        if (handlers is null)
        {
            return;
        }

        foreach (Action<string> handler in handlers.GetInvocationList().Cast<Action<string>>())
        {
            try
            {
                handler(message);
            }
            catch
            {
            }
        }
    }

    private sealed class Session(TcpClient client, NetworkStream stream, StreamReader reader, StreamWriter writer)
    {
        public TcpClient Client { get; } = client;

        public StreamReader Reader { get; } = reader;

        public StreamWriter Writer { get; } = writer;

        public SemaphoreSlim SendGate { get; } = new(1, 1);

        public long LastPongTicks;

        public void Close()
        {
            try
            {
                Client.Close();
            }
            catch
            {
            }

            try
            {
                stream.Dispose();
            }
            catch
            {
            }

            try
            {
                Reader.Dispose();
            }
            catch
            {
            }

            try
            {
                Writer.Dispose();
            }
            catch
            {
            }
        }
    }
}
