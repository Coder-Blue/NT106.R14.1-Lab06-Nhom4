using System.Net;
using System.Text.Json;
using NT106.R14._1_Lab06_Nhom4.Client;
using Xunit;

namespace ClientCore.Tests;

public sealed class SyncEngineTests
{
    private static SyncEngine NewEngine(TempDirectory temp)
    {
        LocalStore store = new(temp.Path);
        return new SyncEngine(store, Path.Combine(temp.Path, "config.json"));
    }

    private static void SeedProduct(LocalStore store, string name = "But bi", int qty = 50, int version = 1) =>
        store.ReplaceProducts([new Product("SKU-100", name, qty, version)]);

    [Fact]
    public async Task OfflineEnqueue_UpdatesLocalCache_PersistsOutboxAndSnakeCasePayload()
    {
        using TempDirectory temp = TestUtil.NewTempDirectory();
        LocalStore store = new(temp.Path);
        SeedProduct(store, qty: 45);
        SyncEngine engine = new(store, Path.Combine(temp.Path, "config.json"));
        TaskCompletionSource<IReadOnlyList<Product>> productsUpdated =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        engine.OnProductsUpdated += products => productsUpdated.TrySetResult(products);

        string ip = IPAddress.Loopback.ToString();
        int port = TestUtil.UnusedLoopbackPort();
        engine.Start(ip, port, "BRANCH_A");
        Assert.True(File.Exists(Path.Combine(temp.Path, "config.json")));
        engine.EnqueueInventoryDelta("SKU-100", -5);

        IReadOnlyList<Product> updated = await productsUpdated.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(40, updated.Single(p => p.Sku == "SKU-100").Qty);
        Assert.Equal(40, engine.GetProducts().Single(p => p.Sku == "SKU-100").Qty);
        OutboxItem item = Assert.Single(store.GetOutbox());
        Assert.Equal(ProtocolMessageTypes.TxInventory, item.Type);
        using JsonDocument payload = JsonDocument.Parse(item.PayloadJson);
        Assert.Equal(item.TxId, payload.RootElement.GetProperty("tx_id").GetString());
        Assert.Equal("BRANCH_A", payload.RootElement.GetProperty("branch_id").GetString());
        Assert.Equal("SKU-100", payload.RootElement.GetProperty("sku").GetString());
        Assert.Equal(-5, payload.RootElement.GetProperty("delta").GetInt32());
        Assert.True(payload.RootElement.GetProperty("timestamp").GetInt64() > 0);
        Assert.False(payload.RootElement.TryGetProperty("qty", out _));
        Assert.Equal(40, new LocalStore(temp.Path).FindProduct("SKU-100")?.Qty);
        Assert.Single(new LocalStore(temp.Path).GetOutbox());
        await engine.StopAsync();
    }

    [Fact]
    public async Task EnqueueValidation_RequiresStartKnownSkuNonZeroDeltaAndName()
    {
        using TempDirectory temp = TestUtil.NewTempDirectory();
        LocalStore store = new(temp.Path);
        SeedProduct(store);
        SyncEngine engine = new(store, Path.Combine(temp.Path, "config.json"));
        Assert.Throws<InvalidOperationException>(() => engine.EnqueueInventoryDelta("SKU-100", -1));
        Assert.Throws<ArgumentException>(() => engine.Start("", 9000, "BRANCH_A"));
        Assert.Throws<ArgumentException>(() => engine.Start("192.168.1.10", 0, "BRANCH_A"));
        Assert.Throws<ArgumentException>(() => engine.Start("192.168.1.10", 9000, ""));

        engine.Start(IPAddress.Loopback.ToString(), TestUtil.UnusedLoopbackPort(), "BRANCH_A");
        Assert.Throws<ArgumentOutOfRangeException>(() => engine.EnqueueInventoryDelta("SKU-100", 0));
        Assert.Throws<KeyNotFoundException>(() => engine.EnqueueInventoryDelta("SKU-404", -1));
        Assert.Throws<ArgumentException>(() => engine.EnqueueRename("SKU-100", "  "));
        Assert.Empty(store.GetOutbox());
        await engine.StopAsync();
    }

    [Fact]
    public async Task MockMode_WorksWithoutServer_SeedsDrainsOutboxAndStops()
    {
        using TempDirectory temp = TestUtil.NewTempDirectory();
        LocalStore store = new(temp.Path);
        SyncEngine engine = new(store, Path.Combine(temp.Path, "config.json")) { MockMode = true };
        TaskCompletionSource<bool> online = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<bool> offline = new(TaskCreationOptions.RunContinuationsAsynchronously);
        engine.OnConnectionStatusChanged += state =>
        {
            if (state)
            {
                online.TrySetResult(true);
            }
            else
            {
                offline.TrySetResult(true);
            }
        };

        engine.Start(IPAddress.Loopback.ToString(), TestUtil.UnusedLoopbackPort(), "BRANCH_A");
        await online.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.True(engine.IsOnline);
        Product seeded = Assert.Single(engine.GetProducts());
        Assert.Equal("SKU-100", seeded.Sku);
        Assert.Equal("But bi", seeded.Name);
        Assert.Equal(50, seeded.Qty);
        Assert.Equal(1, seeded.Version);

        engine.EnqueueInventoryDelta("SKU-100", -5);
        Assert.Equal(45, engine.GetProducts().Single().Qty);
        await TestUtil.WaitUntilAsync(() => engine.PendingOutboxCount == 0);

        engine.EnqueueRename("SKU-100", "But bi xanh");
        Assert.Equal("But bi xanh", engine.GetProducts().Single().Name);
        await TestUtil.WaitUntilAsync(() => engine.PendingOutboxCount == 0);
        await TestUtil.WaitUntilAsync(() => engine.GetProducts().Single().Version == 2);

        await engine.StopAsync();
        await offline.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.False(engine.IsOnline);
    }

    [Fact]
    public async Task ColdStartReceivesSyncAllRes_ReplacesProductsAndPersists()
    {
        using TempDirectory temp = TestUtil.NewTempDirectory();
        await using FakeSyncServer server = new();
        server.OnEnvelope = async (envelope, connection) =>
        {
            if (envelope.Type == ProtocolMessageTypes.SyncAllReq)
            {
                JsonElement payload = TestUtil.Json(
                    """{"products":[{"sku":"SKU-100","name":"But bi","qty":45,"version":2},{"sku":"SKU-200","name":"Thuoc","qty":10,"version":1}]}""");
                await connection.SendAsync(new TcpEnvelope(ProtocolMessageTypes.SyncAllRes, payload));
            }
        };

        SyncEngine engine = NewEngine(temp);
        TaskCompletionSource<IReadOnlyList<Product>> updated =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        engine.OnProductsUpdated += products =>
        {
            if (products.Count == 2)
            {
                updated.TrySetResult(products);
            }
        };

        engine.Start(IPAddress.Loopback.ToString(), server.Port, "BRANCH_C");
        IReadOnlyList<Product> products = await updated.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(2, products.Count);
        Assert.Equal(45, products.Single(p => p.Sku == "SKU-100").Qty);
        Assert.Equal(2, products.Single(p => p.Sku == "SKU-100").Version);
        Assert.Equal(2, new LocalStore(temp.Path).GetProducts().Count);
        await engine.StopAsync();
    }

    [Fact]
    public async Task RenameConflict_RemovesOutbox_UpdatesServerTruth_RaisesConflictAndLogs()
    {
        using TempDirectory temp = TestUtil.NewTempDirectory();
        LocalStore store = new(temp.Path);
        SeedProduct(store, "But bi", qty: 45, version: 1);
        await using FakeSyncServer server = new();
        server.OnEnvelope = async (envelope, connection) =>
        {
            if (envelope.Type == ProtocolMessageTypes.SyncAllReq)
            {
                JsonElement snapshot = TestUtil.Json(
                    """{"products":[{"sku":"SKU-100","name":"But bi xanh Thien Long","qty":45,"version":2}]}""");
                await connection.SendAsync(new TcpEnvelope(ProtocolMessageTypes.SyncAllRes, snapshot));
            }
            else if (envelope.Type == ProtocolMessageTypes.UpdateName)
            {
                string txId = envelope.Payload.GetProperty("tx_id").GetString()!;
                JsonElement conflict = TestUtil.Json(
                    $$"""{"tx_id":"{{txId}}","sku":"SKU-100","local_name":"But bi xanh","server_name":"But bi xanh Thien Long","server_version":2}""");
                await connection.SendAsync(new TcpEnvelope(ProtocolMessageTypes.ConflictName, conflict));
            }
        };

        SyncEngine engine = new(store, Path.Combine(temp.Path, "config.json"));
        TaskCompletionSource<NameConflict> conflictReceived =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<string> logs = [];
        engine.OnNameConflict += conflict => conflictReceived.TrySetResult(conflict);
        engine.OnSyncLog += message =>
        {
            lock (logs)
            {
                logs.Add(message);
            }
        };

        string ip = IPAddress.Loopback.ToString();
        engine.Start(ip, TestUtil.UnusedLoopbackPort(), "BRANCH_A");
        engine.EnqueueRename("SKU-100", "But bi xanh");
        Assert.Equal("But bi xanh", engine.GetProducts().Single().Name);
        Assert.Equal(1, engine.PendingOutboxCount);

        engine.Start(ip, server.Port, "BRANCH_A");
        NameConflict conflict = await conflictReceived.Task.WaitAsync(TimeSpan.FromSeconds(8));
        Assert.Equal("SKU-100", conflict.Sku);
        Assert.Equal("But bi xanh", conflict.LocalName);
        Assert.Equal("But bi xanh Thien Long", conflict.ServerName);
        Assert.Equal(2, conflict.ServerVersion);
        await TestUtil.WaitUntilAsync(() => engine.PendingOutboxCount == 0);
        Product final = engine.GetProducts().Single();
        Assert.Equal("But bi xanh Thien Long", final.Name);
        Assert.Equal(2, final.Version);
        await TestUtil.WaitUntilAsync(() => { lock (logs) { return logs.Any(l => l.Contains("CONFLICT_NAME")); } });

        TcpEnvelope sentRename = server.Received.Single(x => x.Type == ProtocolMessageTypes.UpdateName);
        Assert.Equal(1, sentRename.Payload.GetProperty("base_version").GetInt32());
        Assert.Equal("But bi xanh", sentRename.Payload.GetProperty("new_name").GetString());
        Assert.DoesNotContain('\r', server.RawLines[0]);
        await engine.StopAsync();
    }

    [Fact]
    public async Task BroadcastUpdate_UpdatesLocalProductAndLogsAck()
    {
        using TempDirectory temp = TestUtil.NewTempDirectory();
        LocalStore store = new(temp.Path);
        SeedProduct(store, qty: 45);
        await using FakeSyncServer server = new();
        server.OnEnvelope = async (envelope, connection) =>
        {
            if (envelope.Type == ProtocolMessageTypes.SyncAllReq)
            {
                await connection.SendAsync(new TcpEnvelope(
                    ProtocolMessageTypes.BroadcastUpdate,
                    TestUtil.Json("""{"sku":"SKU-100","name":"But bi xanh","qty":37,"version":3}""")));
            }
        };

        SyncEngine engine = new(store, Path.Combine(temp.Path, "config.json"));
        TaskCompletionSource<IReadOnlyList<Product>> updated =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        engine.OnProductsUpdated += products =>
        {
            Product product = products.Single();
            if (product.Qty == 37 && product.Version == 3)
            {
                updated.TrySetResult(products);
            }
        };

        engine.Start(IPAddress.Loopback.ToString(), server.Port, "BRANCH_A");
        IReadOnlyList<Product> products = await updated.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Product product = products.Single();
        Assert.Equal(37, product.Qty);
        Assert.Equal("But bi xanh", product.Name);
        Assert.Equal(3, product.Version);
        Assert.Equal(37, new LocalStore(temp.Path).FindProduct("SKU-100")?.Qty);
        await engine.StopAsync();
    }
}
