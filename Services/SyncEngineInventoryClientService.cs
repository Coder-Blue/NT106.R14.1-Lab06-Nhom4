using NT106.R14._1_Lab06_Nhom4.Client;
using NT106.R14._1_Lab06_Nhom4.Models;

namespace NT106.R14._1_Lab06_Nhom4.Services;

public sealed class SyncEngineInventoryClientService : IInventoryClientService
{
    private readonly SyncEngine _engine;
    private readonly Lock _timeLock = new();
    private readonly Dictionary<string, DateTimeOffset> _updatedAt = new(StringComparer.Ordinal);
    private bool _disposed;

    public SyncEngineInventoryClientService()
        : this(new SyncEngine())
    {
    }

    public SyncEngineInventoryClientService(SyncEngine engine)
    {
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _engine.OnConnectionStatusChanged += HandleConnectionStatusChanged;
        _engine.OnProductsUpdated += HandleProductsUpdated;
        _engine.OnNameConflict += HandleNameConflict;
        _engine.OnSyncLog += HandleSyncLog;
    }

    public bool IsOnline => _engine.IsOnline;

    public int PendingQueueCount => _engine.PendingOutboxCount;

    public string BranchId { get; private set; } = string.Empty;

    public event EventHandler<InventoryUpdatedEventArgs>? InventoryChanged;

    public event EventHandler<ConnectionStatusChangedEventArgs>? ConnectionStatusChanged;

    public event EventHandler<QueueCountChangedEventArgs>? QueueCountChanged;

    public event EventHandler<NameConflictEventArgs>? NameConflictDetected;

    public event EventHandler<ActivityLogEventArgs>? ActivityLogged;

    public IReadOnlyList<InventoryItem> GetCurrentItems() => MapItems(_engine.GetProducts());

    public Task<ConnectResult> ConnectAsync(ConnectionConfig config, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(config);
        BranchId = config.BranchId.Trim();
        _engine.Start(config.ServerIp, config.Port, config.BranchId);

        IReadOnlyList<InventoryItem> items = MapItems(_engine.GetProducts());
        InventoryChanged?.Invoke(this, new InventoryUpdatedEventArgs(items));
        QueueCountChanged?.Invoke(this, new QueueCountChangedEventArgs(_engine.PendingOutboxCount));
        ConnectionStatusChanged?.Invoke(this, new ConnectionStatusChangedEventArgs(_engine.IsOnline));
        ActivityLogged?.Invoke(
            this,
            new ActivityLogEventArgs(
                $"Đã cấu hình kết nối LAN {config.ServerIp}:{config.Port} cho chi nhánh {BranchId}.",
                DateTimeOffset.UtcNow));

        ConnectResult result = _engine.IsOnline
            ? ConnectResult.ConnectedOnline()
            : ConnectResult.StartedOffline("Đã lưu cấu hình; ứng dụng sẵn sàng bán ngoại tuyến và tự kết nối lại.");
        return Task.FromResult(result);
    }

    public Task DisconnectAsync(CancellationToken cancellationToken = default) => _engine.StopAsync();

    public Task SubmitStockDeltaAsync(string sku, int delta, CancellationToken cancellationToken = default)
    {
        _engine.EnqueueInventoryDelta(sku, delta);
        RaiseCurrentState();
        return Task.CompletedTask;
    }

    public Task RenameItemAsync(string sku, string newName, int baseVersion, CancellationToken cancellationToken = default)
    {
        _ = baseVersion;
        _engine.EnqueueRename(sku, newName);
        RaiseCurrentState();
        return Task.CompletedTask;
    }

    public Task AddItemAsync(string sku, string name, int initialQuantity, CancellationToken cancellationToken = default)
    {
        _ = sku;
        _ = name;
        _ = initialQuantity;
        throw new NotSupportedException("Thêm mặt hàng mới chưa được giao thức đồng bộ hỗ trợ. Hãy nhập thêm hàng cho mặt hàng có sẵn.");
    }

    public Task ResolveNameConflictAsync(NameConflictResolution resolution, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        if (resolution.Choice == NameConflictChoice.KeepLocal)
        {
            _engine.EnqueueRename(resolution.Sku, resolution.ResolvedName);
            RaiseCurrentState();
        }

        string choiceLabel = resolution.Choice == NameConflictChoice.KeepLocal ? "giữ tên máy này" : "dùng tên máy chủ";
        ActivityLogged?.Invoke(
            this,
            new ActivityLogEventArgs(
                $"[{DateTimeOffset.UtcNow:O}] Xử lý xung đột {resolution.Sku}: {choiceLabel} -> \"{resolution.ResolvedName}\" (phiên bản máy chủ {resolution.ServerVersion}).",
                DateTimeOffset.UtcNow));
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _engine.OnConnectionStatusChanged -= HandleConnectionStatusChanged;
        _engine.OnProductsUpdated -= HandleProductsUpdated;
        _engine.OnNameConflict -= HandleNameConflict;
        _engine.OnSyncLog -= HandleSyncLog;
        _engine.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    private void HandleConnectionStatusChanged(bool isOnline)
    {
        ConnectionStatusChanged?.Invoke(this, new ConnectionStatusChangedEventArgs(isOnline));
        QueueCountChanged?.Invoke(this, new QueueCountChangedEventArgs(_engine.PendingOutboxCount));
    }

    private void HandleProductsUpdated(IReadOnlyList<Product> products)
    {
        InventoryChanged?.Invoke(this, new InventoryUpdatedEventArgs(MapItems(products)));
        QueueCountChanged?.Invoke(this, new QueueCountChangedEventArgs(_engine.PendingOutboxCount));
    }

    private void HandleNameConflict(NameConflict conflict)
    {
        NameConflictDetected?.Invoke(
            this,
            new NameConflictEventArgs(
                conflict.TxId,
                conflict.Sku,
                conflict.LocalName,
                conflict.ServerName,
                conflict.ServerVersion));
    }

    private void HandleSyncLog(string message)
    {
        ActivityLogged?.Invoke(this, new ActivityLogEventArgs(message, DateTimeOffset.UtcNow));
    }

    private void RaiseCurrentState()
    {
        InventoryChanged?.Invoke(this, new InventoryUpdatedEventArgs(GetCurrentItems()));
        QueueCountChanged?.Invoke(this, new QueueCountChangedEventArgs(_engine.PendingOutboxCount));
    }

    private IReadOnlyList<InventoryItem> MapItems(IReadOnlyList<Product> products)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        List<InventoryItem> items = new(products.Count);
        lock (_timeLock)
        {
            foreach (Product product in products)
            {
                if (!_updatedAt.TryGetValue(product.Sku, out DateTimeOffset updated))
                {
                    updated = now;
                    _updatedAt[product.Sku] = updated;
                }

                items.Add(new InventoryItem(product.Sku, product.Name, product.Qty, product.Version, updated));
            }
        }

        return items;
    }
}
