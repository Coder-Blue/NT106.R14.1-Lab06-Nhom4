using NT106.R14._1_Lab06_Nhom4.Models;

namespace NT106.R14._1_Lab06_Nhom4.Services;

// Integration seam between F3 WinForms and F2 TCP sync engine + disk outbox.
// Events may fire on background threads; UI subscribers marshal to the UI thread.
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

    Task<ConnectResult> ConnectAsync(ConnectionConfig config, CancellationToken cancellationToken = default);

    Task DisconnectAsync(CancellationToken cancellationToken = default);

    Task SubmitStockDeltaAsync(string sku, int delta, CancellationToken cancellationToken = default);

    Task RenameItemAsync(string sku, string newName, int baseVersion, CancellationToken cancellationToken = default);

    Task ResolveNameConflictAsync(NameConflictResolution resolution, CancellationToken cancellationToken = default);
}
