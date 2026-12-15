namespace NT106.R14._1_Lab06_Nhom4.Models;

public sealed class InventoryUpdatedEventArgs(IReadOnlyList<InventoryItem> items) : EventArgs
{
    public IReadOnlyList<InventoryItem> Items { get; } = items;
}

public sealed class ConnectionStatusChangedEventArgs(bool isOnline, string? reason = null) : EventArgs
{
    public bool IsOnline { get; } = isOnline;

    public string? Reason { get; } = reason;
}

public sealed class QueueCountChangedEventArgs(int pendingQueueCount) : EventArgs
{
    public int PendingQueueCount { get; } = pendingQueueCount;
}

public sealed class NameConflictEventArgs(
    string txId,
    string sku,
    string localName,
    string serverName,
    int serverVersion) : EventArgs
{
    public string TxId { get; } = txId;

    public string Sku { get; } = sku;

    public string LocalName { get; } = localName;

    public string ServerName { get; } = serverName;

    public int ServerVersion { get; } = serverVersion;
}

public sealed class ActivityLogEventArgs(string message, DateTimeOffset timestamp) : EventArgs
{
    public string Message { get; } = message;

    public DateTimeOffset Timestamp { get; } = timestamp;
}
