using System.Text.Json;
using NT106.R14._1_Lab06_Nhom4.Client;

namespace ClientCore.Tests;

public sealed class ScriptedInventoryServer : IAsyncDisposable
{
    private readonly object _sync = new();
    private readonly Dictionary<string, Product> _products;
    private readonly HashSet<string> _processedTxIds = [];
    private readonly Dictionary<string, int> _deliveries = new(StringComparer.Ordinal);
    private int _dropNewReceiptsBeforeAck;
    private int _totalDeliveries;

    public ScriptedInventoryServer(IEnumerable<Product> initialProducts, int dropNewReceiptsBeforeAck = 0)
    {
        _products = initialProducts.ToDictionary(p => p.Sku, StringComparer.Ordinal);
        _dropNewReceiptsBeforeAck = dropNewReceiptsBeforeAck;
        Server = new FakeSyncServer();
        Server.OnEnvelope = HandleEnvelopeAsync;
    }

    public FakeSyncServer Server { get; }
    public int Port => Server.Port;

    public int DropNewReceiptsBeforeAck
    {
        get
        {
            lock (_sync)
            {
                return _dropNewReceiptsBeforeAck;
            }
        }
        set
        {
            lock (_sync)
            {
                _dropNewReceiptsBeforeAck = value;
            }
        }
    }

    public int TotalDeliveries
    {
        get
        {
            lock (_sync)
            {
                return _totalDeliveries;
            }
        }
    }

    public IReadOnlyList<string> ProcessedTxIds
    {
        get
        {
            lock (_sync)
            {
                return _processedTxIds.ToArray();
            }
        }
    }

    public Product? GetProduct(string sku)
    {
        lock (_sync)
        {
            return _products.TryGetValue(sku, out Product? product) ? product : null;
        }
    }

    public IReadOnlyList<Product> GetProducts()
    {
        lock (_sync)
        {
            return _products.Values.OrderBy(p => p.Sku, StringComparer.Ordinal).ToArray();
        }
    }

    public int GetDeliveryCount(string txId)
    {
        lock (_sync)
        {
            return _deliveries.TryGetValue(txId, out int count) ? count : 0;
        }
    }

    private async Task HandleEnvelopeAsync(ClientConnection connection, TcpEnvelope envelope)
    {
        switch (envelope.Type)
        {
            case ProtocolMessageTypes.SyncAllReq:
                await HandleSyncAllAsync(connection).ConfigureAwait(false);
                break;
            case ProtocolMessageTypes.TxInventory:
                await HandleInventoryAsync(connection, envelope).ConfigureAwait(false);
                break;
            case ProtocolMessageTypes.UpdateName:
                await HandleRenameAsync(connection, envelope).ConfigureAwait(false);
                break;
        }
    }

    private async Task HandleSyncAllAsync(ClientConnection connection)
    {
        string payload;
        lock (_sync)
        {
            payload = JsonSerializer.Serialize(new
            {
                products = _products.Values
                    .OrderBy(p => p.Sku, StringComparer.Ordinal)
                    .Select(p => new { sku = p.Sku, name = p.Name, qty = p.Qty, version = p.Version })
                    .ToArray(),
            });
        }
        await connection.SendAsync(ProtocolMessageTypes.SyncAllRes, payload).ConfigureAwait(false);
    }

    private async Task HandleInventoryAsync(ClientConnection connection, TcpEnvelope envelope)
    {
        JsonElement payload = envelope.Payload;
        string txId = payload.GetProperty("tx_id").GetString()!;
        string sku = payload.GetProperty("sku").GetString()!;
        int delta = payload.GetProperty("delta").GetInt32();

        bool isDuplicate;
        bool shouldDrop = false;
        bool missingSku = false;
        Product? updated = null;

        lock (_sync)
        {
            _deliveries[txId] = (_deliveries.TryGetValue(txId, out int count) ? count : 0) + 1;
            _totalDeliveries++;
            isDuplicate = _processedTxIds.Contains(txId);
            if (!isDuplicate)
            {
                if (_products.TryGetValue(sku, out Product? current))
                {
                    updated = current with { Qty = current.Qty + delta };
                    _products[sku] = updated;
                    _processedTxIds.Add(txId);
                    if (_dropNewReceiptsBeforeAck > 0)
                    {
                        _dropNewReceiptsBeforeAck--;
                        shouldDrop = true;
                    }
                }
                else
                {
                    missingSku = true;
                }
            }
        }

        if (isDuplicate)
        {
            await SendAckAsync(connection, txId).ConfigureAwait(false);
            return;
        }
        if (missingSku)
        {
            await SendAckAsync(connection, txId, "ERROR").ConfigureAwait(false);
            return;
        }
        if (shouldDrop)
        {
            connection.Close();
            return;
        }
        if (updated is not null)
        {
            await Server.SendJsonToAllAsync(ProtocolMessageTypes.BroadcastUpdate, TestData.ProductJson(updated)).ConfigureAwait(false);
        }
        await SendAckAsync(connection, txId).ConfigureAwait(false);
    }

    private async Task HandleRenameAsync(ClientConnection connection, TcpEnvelope envelope)
    {
        JsonElement payload = envelope.Payload;
        string txId = payload.GetProperty("tx_id").GetString()!;
        string sku = payload.GetProperty("sku").GetString()!;
        string newName = payload.GetProperty("new_name").GetString()!;
        int baseVersion = payload.GetProperty("base_version").GetInt32();

        bool isDuplicate;
        Product? updated = null;
        string? conflictPayload = null;

        lock (_sync)
        {
            _deliveries[txId] = (_deliveries.TryGetValue(txId, out int count) ? count : 0) + 1;
            _totalDeliveries++;
            isDuplicate = _processedTxIds.Contains(txId);
            if (!isDuplicate && _products.TryGetValue(sku, out Product? current))
            {
                if (baseVersion != current.Version)
                {
                    conflictPayload = JsonSerializer.Serialize(new
                    {
                        tx_id = txId,
                        sku,
                        local_name = newName,
                        server_name = current.Name,
                        server_version = current.Version,
                    });
                }
                else
                {
                    updated = current with { Name = newName, Version = current.Version + 1 };
                    _products[sku] = updated;
                    _processedTxIds.Add(txId);
                }
            }
        }

        if (isDuplicate)
        {
            await SendAckAsync(connection, txId).ConfigureAwait(false);
            return;
        }
        if (conflictPayload is not null)
        {
            await connection.SendAsync(ProtocolMessageTypes.ConflictName, conflictPayload).ConfigureAwait(false);
            return;
        }
        if (updated is not null)
        {
            await Server.SendJsonToAllAsync(ProtocolMessageTypes.BroadcastUpdate, TestData.ProductJson(updated)).ConfigureAwait(false);
        }
        await SendAckAsync(connection, txId).ConfigureAwait(false);
    }

    private static Task SendAckAsync(ClientConnection connection, string txId, string status = "OK")
    {
        string payload = JsonSerializer.Serialize(new { tx_id = txId, status });
        return connection.SendAsync(ProtocolMessageTypes.Ack, payload);
    }

    public ValueTask DisposeAsync() => Server.DisposeAsync();
}
