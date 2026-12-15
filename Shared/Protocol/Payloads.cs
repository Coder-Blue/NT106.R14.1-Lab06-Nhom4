namespace Lab06.Shared.Protocol;

public sealed record EmptyPayload;

public sealed record ProductDto(string Sku, string Name, int Qty, int Version);

public sealed record SyncAllResPayload(IReadOnlyList<ProductDto> Products);

public sealed record TxInventoryPayload(string TxId, string BranchId, string Sku, int Delta, long Timestamp);

public sealed record UpdateNamePayload(
    string TxId,
    string BranchId,
    string Sku,
    string NewName,
    int BaseVersion,
    long Timestamp);

public sealed record AckPayload(string TxId, string Status, string? Reason = null);

public sealed record ConflictNamePayload(
    string TxId,
    string Sku,
    string LocalName,
    string ServerName,
    int ServerVersion);
