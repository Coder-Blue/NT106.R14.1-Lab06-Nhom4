using NT106.R14._1_Lab06_Nhom4.Models;

namespace NT106.R14._1_Lab06_Nhom4.Services;

// Integration seam between F3 (WinForms UI) and F2 (TCP sync engine + disk outbox).
// Events may fire on background socket threads; UI subscribers must marshal to the UI thread.
public interface IInventoryClientService : IDisposable
{
    bool IsOnline { get; }

    int PendingQueueCount { get; }

    string BranchId { get; }

    event EventHandler<InventoryUpdatedEventArgs>? InventoryChanged;

    event EventHandler<ConnectionStatusChangedEventArgs>? ConnectionStatusChanged;

    event EventHandler<QueueCountChangedEventArgs>? QueueCountChanged;

    event EventHandler<NameConflictEventArgs>? NameConflictDetected;

    event EventHandler<ActivityLogEventArgs>? ActivityLogged;

    IReadOnlyList<InventoryItem> GetCurrentItems();

    // TODO(F2): Connect over raw TCP to ServerIp:Port, restore disk cache/outbox, and send SYNC_ALL_REQ.
    Task<ConnectResult> ConnectAsync(ConnectionConfig config, CancellationToken cancellationToken = default);

    // TODO(F2): Stop heartbeat/reconnect loops and close the TCP socket cleanly.
    Task DisconnectAsync(CancellationToken cancellationToken = default);

    // TODO(F2): Persist signed delta (TX_INVENTORY with tx_id) to disk outbox before returning, then flush if online.
    Task SubmitStockDeltaAsync(string sku, int delta, CancellationToken cancellationToken = default);

    // TODO(F2): Persist UPDATE_NAME with base_version and tx_id to disk outbox before returning, then flush if online.
    Task RenameItemAsync(string sku, string newName, int baseVersion, CancellationToken cancellationToken = default);

    // TODO(F2): Persist new product locally and queue sync operations with the server.
    Task AddItemAsync(string sku, string name, int initialQuantity, CancellationToken cancellationToken = default);

    // TODO(F2): Apply conflict decision: KeepLocal retries UPDATE_NAME with ServerVersion; UseServer adopts server name.
    Task ResolveNameConflictAsync(NameConflictResolution resolution, CancellationToken cancellationToken = default);
}
