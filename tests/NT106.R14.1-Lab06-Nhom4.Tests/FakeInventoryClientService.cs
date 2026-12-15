using NT106.R14._1_Lab06_Nhom4.Models;
using NT106.R14._1_Lab06_Nhom4.Services;

namespace NT106.R14._1_Lab06_Nhom4.Tests;

internal sealed class FakeInventoryClientService : IInventoryClientService
{
    private readonly List<InventoryItem> _items = [];

    public bool IsOnline { get; set; }

    public int PendingQueueCount { get; set; }

    public string BranchId { get; set; } = "BRANCH_A";

    public ConnectResult NextConnectResult { get; set; } = ConnectResult.ConnectedOnline();

    public ConnectionConfig? LastConnectConfig { get; private set; }

    public List<(string Sku, int Delta)> SubmittedDeltas { get; } = [];

    public List<(string Sku, string NewName, int BaseVersion)> SubmittedRenames { get; } = [];

    public List<(string Sku, string Name, int InitialQuantity)> SubmittedNewItems { get; } = [];

    public List<NameConflictResolution> SubmittedConflictResolutions { get; } = [];

    public event EventHandler<InventoryUpdatedEventArgs>? InventoryChanged;

    public event EventHandler<ConnectionStatusChangedEventArgs>? ConnectionStatusChanged;

    public event EventHandler<QueueCountChangedEventArgs>? QueueCountChanged;

    public event EventHandler<NameConflictEventArgs>? NameConflictDetected;

    public event EventHandler<ActivityLogEventArgs>? ActivityLogged;

    public IReadOnlyList<InventoryItem> GetCurrentItems() => _items.ToList();

    public void SeedItems(IEnumerable<InventoryItem> items)
    {
        _items.Clear();
        _items.AddRange(items);
    }

    public Task<ConnectResult> ConnectAsync(ConnectionConfig config, CancellationToken cancellationToken = default)
    {
        LastConnectConfig = config;
        BranchId = config.BranchId;
        IsOnline = NextConnectResult.IsOnline;
        return Task.FromResult(NextConnectResult);
    }

    public Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        IsOnline = false;
        return Task.CompletedTask;
    }

    public Task SubmitStockDeltaAsync(string sku, int delta, CancellationToken cancellationToken = default)
    {
        SubmittedDeltas.Add((sku, delta));
        int index = _items.FindIndex(item => item.Sku == sku);
        if (index >= 0)
        {
            InventoryItem current = _items[index];
            _items[index] = current with
            {
                Quantity = current.Quantity + delta,
                LastUpdated = DateTimeOffset.Now
            };
        }

        if (!IsOnline)
        {
            PendingQueueCount++;
            QueueCountChanged?.Invoke(this, new QueueCountChangedEventArgs(PendingQueueCount));
        }

        InventoryChanged?.Invoke(this, new InventoryUpdatedEventArgs(_items.ToList()));
        return Task.CompletedTask;
    }

    public Task RenameItemAsync(string sku, string newName, int baseVersion, CancellationToken cancellationToken = default)
    {
        SubmittedRenames.Add((sku, newName, baseVersion));
        int index = _items.FindIndex(item => item.Sku == sku);
        if (index >= 0)
        {
            InventoryItem current = _items[index];
            _items[index] = current with
            {
                Name = newName,
                Version = current.Version + 1,
                LastUpdated = DateTimeOffset.Now
            };
        }

        InventoryChanged?.Invoke(this, new InventoryUpdatedEventArgs(_items.ToList()));
        return Task.CompletedTask;
    }

    public Task AddItemAsync(string sku, string name, int initialQuantity, CancellationToken cancellationToken = default)
    {
        SubmittedNewItems.Add((sku, name, initialQuantity));
        _items.Add(new InventoryItem(sku, name, initialQuantity, 1, DateTimeOffset.Now));
        InventoryChanged?.Invoke(this, new InventoryUpdatedEventArgs(_items.ToList()));
        return Task.CompletedTask;
    }

    public Task ResolveNameConflictAsync(NameConflictResolution resolution, CancellationToken cancellationToken = default)
    {
        SubmittedConflictResolutions.Add(resolution);
        return Task.CompletedTask;
    }

    public void RaiseConnectionStatusChanged(bool isOnline, string? reason = null)
    {
        IsOnline = isOnline;
        ConnectionStatusChanged?.Invoke(this, new ConnectionStatusChangedEventArgs(isOnline, reason));
    }

    public void RaiseQueueCountChanged(int count)
    {
        PendingQueueCount = count;
        QueueCountChanged?.Invoke(this, new QueueCountChangedEventArgs(count));
    }

    public void RaiseInventoryChanged(IReadOnlyList<InventoryItem> items)
    {
        _items.Clear();
        _items.AddRange(items);
        InventoryChanged?.Invoke(this, new InventoryUpdatedEventArgs(items));
    }

    public void RaiseNameConflict(NameConflictEventArgs args)
    {
        NameConflictDetected?.Invoke(this, args);
    }

    public void RaiseActivityLog(string message)
    {
        ActivityLogged?.Invoke(this, new ActivityLogEventArgs(message, DateTimeOffset.Now));
    }

    public void Dispose()
    {
    }
}
