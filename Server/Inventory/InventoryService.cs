using Lab06.Server.Data;
using Lab06.Server.Network;
using Lab06.Shared.Protocol;

namespace Lab06.Server.Inventory;

// Every database write and every snapshot runs under one lock, and outgoing frames are queued
// inside it. Each client therefore sees ACK before the matching BROADCAST_UPDATE, and a snapshot
// is never followed by an older broadcast.
public sealed class InventoryService(InventoryRepository repository, ConnectionHub hub) : IDisposable
{
    private const int MAX_ID_LENGTH = 64;
    private const int MAX_NAME_LENGTH = 200;
    private const int MAX_ABS_DELTA = 1_000_000;

    private readonly SemaphoreSlim _writeLock = new(1, 1);

    public async Task SendSnapshotAsync(ClientConnection client, CancellationToken cancellationToken)
    {
        await _writeLock.WaitAsync(cancellationToken);
        try
        {
            var products = repository.GetAllProducts();
            client.Enqueue(MessageTypes.SYNC_ALL_RES, new SyncAllResPayload(products));
            ServerLog.Info($"{client.Name}: SYNC_ALL_RES with {products.Count} products");
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task HandleInventoryAsync(ClientConnection client, TxInventoryPayload tx, CancellationToken cancellationToken)
    {
        var error = Validate(tx.TxId, tx.BranchId, tx.Sku) ?? ValidateDelta(tx.Delta);
        if (error is not null)
        {
            Reject(client, tx.TxId, error);
            return;
        }

        await _writeLock.WaitAsync(cancellationToken);
        try
        {
            var result = repository.ApplyInventory(tx);
            Reply(client, tx.TxId, result);
            if (result.Outcome == ApplyOutcome.Applied)
            {
                ServerLog.Info($"{tx.BranchId} TX {Short(tx.TxId)} {tx.Sku} delta {tx.Delta:+#;-#} -> qty {result.Product!.Qty}");
            }
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task HandleRenameAsync(ClientConnection client, UpdateNamePayload tx, CancellationToken cancellationToken)
    {
        var error = Validate(tx.TxId, tx.BranchId, tx.Sku) ?? ValidateName(tx.NewName);
        if (error is not null)
        {
            Reject(client, tx.TxId, error);
            return;
        }

        await _writeLock.WaitAsync(cancellationToken);
        try
        {
            var result = repository.ApplyRename(tx);
            if (result.Outcome == ApplyOutcome.Conflict)
            {
                var current = result.Product!;
                client.Enqueue(MessageTypes.CONFLICT_NAME,
                    new ConflictNamePayload(tx.TxId, tx.Sku, tx.NewName.Trim(), current.Name, current.Version));
                ServerLog.Conflict(
                    $"{tx.BranchId} rename {tx.Sku} to \"{tx.NewName.Trim()}\" (base v{tx.BaseVersion}) " +
                    $"rejected: server has \"{current.Name}\" v{current.Version}");
                return;
            }

            Reply(client, tx.TxId, result);
            if (result.Outcome == ApplyOutcome.Applied)
            {
                ServerLog.Info($"{tx.BranchId} RENAME {tx.Sku} -> \"{result.Product!.Name}\" v{result.Product.Version}");
            }
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public void Dispose() => _writeLock.Dispose();

    private void Reply(ClientConnection client, string txId, ApplyResult result)
    {
        switch (result.Outcome)
        {
            case ApplyOutcome.Applied:
                client.Enqueue(MessageTypes.ACK, new AckPayload(txId, AckStatus.OK));
                if (result.HasChanged)
                {
                    hub.Broadcast(MessageTypes.BROADCAST_UPDATE, result.Product!);
                }

                break;
            case ApplyOutcome.Duplicate:
                client.Enqueue(MessageTypes.ACK, new AckPayload(txId, AckStatus.DUPLICATE));
                ServerLog.Info($"{client.Name}: duplicate {Short(txId)} acknowledged, not applied again");
                break;
            case ApplyOutcome.Rejected:
                Reject(client, txId, result.Reason ?? "Rejected.");
                break;
        }
    }

    private static void Reject(ClientConnection client, string? txId, string reason)
    {
        client.Enqueue(MessageTypes.ACK, new AckPayload(txId ?? string.Empty, AckStatus.REJECTED, reason));
        ServerLog.Warn($"{client.Name}: rejected {Short(txId)}: {reason}");
    }

    private static string? Validate(string? txId, string? branchId, string? sku)
    {
        if (string.IsNullOrWhiteSpace(txId) || txId.Length > MAX_ID_LENGTH)
        {
            return "Missing or invalid tx_id.";
        }

        if (string.IsNullOrWhiteSpace(branchId) || branchId.Length > MAX_ID_LENGTH)
        {
            return "Missing or invalid branch_id.";
        }

        return string.IsNullOrWhiteSpace(sku) || sku.Length > MAX_ID_LENGTH ? "Missing or invalid sku." : null;
    }

    private static string? ValidateDelta(int delta) =>
        delta == 0 || Math.Abs((long)delta) > MAX_ABS_DELTA ? $"Delta must be non-zero and within +-{MAX_ABS_DELTA}." : null;

    private static string? ValidateName(string? name) =>
        string.IsNullOrWhiteSpace(name) || name.Trim().Length > MAX_NAME_LENGTH ? "Missing or invalid new_name." : null;

    private static string Short(string? txId) => txId is { Length: > 8 } ? txId[..8] : txId ?? "?";
}
