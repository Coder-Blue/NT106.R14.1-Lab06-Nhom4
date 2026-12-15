using NT106.R14._1_Lab06_Nhom4.Models;

namespace NT106.R14._1_Lab06_Nhom4.Services;

// TODO(F2): Replace this UI-preview stub with the real TCP socket + disk outbox client service in Program.cs.
public sealed class PlaceholderInventoryClientService : IInventoryClientService
{
    private readonly Lock _syncLock = new();
    private readonly List<InventoryItem> _items =
    [
        new("SKU-100", "Bút bi", 50, 1, DateTimeOffset.Now),
        new("SKU-101", "Vở 200 trang", 80, 1, DateTimeOffset.Now),
        new("SKU-102", "Thước kẻ 20cm", 40, 1, DateTimeOffset.Now)
    ];

    public bool IsOnline { get; private set; }

    public int PendingQueueCount { get; private set; }

    public string BranchId { get; private set; } = string.Empty;

    public event EventHandler<InventoryUpdatedEventArgs>? InventoryChanged;

    public event EventHandler<ConnectionStatusChangedEventArgs>? ConnectionStatusChanged;

    public event EventHandler<QueueCountChangedEventArgs>? QueueCountChanged;

    public event EventHandler<NameConflictEventArgs>? NameConflictDetected;

    public event EventHandler<ActivityLogEventArgs>? ActivityLogged;

    public IReadOnlyList<InventoryItem> GetCurrentItems()
    {
        lock (_syncLock)
        {
            return _items.ToList();
        }
    }

    public Task<ConnectResult> ConnectAsync(ConnectionConfig config, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(config);

        // TODO(F2): Open raw TCP socket to config.ServerIp:config.Port, load persisted outbox, and send SYNC_ALL_REQ.
        BranchId = config.BranchId;
        IsOnline = false;
        ConnectionStatusChanged?.Invoke(this, new ConnectionStatusChangedEventArgs(false, "Chưa gắn tầng mạng TCP (F2)"));
        QueueCountChanged?.Invoke(this, new QueueCountChangedEventArgs(PendingQueueCount));
        InventoryChanged?.Invoke(this, new InventoryUpdatedEventArgs(GetCurrentItems()));
        ActivityLogged?.Invoke(
            this,
            new ActivityLogEventArgs(
                $"Chế độ xem trước giao diện ({config.ServerIp}:{config.Port}) - chờ tích hợp dịch vụ TCP F2.",
                DateTimeOffset.Now));

        return Task.FromResult(ConnectResult.StartedOffline("Chờ tích hợp tầng mạng TCP (F2)."));
    }

    public Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        IsOnline = false;
        return Task.CompletedTask;
    }

    public Task SubmitStockDeltaAsync(string sku, int delta, CancellationToken cancellationToken = default)
    {
        // TODO(F2): Persist TX_INVENTORY with client-generated tx_id and signed delta to disk outbox before returning.
        List<InventoryItem> snapshot;
        int queueCount;

        lock (_syncLock)
        {
            int index = _items.FindIndex(item => string.Equals(item.Sku, sku, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
            {
                throw new InvalidOperationException($"Không tìm thấy mặt hàng có mã {sku}.");
            }

            InventoryItem current = _items[index];
            _items[index] = current with
            {
                Quantity = current.Quantity + delta,
                LastUpdated = DateTimeOffset.Now
            };

            if (!IsOnline)
            {
                PendingQueueCount++;
            }

            snapshot = _items.ToList();
            queueCount = PendingQueueCount;
        }

        QueueCountChanged?.Invoke(this, new QueueCountChangedEventArgs(queueCount));
        InventoryChanged?.Invoke(this, new InventoryUpdatedEventArgs(snapshot));
        return Task.CompletedTask;
    }

    public Task RenameItemAsync(string sku, string newName, int baseVersion, CancellationToken cancellationToken = default)
    {
        // TODO(F2): Persist UPDATE_NAME with tx_id and base_version to disk outbox; raise NameConflictDetected on CONFLICT_NAME.
        List<InventoryItem> snapshot;
        int queueCount;

        lock (_syncLock)
        {
            int index = _items.FindIndex(item => string.Equals(item.Sku, sku, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
            {
                throw new InvalidOperationException($"Không tìm thấy mặt hàng có mã {sku}.");
            }

            InventoryItem current = _items[index];
            _items[index] = current with
            {
                Name = newName.Trim(),
                Version = baseVersion + 1,
                LastUpdated = DateTimeOffset.Now
            };

            if (!IsOnline)
            {
                PendingQueueCount++;
            }

            snapshot = _items.ToList();
            queueCount = PendingQueueCount;
        }

        QueueCountChanged?.Invoke(this, new QueueCountChangedEventArgs(queueCount));
        InventoryChanged?.Invoke(this, new InventoryUpdatedEventArgs(snapshot));
        return Task.CompletedTask;
    }

    public Task AddItemAsync(string sku, string name, int initialQuantity, CancellationToken cancellationToken = default)
    {
        // TODO(F2): Persist new item locally and enqueue synchronization with the server.
        List<InventoryItem> snapshot;
        int queueCount;

        lock (_syncLock)
        {
            if (_items.Any(item => string.Equals(item.Sku, sku, StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException($"Mã SKU {sku} đã tồn tại trong danh sách.");
            }

            _items.Add(new InventoryItem(sku.Trim(), name.Trim(), initialQuantity, 1, DateTimeOffset.Now));

            if (!IsOnline)
            {
                PendingQueueCount++;
            }

            snapshot = _items.ToList();
            queueCount = PendingQueueCount;
        }

        QueueCountChanged?.Invoke(this, new QueueCountChangedEventArgs(queueCount));
        InventoryChanged?.Invoke(this, new InventoryUpdatedEventArgs(snapshot));
        return Task.CompletedTask;
    }

    public Task ResolveNameConflictAsync(NameConflictResolution resolution, CancellationToken cancellationToken = default)
    {
        // TODO(F2): If KeepLocal, send UPDATE_NAME with base_version = resolution.ServerVersion; if UseServer, adopt server state.
        List<InventoryItem> snapshot;

        lock (_syncLock)
        {
            int index = _items.FindIndex(item => string.Equals(item.Sku, resolution.Sku, StringComparison.OrdinalIgnoreCase));
            if (index >= 0)
            {
                InventoryItem current = _items[index];
                _items[index] = current with
                {
                    Name = resolution.ResolvedName,
                    Version = resolution.ServerVersion,
                    LastUpdated = DateTimeOffset.Now
                };
            }

            snapshot = _items.ToList();
        }

        InventoryChanged?.Invoke(this, new InventoryUpdatedEventArgs(snapshot));
        return Task.CompletedTask;
    }

    // Exposed so teammates or tests can trigger a sample CONFLICT_NAME event if desired.
    public void SimulateNameConflict(string sku, string localName, string serverName, int serverVersion)
    {
        NameConflictDetected?.Invoke(
            this,
            new NameConflictEventArgs(Guid.NewGuid().ToString(), sku, localName, serverName, serverVersion));
    }

    public void Dispose()
    {
    }
}
