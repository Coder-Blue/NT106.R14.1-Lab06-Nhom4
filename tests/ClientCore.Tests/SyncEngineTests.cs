using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Text.Json;
using NT106.R14._1_Lab06_Nhom4.Client;
using Xunit;

namespace ClientCore.Tests;

public sealed class SyncEngineTests
{
    [Fact]
    public async Task DefaultConstructor_Exists_AndMockModeDefaultsFalse()
    {
        Assert.NotNull(typeof(SyncEngine).GetConstructor(Type.EmptyTypes));
        using var temp = new TempDirectory();
        var store = new LocalStore(temp.Path);
        await using var engine = new SyncEngine(store, temp.Combine("config.json"));
        Assert.False(engine.MockMode);
        Assert.False(engine.IsOnline);
        Assert.Equal(0, engine.PendingOutboxCount);
        Assert.Empty(engine.GetProducts());
    }

    [Fact]
    public async Task Start_ValidatesAndSavesConfig_AndReconfigures()
    {
        using var temp = new TempDirectory();
        var store = new LocalStore(temp.Path);
        string configPath = temp.Combine("nested", "config.json");
        await using var engine = new SyncEngine(store, configPath) { MockMode = true };
        var onlineTcs = TestData.CreateTcs<bool>();
        engine.OnConnectionStatusChanged += isOnline =>
        {
            if (isOnline)
            {
                onlineTcs.TrySetResult(true);
            }
        };

        engine.Start("192.168.1.50", 9000, "BRANCH_A");
        await TestWait.AwaitAsync(onlineTcs.Task, TimeSpan.FromSeconds(2), "mock engine online");
        Assert.NotNull(engine.CurrentConfig);
        Assert.Equal("192.168.1.50", engine.CurrentConfig!.ServerIp);
        Assert.Equal(9000, engine.CurrentConfig.ServerPort);
        Assert.Equal("BRANCH_A", engine.CurrentConfig.BranchId);
        var saved = ClientConfig.Load(configPath);
        Assert.Equal("192.168.1.50", saved.ServerIp);
        Assert.Equal(9000, saved.ServerPort);
        Assert.Equal("BRANCH_A", saved.BranchId);

        engine.Start("192.168.1.60", 9100, "BRANCH_B");
        var savedAfterReconfigure = ClientConfig.Load(configPath);
        Assert.Equal("192.168.1.60", savedAfterReconfigure.ServerIp);
        Assert.Equal(9100, savedAfterReconfigure.ServerPort);
        Assert.Equal("BRANCH_B", savedAfterReconfigure.BranchId);
        Assert.Equal("BRANCH_B", engine.CurrentConfig!.BranchId);
        await TestWait.WaitUntilAsync(() => engine.IsOnline, TimeSpan.FromSeconds(2), "mock engine online after reconfiguration");
    }

    [Theory]
    [InlineData("", 9000, "BRANCH_A")]
    [InlineData("   ", 9000, "BRANCH_A")]
    [InlineData("192.168.1.100", 0, "BRANCH_A")]
    [InlineData("192.168.1.100", 65536, "BRANCH_A")]
    [InlineData("192.168.1.100", 9000, "")]
    [InlineData("192.168.1.100", 9000, "   ")]
    public async Task Start_WithInvalidConfig_ThrowsArgumentException_AndDoesNotStartOrSave(string serverIp, int port, string branchId)
    {
        using var temp = new TempDirectory();
        var store = new LocalStore(temp.Path);
        store.ReplaceProducts(new[] { new Product("SKU-100", "But bi", 50, 1) });
        string configPath = temp.Combine("config.json");
        await using var engine = new SyncEngine(store, configPath) { MockMode = true };

        Assert.Throws<ArgumentException>(() => engine.Start(serverIp, port, branchId));

        Assert.False(File.Exists(configPath));
        Assert.False(engine.IsOnline);
        Assert.Throws<InvalidOperationException>(() => engine.EnqueueInventoryDelta("SKU-100", -1));
    }

    [Fact]
    public async Task Enqueue_RejectsCallsBeforeStart_InvalidArguments_UnknownSku_AndWhitespaceRename()
    {
        using var temp = new TempDirectory();
        var store = new LocalStore(temp.Path);
        store.ReplaceProducts(new[] { new Product("SKU-100", "But bi", 50, 1) });
        await using var engine = new SyncEngine(store, temp.Combine("config.json")) { MockMode = true };

        Assert.Throws<InvalidOperationException>(() => engine.EnqueueInventoryDelta("SKU-100", -1));
        Assert.Throws<InvalidOperationException>(() => engine.EnqueueRename("SKU-100", "But bi xanh"));
        Assert.Equal(0, engine.PendingOutboxCount);

        engine.Start("192.168.1.100", 9000, "BRANCH_A");
        await TestWait.WaitUntilAsync(() => engine.IsOnline, TimeSpan.FromSeconds(2), "mock online");

        Assert.Throws<ArgumentOutOfRangeException>(() => engine.EnqueueInventoryDelta("SKU-100", 0));
        Assert.Throws<KeyNotFoundException>(() => engine.EnqueueInventoryDelta("SKU-404", -1));
        Assert.Throws<ArgumentException>(() => engine.EnqueueRename("SKU-100", "   "));
        Assert.Equal(0, engine.PendingOutboxCount);
        Product product = engine.GetProducts().Single(p => p.Sku == "SKU-100");
        Assert.Equal(50, product.Qty);
        Assert.Equal("But bi", product.Name);
    }

    [Fact]
    public async Task MockMode_SeedsDrainsOutboxAndStops_WithoutNetwork()
    {
        using var temp = new TempDirectory();
        var store = new LocalStore(temp.Path);
        await using var engine = new SyncEngine(store, temp.Combine("config.json")) { MockMode = true };
        var statuses = new ConcurrentQueue<bool>();
        var onlineTcs = TestData.CreateTcs<bool>();
        var productsEvents = new ConcurrentQueue<IReadOnlyList<Product>>();
        engine.OnConnectionStatusChanged += isOnline =>
        {
            statuses.Enqueue(isOnline);
            if (isOnline)
            {
                onlineTcs.TrySetResult(true);
            }
        };
        engine.OnProductsUpdated += products => productsEvents.Enqueue(TestData.CopyProducts(products));

        var startWatch = Stopwatch.StartNew();
        engine.Start("192.168.1.100", 9000, "BRANCH_A");
        Assert.True(startWatch.Elapsed < TimeSpan.FromSeconds(1), "Mock Start must not block on network.");
        await TestWait.AwaitAsync(onlineTcs.Task, TimeSpan.FromSeconds(2), "mock online event");
        Assert.True(engine.IsOnline);
        await TestWait.WaitUntilAsync(
            () => engine.GetProducts().Any(p => p.Sku == "SKU-100"),
            TimeSpan.FromSeconds(2),
            "mock seed product");
        Product seeded = engine.GetProducts().Single(p => p.Sku == "SKU-100");
        Assert.Equal("But bi", seeded.Name);
        Assert.Equal(50, seeded.Qty);
        Assert.Equal(1, seeded.Version);
        Assert.Equal(50, new LocalStore(temp.Path).FindProduct("SKU-100")!.Qty);

        engine.EnqueueInventoryDelta("SKU-100", -5);
        Assert.Equal(45, engine.GetProducts().Single(p => p.Sku == "SKU-100").Qty);
        await TestWait.WaitUntilAsync(() => engine.PendingOutboxCount == 0, TimeSpan.FromSeconds(3), "mock drains inventory delta outbox");
        Assert.Equal(45, engine.GetProducts().Single(p => p.Sku == "SKU-100").Qty);
        Assert.Equal(45, new LocalStore(temp.Path).FindProduct("SKU-100")!.Qty);
        Assert.Equal(0, new LocalStore(temp.Path).OutboxCount);
        await TestWait.WaitUntilAsync(
            () => productsEvents.Any(list => list.Any(p => p.Sku == "SKU-100" && p.Qty == 45)),
            TimeSpan.FromSeconds(2),
            "OnProductsUpdated raised for qty 45");

        int versionBeforeRename = engine.GetProducts().Single(p => p.Sku == "SKU-100").Version;
        engine.EnqueueRename("SKU-100", "But bi xanh");
        await TestWait.WaitUntilAsync(() => engine.PendingOutboxCount == 0, TimeSpan.FromSeconds(3), "mock drains rename outbox");
        await TestWait.WaitUntilAsync(
            () => engine.GetProducts().Single(p => p.Sku == "SKU-100").Version > versionBeforeRename,
            TimeSpan.FromSeconds(3),
            "mock rename increments version");
        Product renamed = engine.GetProducts().Single(p => p.Sku == "SKU-100");
        Assert.Equal("But bi xanh", renamed.Name);
        Assert.Equal(versionBeforeRename + 1, renamed.Version);
        Product persisted = new LocalStore(temp.Path).FindProduct("SKU-100")!;
        Assert.Equal("But bi xanh", persisted.Name);
        Assert.Equal(renamed.Version, persisted.Version);

        await engine.StopAsync();
        Assert.False(engine.IsOnline);
        Assert.Contains(false, statuses);
    }

    [Fact]
    public async Task MockMode_DoesNotSeedDefaultProduct_WhenStoreAlreadyHasData()
    {
        using var temp = new TempDirectory();
        var store = new LocalStore(temp.Path);
        store.ReplaceProducts(new[] { new Product("SKU-999", "San pham khac", 7, 4) });
        await using var engine = new SyncEngine(store, temp.Combine("config.json")) { MockMode = true };
        engine.Start("192.168.1.100", 9000, "BRANCH_A");
        await TestWait.WaitUntilAsync(() => engine.IsOnline, TimeSpan.FromSeconds(2), "mock online");
        await Task.Delay(100);
        Product only = engine.GetProducts().Single();
        Assert.Equal("SKU-999", only.Sku);
        Assert.Equal(7, only.Qty);
        Assert.Null(engine.GetProducts().FirstOrDefault(p => p.Sku == "SKU-100"));
    }

    [Fact]
    public async Task EnqueueInventoryDelta_Offline_UpdatesCachePersistsOutboxAndSnakeCasePayload()
    {
        using var temp = new TempDirectory();
        var store = new LocalStore(temp.Path);
        store.ReplaceProducts(new[] { new Product("SKU-100", "But bi", 50, 1) });
        int closedPort = TestData.GetUnusedLoopbackPort();
        string configPath = temp.Combine("config.json");
        await using var engine = new SyncEngine(store, configPath);
        var productsEvents = new ConcurrentQueue<IReadOnlyList<Product>>();
        engine.OnProductsUpdated += products => productsEvents.Enqueue(TestData.CopyProducts(products));

        engine.Start(IPAddress.Loopback.ToString(), closedPort, "BRANCH_A");
        await Task.Delay(250);
        Assert.False(engine.IsOnline);
        var saved = ClientConfig.Load(configPath);
        Assert.Equal(IPAddress.Loopback.ToString(), saved.ServerIp);
        Assert.Equal(closedPort, saved.ServerPort);
        Assert.Equal("BRANCH_A", saved.BranchId);

        var enqueueWatch = Stopwatch.StartNew();
        engine.EnqueueInventoryDelta("SKU-100", -5);
        enqueueWatch.Stop();
        Assert.True(enqueueWatch.Elapsed < TimeSpan.FromSeconds(1), "Offline enqueue must not block on the network.");

        await TestWait.WaitUntilAsync(() => engine.PendingOutboxCount == 1, TimeSpan.FromSeconds(2), "pending outbox contains one item");
        Product local = engine.GetProducts().Single(p => p.Sku == "SKU-100");
        Assert.Equal(45, local.Qty);
        Assert.Equal(45, new LocalStore(temp.Path).FindProduct("SKU-100")!.Qty);
        await TestWait.WaitUntilAsync(
            () => productsEvents.Any(list => list.Any(p => p.Sku == "SKU-100" && p.Qty == 45)),
            TimeSpan.FromSeconds(2),
            "OnProductsUpdated raised for optimistic qty 45");

        OutboxItem item = store.GetOutbox()[0];
        Assert.Equal(ProtocolMessageTypes.TxInventory, item.Type);
        Assert.True(Guid.TryParse(item.TxId, out Guid parsedTxId));
        Assert.NotEqual(Guid.Empty, parsedTxId);
        Assert.True((DateTimeOffset.UtcNow - item.CreatedAt).Duration() < TimeSpan.FromMinutes(1));
        JsonElement payload = TestData.ParseJson(item.PayloadJson);
        Assert.Equal(item.TxId, payload.GetProperty("tx_id").GetString());
        Assert.Equal("BRANCH_A", payload.GetProperty("branch_id").GetString());
        Assert.Equal("SKU-100", payload.GetProperty("sku").GetString());
        Assert.Equal(-5, payload.GetProperty("delta").GetInt32());
        long timestamp = payload.GetProperty("timestamp").GetInt64();
        long nowSeconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        Assert.InRange(timestamp, nowSeconds - 60, nowSeconds + 60);
        Assert.False(payload.TryGetProperty("qty", out _));
    }

    [Fact]
    public async Task EnqueueRename_Offline_PersistsBaseVersionAndUpdatesLocalName()
    {
        using var temp = new TempDirectory();
        var store = new LocalStore(temp.Path);
        store.ReplaceProducts(new[] { new Product("SKU-100", "But bi", 45, 3) });
        int closedPort = TestData.GetUnusedLoopbackPort();
        await using var engine = new SyncEngine(store, temp.Combine("config.json"));
        var productsEvents = new ConcurrentQueue<IReadOnlyList<Product>>();
        engine.OnProductsUpdated += products => productsEvents.Enqueue(TestData.CopyProducts(products));

        engine.Start(IPAddress.Loopback.ToString(), closedPort, "BRANCH_B");
        await Task.Delay(250);
        Assert.False(engine.IsOnline);

        engine.EnqueueRename("SKU-100", "But bi xanh");
        await TestWait.WaitUntilAsync(() => engine.PendingOutboxCount == 1, TimeSpan.FromSeconds(2), "queued rename");
        Product local = engine.GetProducts().Single(p => p.Sku == "SKU-100");
        Assert.Equal("But bi xanh", local.Name);
        Assert.Equal(45, local.Qty);
        Product persisted = new LocalStore(temp.Path).FindProduct("SKU-100")!;
        Assert.Equal("But bi xanh", persisted.Name);
        await TestWait.WaitUntilAsync(
            () => productsEvents.Any(list => list.Any(p => p.Sku == "SKU-100" && p.Name == "But bi xanh")),
            TimeSpan.FromSeconds(2),
            "OnProductsUpdated raised for optimistic rename");

        OutboxItem item = store.GetOutbox()[0];
        Assert.Equal(ProtocolMessageTypes.UpdateName, item.Type);
        Assert.True(Guid.TryParse(item.TxId, out Guid _));
        JsonElement payload = TestData.ParseJson(item.PayloadJson);
        Assert.Equal(item.TxId, payload.GetProperty("tx_id").GetString());
        Assert.Equal("BRANCH_B", payload.GetProperty("branch_id").GetString());
        Assert.Equal("SKU-100", payload.GetProperty("sku").GetString());
        Assert.Equal("But bi xanh", payload.GetProperty("new_name").GetString());
        Assert.Equal(3, payload.GetProperty("base_version").GetInt32());
        long timestamp = payload.GetProperty("timestamp").GetInt64();
        long nowSeconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        Assert.InRange(timestamp, nowSeconds - 60, nowSeconds + 60);
        Assert.False(payload.TryGetProperty("baseVersion", out _));
    }

    [Fact]
    public async Task BlockingProductsUpdatedHandler_DoesNotBlockHeartbeatOrConnection()
    {
        using var temp = new TempDirectory();
        var store = new LocalStore(temp.Path);
        store.ReplaceProducts(new[] { new Product("SKU-100", "But bi", 50, 1) });
        await using var server = new FakeSyncServer();
        string snapshotJson = JsonSerializer.Serialize(new
        {
            products = new[] { new { sku = "SKU-100", name = "But bi", qty = 50, version = 1 } },
        });
        server.OnEnvelope = async (connection, envelope) =>
        {
            if (envelope.Type == ProtocolMessageTypes.SyncAllReq)
            {
                await connection.SendAsync(ProtocolMessageTypes.SyncAllRes, snapshotJson);
            }
        };
        await using var engine = new SyncEngine(store, temp.Combine("config.json"));
        var onlineTcs = TestData.CreateTcs<bool>();
        int offlineObserved = 0;
        engine.OnConnectionStatusChanged += isOnline =>
        {
            if (isOnline)
            {
                onlineTcs.TrySetResult(true);
            }
            else
            {
                Interlocked.Exchange(ref offlineObserved, 1);
            }
        };
        engine.Start(IPAddress.Loopback.ToString(), server.Port, "BRANCH_A");
        await TestWait.AwaitAsync(onlineTcs.Task, TimeSpan.FromSeconds(5), "engine online");
        await TestWait.WaitUntilAsync(() => server.AcceptedConnections >= 1, TimeSpan.FromSeconds(2), "server accepted engine");
        await Task.Delay(150);

        using var release = new ManualResetEventSlim(false);
        var enteredTcs = TestData.CreateTcs<bool>();
        int blocked = 0;
        engine.OnProductsUpdated += _ =>
        {
            if (Interlocked.Exchange(ref blocked, 1) == 0)
            {
                enteredTcs.TrySetResult(true);
                release.Wait(TimeSpan.FromSeconds(15));
            }
        };

        try
        {
            ClientConnection connection = server.ActiveConnection!;
            Assert.NotNull(connection);
            await connection.SendAsync(
                ProtocolMessageTypes.BroadcastUpdate,
                "{\"sku\":\"SKU-100\",\"name\":\"But bi\",\"qty\":48,\"version\":2}");
            await TestWait.AwaitAsync(enteredTcs.Task, TimeSpan.FromSeconds(2), "products updated handler entered");
            await Task.Delay(TimeSpan.FromMilliseconds(4200));
            Assert.True(
                engine.IsOnline,
                "Engine went offline while an event handler blocked; events must not block the socket reader or heartbeat.");
            Assert.Equal(0, Volatile.Read(ref offlineObserved));
        }
        finally
        {
            release.Set();
        }

        await TestWait.WaitUntilAsync(
            () => engine.GetProducts().Single(p => p.Sku == "SKU-100").Qty == 48,
            TimeSpan.FromSeconds(3),
            "broadcast applied after handler released");
    }
}
