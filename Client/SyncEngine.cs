using System.Text.Json;

namespace NT106.R14._1_Lab06_Nhom4.Client;

public sealed partial class SyncEngine : IAsyncDisposable
{
    private readonly LocalStore _store;
    private readonly string _configPath;
    private readonly object _gate = new();
    private readonly object _stateGate = new();
    private readonly object _ackGate = new();
    private readonly object _dispatchGate = new();
    private readonly SemaphoreSlim _wake = new(0, int.MaxValue);
    private readonly Dictionary<string, TaskCompletionSource<AckOutcome>> _pendingAcks =
        new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _runCts;
    private Task? _runTask;
    private Task _dispatchTail = Task.CompletedTask;
    private volatile bool _isOnline;
    private ClientConfig? _currentConfig;

    public SyncEngine()
        : this(new LocalStore(), null)
    {
    }

    public SyncEngine(LocalStore store, string? configPath = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
        _configPath = configPath ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json");
    }

    public bool MockMode { get; set; }

    public bool IsOnline => _isOnline;

    public ClientConfig? CurrentConfig
    {
        get
        {
            lock (_gate)
            {
                return _currentConfig;
            }
        }
    }

    public int PendingOutboxCount => _store.OutboxCount;

    public event Action<bool>? OnConnectionStatusChanged;

    public event Action<IReadOnlyList<Product>>? OnProductsUpdated;

    public event Action<NameConflict>? OnNameConflict;

    public event Action<string>? OnSyncLog;

    public IReadOnlyList<Product> GetProducts() => _store.GetProducts();

    public void Start(string serverIp, int port, string branchId)
    {
        if (serverIp is null)
        {
            throw new ArgumentNullException(nameof(serverIp));
        }

        if (branchId is null)
        {
            throw new ArgumentNullException(nameof(branchId));
        }

        ClientConfig config = new()
        {
            ServerIp = serverIp.Trim(),
            ServerPort = port,
            BranchId = branchId.Trim(),
        };
        config.Validate();
        config.Save(_configPath);
        bool mockMode = MockMode;
        CancellationTokenSource cts = new();
        CancellationTokenSource? oldCts;
        Task previous;
        lock (_gate)
        {
            _currentConfig = config;
            oldCts = _runCts;
            previous = _runTask ?? Task.CompletedTask;
            _runCts = cts;
            oldCts?.Cancel();
            _runTask = Task.Run(() => RunAfterAsync(previous, oldCts, config, mockMode, cts));
        }
    }

    public async Task StopAsync()
    {
        CancellationTokenSource? cts;
        Task? task;
        lock (_gate)
        {
            cts = _runCts;
            task = _runTask;
            _runCts = null;
            _runTask = null;
        }

        cts?.Cancel();
        if (task is not null)
        {
            try
            {
                await task.ConfigureAwait(false);
            }
            catch
            {
            }
        }

        cts?.Dispose();
        SetOnline(false);
    }

    public void EnqueueInventoryDelta(string sku, int delta)
    {
        if (sku is null)
        {
            throw new ArgumentNullException(nameof(sku));
        }

        if (delta == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(delta), "Delta must be non-zero.");
        }

        ClientConfig config = RequireConfig();
        DateTimeOffset now = DateTimeOffset.UtcNow;
        string txId = Guid.NewGuid().ToString();
        InventoryDeltaPayload payload = new(
            txId,
            config.BranchId,
            sku,
            delta,
            now.ToUnixTimeSeconds());
        OutboxItem item = new(
            txId,
            ProtocolMessageTypes.TxInventory,
            JsonSerializer.Serialize(payload, JsonDefaults.Wire),
            now);
        lock (_stateGate)
        {
            Product existing = _store.FindProduct(sku)
                ?? throw new KeyNotFoundException($"SKU '{sku}' is not present in local inventory.");
            _store.EnqueueOutbox(item);
            _store.UpsertProduct(existing with { Qty = existing.Qty + delta });
        }

        RaiseLog($"Queued TX_INVENTORY {txId} {sku} delta={delta}.");
        DispatchProductsSnapshot();
        Signal();
    }

    public void EnqueueRename(string sku, string newName)
    {
        if (sku is null)
        {
            throw new ArgumentNullException(nameof(sku));
        }

        if (string.IsNullOrWhiteSpace(newName))
        {
            throw new ArgumentException("New product name is required.", nameof(newName));
        }

        ClientConfig config = RequireConfig();
        string trimmedName = newName.Trim();
        DateTimeOffset now = DateTimeOffset.UtcNow;
        string txId = Guid.NewGuid().ToString();
        int baseVersion;
        lock (_stateGate)
        {
            Product existing = _store.FindProduct(sku)
                ?? throw new KeyNotFoundException($"SKU '{sku}' is not present in local inventory.");
            baseVersion = existing.Version;
            UpdateNamePayload payload = new(
                txId,
                config.BranchId,
                sku,
                trimmedName,
                baseVersion,
                now.ToUnixTimeSeconds());
            OutboxItem item = new(
                txId,
                ProtocolMessageTypes.UpdateName,
                JsonSerializer.Serialize(payload, JsonDefaults.Wire),
                now);
            _store.EnqueueOutbox(item);
            _store.UpsertProduct(existing with { Name = trimmedName });
        }

        RaiseLog($"Queued UPDATE_NAME {txId} {sku} baseVersion={baseVersion}.");
        DispatchProductsSnapshot();
        Signal();
    }

    public ValueTask DisposeAsync() => new(StopAsync());

    private ClientConfig RequireConfig()
    {
        lock (_gate)
        {
            if (_currentConfig is null)
            {
                throw new InvalidOperationException(
                    "SyncEngine.Start must be called before enqueuing operations.");
            }

            return new ClientConfig
            {
                ServerIp = _currentConfig.ServerIp,
                ServerPort = _currentConfig.ServerPort,
                BranchId = _currentConfig.BranchId,
            };
        }
    }

    private async Task RunAfterAsync(
        Task previous,
        CancellationTokenSource? previousCts,
        ClientConfig config,
        bool mockMode,
        CancellationTokenSource cts)
    {
        try
        {
            await previous.ConfigureAwait(false);
        }
        catch
        {
        }

        previousCts?.Dispose();
        try
        {
            if (mockMode)
            {
                await RunMockAsync(config, cts.Token).ConfigureAwait(false);
            }
            else
            {
                await RunRealAsync(config, cts.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            RaiseLog($"Sync engine stopped: {ex.Message}");
        }
        finally
        {
            SetOnline(false);
        }
    }

    private async Task RunRealAsync(ClientConfig config, CancellationToken ct)
    {
        await using TcpSyncClient client = new();
        client.OnConnectionStatusChanged += connected => HandleConnectionStatus(client, connected, ct);
        client.OnMessageReceived += HandleServerMessage;
        client.OnLog += RaiseLog;
        client.Start(config);
        Task flushTask = FlushLoopAsync(client, ct);
        try
        {
            await Task.Delay(Timeout.Infinite, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            FailPendingAcks(AckOutcome.Disconnected);
            await client.StopAsync().ConfigureAwait(false);
            try
            {
                await flushTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                RaiseLog($"Flush loop stopped: {ex.Message}");
            }

            SetOnline(false);
        }
    }

    private void HandleConnectionStatus(TcpSyncClient client, bool connected, CancellationToken ct)
    {
        if (ct.IsCancellationRequested)
        {
            return;
        }

        SetOnline(connected);
        if (connected)
        {
            _ = SendInitialSyncAsync(client, ct);
        }
        else
        {
            FailPendingAcks(AckOutcome.Disconnected);
            Signal();
        }
    }

    private async Task SendInitialSyncAsync(TcpSyncClient client, CancellationToken ct)
    {
        try
        {
            TcpEnvelope request = new(ProtocolMessageTypes.SyncAllReq, JsonDefaults.EmptyPayload());
            bool sent = await client.SendAsync(request, ct).ConfigureAwait(false);
            RaiseLog(sent ? "SYNC_ALL_REQ sent." : "SYNC_ALL_REQ failed to send.");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            RaiseLog($"SYNC_ALL_REQ failed: {ex.Message}");
        }

        Signal();
    }

    private async Task FlushLoopAsync(TcpSyncClient client, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                OutboxItem? head = _store.PeekOutbox();
                if (!_isOnline || head is null)
                {
                    await _wake.WaitAsync(ct).ConfigureAwait(false);
                    continue;
                }

                AckOutcome outcome = await SendAndWaitForAckAsync(client, head, ct).ConfigureAwait(false);
                if (outcome == AckOutcome.Disconnected)
                {
                    await Task.Delay(100, ct).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                RaiseLog($"Flush error: {ex.Message}");
                try
                {
                    await Task.Delay(200, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }

    private async Task<AckOutcome> SendAndWaitForAckAsync(
        TcpSyncClient client,
        OutboxItem item,
        CancellationToken ct)
    {
        TaskCompletionSource<AckOutcome> waiter = new(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_ackGate)
        {
            _pendingAcks[item.TxId] = waiter;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(item.PayloadJson);
            TcpEnvelope envelope = new(item.Type, document.RootElement.Clone());
            bool sent = await client.SendAsync(envelope, ct).ConfigureAwait(false);
            if (!sent)
            {
                return AckOutcome.Disconnected;
            }

            return await waiter.Task.WaitAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            lock (_ackGate)
            {
                if (_pendingAcks.TryGetValue(item.TxId, out TaskCompletionSource<AckOutcome>? current)
                    && ReferenceEquals(current, waiter))
                {
                    _pendingAcks.Remove(item.TxId);
                }
            }
        }
    }

    private async Task RunMockAsync(ClientConfig config, CancellationToken ct)
    {
        _ = config;
        IReadOnlyList<Product> current;
        lock (_stateGate)
        {
            if (_store.GetProducts().Count == 0)
            {
                _store.ReplaceProducts([new Product("SKU-100", "But bi", 50, 1)]);
            }

            current = _store.GetProducts();
        }

        SetOnline(true);
        RaiseLog("Mock mode enabled; no network connection is used.");
        DispatchEvent(OnProductsUpdated, current, nameof(OnProductsUpdated));
        while (!ct.IsCancellationRequested)
        {
            try
            {
                OutboxItem? head = _store.PeekOutbox();
                if (!_isOnline || head is null)
                {
                    await _wake.WaitAsync(ct).ConfigureAwait(false);
                    continue;
                }

                await Task.Delay(50, ct).ConfigureAwait(false);
                ProcessMockItem(head);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                RaiseLog($"Mock flush error: {ex.Message}");
                try
                {
                    await Task.Delay(100, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        SetOnline(false);
    }

}
