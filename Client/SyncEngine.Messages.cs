using System.Text.Json;

namespace NT106.R14._1_Lab06_Nhom4.Client;

public sealed partial class SyncEngine
{
    private void HandleServerMessage(TcpEnvelope envelope)
    {
        try
        {
            switch (envelope.Type)
            {
                case ProtocolMessageTypes.SyncAllRes:
                    HandleSyncAllRes(envelope.Payload);
                    break;
                case ProtocolMessageTypes.BroadcastUpdate:
                    HandleBroadcastUpdate(envelope.Payload);
                    break;
                case ProtocolMessageTypes.Ack:
                    HandleAck(envelope.Payload);
                    break;
                case ProtocolMessageTypes.ConflictName:
                    HandleConflictName(envelope.Payload);
                    break;
                case ProtocolMessageTypes.Pong:
                    break;
                default:
                    RaiseLog($"Ignored message type {envelope.Type}.");
                    break;
            }
        }
        catch (Exception ex)
        {
            RaiseLog($"Failed to handle {envelope.Type}: {ex.Message}");
        }
    }

    private void HandleSyncAllRes(JsonElement payloadElement)
    {
        SyncAllResPayload? payload;
        try
        {
            payload = payloadElement.Deserialize<SyncAllResPayload>(JsonDefaults.Wire);
        }
        catch (JsonException ex)
        {
            RaiseLog($"Invalid SYNC_ALL_RES payload: {ex.Message}");
            return;
        }

        if (payload?.Products is null || payload.Products.Any(product => string.IsNullOrWhiteSpace(product.Sku)))
        {
            RaiseLog("Invalid SYNC_ALL_RES payload.");
            return;
        }

        IReadOnlyList<Product> snapshot;
        lock (_stateGate)
        {
            _store.ReplaceProducts(payload.Products);
            snapshot = _store.GetProducts();
        }

        RaiseLog($"SYNC_ALL_RES applied ({snapshot.Count} products).");
        DispatchEvent(OnProductsUpdated, snapshot, nameof(OnProductsUpdated));
    }

    private void HandleBroadcastUpdate(JsonElement payloadElement)
    {
        BroadcastUpdatePayload? payload;
        try
        {
            payload = payloadElement.Deserialize<BroadcastUpdatePayload>(JsonDefaults.Wire);
        }
        catch (JsonException ex)
        {
            RaiseLog($"Invalid BROADCAST_UPDATE payload: {ex.Message}");
            return;
        }

        if (payload is null || string.IsNullOrWhiteSpace(payload.Sku))
        {
            RaiseLog("Invalid BROADCAST_UPDATE payload.");
            return;
        }

        Product product = new(payload.Sku, payload.Name ?? string.Empty, payload.Qty, payload.Version);
        IReadOnlyList<Product> snapshot;
        lock (_stateGate)
        {
            _store.UpsertProduct(product);
            snapshot = _store.GetProducts();
        }

        RaiseLog(
            $"BROADCAST_UPDATE {product.Sku} qty={product.Qty} name='{product.Name}' version={product.Version}.");
        DispatchEvent(OnProductsUpdated, snapshot, nameof(OnProductsUpdated));
    }

    private void HandleAck(JsonElement payloadElement)
    {
        AckPayload? payload;
        try
        {
            payload = payloadElement.Deserialize<AckPayload>(JsonDefaults.Wire);
        }
        catch (JsonException ex)
        {
            RaiseLog($"Invalid ACK payload: {ex.Message}");
            return;
        }

        if (payload is null || string.IsNullOrWhiteSpace(payload.TxId))
        {
            RaiseLog("Invalid ACK payload.");
            return;
        }

        bool isFinalStatus = payload.Status is "OK" or "DUPLICATE" or "REJECTED";
        if (!isFinalStatus)
        {
            RaiseLog($"ACK {payload.TxId} has non-final status={payload.Status}; keeping outbox item.");
            return;
        }

        bool removed;
        lock (_stateGate)
        {
            removed = _store.RemoveOutbox(payload.TxId);
        }

        CompletePendingAck(payload.TxId, AckOutcome.Acknowledged);
        RaiseLog($"ACK {payload.TxId} status={payload.Status} removed={removed}.");
    }

    private void HandleConflictName(JsonElement payloadElement)
    {
        ConflictNamePayload? payload;
        try
        {
            payload = payloadElement.Deserialize<ConflictNamePayload>(JsonDefaults.Wire);
        }
        catch (JsonException ex)
        {
            RaiseLog($"Invalid CONFLICT_NAME payload: {ex.Message}");
            return;
        }

        if (payload is null || string.IsNullOrWhiteSpace(payload.TxId) || string.IsNullOrWhiteSpace(payload.Sku))
        {
            RaiseLog("Invalid CONFLICT_NAME payload.");
            return;
        }

        string localName = payload.LocalName ?? string.Empty;
        string serverName = payload.ServerName ?? string.Empty;
        bool removed;
        bool productUpdated = false;
        IReadOnlyList<Product> snapshot;
        lock (_stateGate)
        {
            removed = _store.RemoveOutbox(payload.TxId);
            Product? existing = _store.FindProduct(payload.Sku);
            if (existing is not null)
            {
                _store.UpsertProduct(existing with { Name = serverName, Version = payload.ServerVersion });
                productUpdated = true;
            }

            snapshot = _store.GetProducts();
        }

        NameConflict conflict = new(
            payload.TxId,
            payload.Sku,
            localName,
            serverName,
            payload.ServerVersion);
        CompletePendingAck(payload.TxId, AckOutcome.Conflict);
        RaiseLog(
            $"[{DateTimeOffset.UtcNow:O}] CONFLICT_NAME {payload.Sku} tx={payload.TxId} " +
            $"local='{localName}' server='{serverName}' version={payload.ServerVersion} removed={removed}.");
        if (productUpdated)
        {
            DispatchEvent(OnProductsUpdated, snapshot, nameof(OnProductsUpdated));
        }

        DispatchEvent(OnNameConflict, conflict, nameof(OnNameConflict));
    }


    private void ProcessMockItem(OutboxItem item)
    {
        string? sku = null;
        if (item.Type == ProtocolMessageTypes.UpdateName)
        {
            try
            {
                sku = JsonSerializer.Deserialize<UpdateNamePayload>(item.PayloadJson, JsonDefaults.Wire)?.Sku;
            }
            catch (JsonException)
            {
            }
        }

        bool removed;
        IReadOnlyList<Product>? snapshot = null;
        lock (_stateGate)
        {
            removed = _store.RemoveOutbox(item.TxId);
            if (removed && sku is not null)
            {
                Product? existing = _store.FindProduct(sku);
                if (existing is not null)
                {
                    _store.UpsertProduct(existing with { Version = existing.Version + 1 });
                    snapshot = _store.GetProducts();
                }
            }
        }

        if (removed)
        {
            RaiseLog($"Mock ACK {item.TxId} ({item.Type}).");
        }

        if (snapshot is not null)
        {
            DispatchEvent(OnProductsUpdated, snapshot, nameof(OnProductsUpdated));
        }
    }

}
