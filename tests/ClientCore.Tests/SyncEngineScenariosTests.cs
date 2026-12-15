using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Text.Json;
using NT106.R14._1_Lab06_Nhom4.Client;
using Xunit;

namespace ClientCore.Tests;

public sealed class SyncEngineScenariosTests
{
    [Fact]
    public async Task FifoAck_DrainsOneAtATime_IgnoresWrongAck_AndPersistsFinalState()
    {
        using var temp = new TempDirectory();
        var store = new LocalStore(temp.Path);
        store.ReplaceProducts(new[] { new Product("SKU-100", "But bi", 50, 1) });
        int closedPort = TestData.GetUnusedLoopbackPort();
        await using var engine = new SyncEngine(store, temp.Combine("config.json"));
        engine.Start(IPAddress.Loopback.ToString(), closedPort, "BRANCH_A");
        await Task.Delay(250);
        Assert.False(engine.IsOnline);

        engine.EnqueueInventoryDelta("SKU-100", -1);
        engine.EnqueueInventoryDelta("SKU-100", -2);
        engine.EnqueueInventoryDelta("SKU-100", -3);
        Assert.Equal(44, engine.GetProducts().Single(p => p.Sku == "SKU-100").Qty);
        OutboxItem[] initialOutbox = store.GetOutbox().ToArray();
        Assert.Equal(3, initialOutbox.Length);
        string[] expectedTxIds = initialOutbox.Select(i => i.TxId).ToArray();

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

        engine.Start(IPAddress.Loopback.ToString(), server.Port, "BRANCH_A");

        await TestWait.WaitForEnvelopeAsync(server, e => e.Type == ProtocolMessageTypes.SyncAllReq, TimeSpan.FromSeconds(5), "SYNC_ALL_REQ after connect");
        await TestWait.WaitUntilAsync(
            () => engine.IsOnline && engine.GetProducts().Single(p => p.Sku == "SKU-100").Qty == 50,
            TimeSpan.FromSeconds(5),
            "online with snapshot applied");

        TcpEnvelope firstTx = await TestWait.WaitForEnvelopeAsync(server, e => e.Type == ProtocolMessageTypes.TxInventory, TimeSpan.FromSeconds(5), "first queued TX_INVENTORY");
        string firstTxId = firstTx.Payload.GetProperty("tx_id").GetString()!;
        Assert.Equal(expectedTxIds[0], firstTxId);
        Assert.Equal(-1, firstTx.Payload.GetProperty("delta").GetInt32());
        int serverQty = 49;
        int syncIndex = IndexOfEnvelope(server, ProtocolMessageTypes.SyncAllReq);
        int firstTxIndex = IndexOfEnvelope(server, ProtocolMessageTypes.TxInventory);
        Assert.True(syncIndex >= 0 && firstTxIndex > syncIndex, "SYNC_ALL_REQ must be sent before TX_INVENTORY on connect.");

        TcpEnvelope? earlySecond = await TestWait.TryWaitForEnvelopeAsync(server, e => e.Type == ProtocolMessageTypes.TxInventory, TimeSpan.FromMilliseconds(400));
        Assert.Null(earlySecond);
        Assert.Equal(3, engine.PendingOutboxCount);
        Assert.Equal(expectedTxIds[0], store.PeekOutbox()!.TxId);

        ClientConnection connection = server.ActiveConnection!;
        Assert.NotNull(connection);
        await connection.SendAsync(ProtocolMessageTypes.Ack, JsonSerializer.Serialize(new { tx_id = Guid.NewGuid().ToString(), status = "OK" }));
        TcpEnvelope? afterWrongAck = await TestWait.TryWaitForEnvelopeAsync(server, e => e.Type == ProtocolMessageTypes.TxInventory, TimeSpan.FromMilliseconds(400));
        Assert.Null(afterWrongAck);
        Assert.Equal(3, engine.PendingOutboxCount);
        Assert.Equal(expectedTxIds[0], store.PeekOutbox()!.TxId);
        Assert.Equal(3, store.OutboxCount);

        await connection.SendAsync(ProtocolMessageTypes.BroadcastUpdate, TestData.ProductJson(new Product("SKU-100", "But bi", serverQty, 1)));
        await connection.SendAsync(ProtocolMessageTypes.Ack, JsonSerializer.Serialize(new { tx_id = firstTxId, status = "OK" }));

        TcpEnvelope secondTx = await TestWait.WaitForEnvelopeAsync(server, e => e.Type == ProtocolMessageTypes.TxInventory, TimeSpan.FromSeconds(5), "second TX_INVENTORY after first ACK");
        Assert.Equal(expectedTxIds[1], secondTx.Payload.GetProperty("tx_id").GetString());
        Assert.Equal(-2, secondTx.Payload.GetProperty("delta").GetInt32());
        serverQty -= 2;
        Assert.Null(await TestWait.TryWaitForEnvelopeAsync(server, e => e.Type == ProtocolMessageTypes.TxInventory, TimeSpan.FromMilliseconds(350)));
        await connection.SendAsync(ProtocolMessageTypes.BroadcastUpdate, TestData.ProductJson(new Product("SKU-100", "But bi", serverQty, 1)));
        await connection.SendAsync(ProtocolMessageTypes.Ack, JsonSerializer.Serialize(new { tx_id = expectedTxIds[1], status = "OK" }));

        TcpEnvelope thirdTx = await TestWait.WaitForEnvelopeAsync(server, e => e.Type == ProtocolMessageTypes.TxInventory, TimeSpan.FromSeconds(5), "third TX_INVENTORY after second ACK");
        Assert.Equal(expectedTxIds[2], thirdTx.Payload.GetProperty("tx_id").GetString());
        Assert.Equal(-3, thirdTx.Payload.GetProperty("delta").GetInt32());
        serverQty -= 3;
        await connection.SendAsync(ProtocolMessageTypes.BroadcastUpdate, TestData.ProductJson(new Product("SKU-100", "But bi", serverQty, 1)));
        await connection.SendAsync(ProtocolMessageTypes.Ack, JsonSerializer.Serialize(new { tx_id = expectedTxIds[2], status = "OK" }));

        await TestWait.WaitUntilAsync(
            () => engine.PendingOutboxCount == 0 && store.OutboxCount == 0,
            TimeSpan.FromSeconds(5),
            "outbox drains after matching ACKs");
        await TestWait.WaitUntilAsync(
            () => engine.GetProducts().Single(p => p.Sku == "SKU-100").Qty == 44
                && new LocalStore(temp.Path).FindProduct("SKU-100")!.Qty == 44,
            TimeSpan.FromSeconds(5),
            "engine and products.json reach server qty 44");
        Assert.Equal(44, serverQty);
        Assert.Empty(new LocalStore(temp.Path).GetOutbox());
    }

    [Fact]
    public async Task D1_OnlineEdit_PropagatesToPeerWithinTwoSeconds()
    {
        using var tempA = new TempDirectory();
        using var tempB = new TempDirectory();
        var storeA = new LocalStore(tempA.Path);
        var storeB = new LocalStore(tempB.Path);
        await using var server = new ScriptedInventoryServer(new[] { new Product("SKU-100", "But bi", 50, 1) });
        await using var engineA = new SyncEngine(storeA, tempA.Combine("config.json"));
        await using var engineB = new SyncEngine(storeB, tempB.Combine("config.json"));

        engineA.Start(IPAddress.Loopback.ToString(), server.Port, "BRANCH_A");
        engineB.Start(IPAddress.Loopback.ToString(), server.Port, "BRANCH_B");
        await TestWait.WaitUntilAsync(
            () => engineA.IsOnline && engineB.IsOnline
                && engineA.GetProducts().Any(p => p.Sku == "SKU-100" && p.Qty == 50)
                && engineB.GetProducts().Any(p => p.Sku == "SKU-100" && p.Qty == 50),
            TimeSpan.FromSeconds(5),
            "both engines online with initial snapshot");
        Assert.True(server.Server.AcceptedConnections >= 2);

        var peerUpdate = TestData.CreateTcs<TimeSpan>();
        var propagationWatch = new Stopwatch();
        engineB.OnProductsUpdated += _ =>
        {
            Product? product = engineB.GetProducts().FirstOrDefault(p => p.Sku == "SKU-100");
            if (product?.Qty == 45)
            {
                peerUpdate.TrySetResult(propagationWatch.Elapsed);
            }
        };
        propagationWatch.Start();
        engineA.EnqueueInventoryDelta("SKU-100", -5);
        TimeSpan elapsed = await TestWait.AwaitAsync(peerUpdate.Task, TimeSpan.FromSeconds(2), "B receives A's update without refresh");
        Assert.True(elapsed < TimeSpan.FromSeconds(2), $"Propagation took {elapsed.TotalMilliseconds:F0} ms, expected < 2000 ms.");
        Assert.Equal(45, engineA.GetProducts().Single(p => p.Sku == "SKU-100").Qty);
        Assert.Equal(45, engineB.GetProducts().Single(p => p.Sku == "SKU-100").Qty);
        Assert.Equal(45, server.GetProduct("SKU-100")!.Qty);
        Assert.Equal(45, new LocalStore(tempA.Path).FindProduct("SKU-100")!.Qty);
        Assert.Equal(45, new LocalStore(tempB.Path).FindProduct("SKU-100")!.Qty);
    }

    [Fact]
    public async Task D3_OfflineDeltaAndPeerSale_ConvergeTo37OnClientsAndServer()
    {
        using var tempA = new TempDirectory();
        using var tempB = new TempDirectory();
        var storeA = new LocalStore(tempA.Path);
        storeA.ReplaceProducts(new[] { new Product("SKU-100", "But bi", 45, 1) });
        var storeB = new LocalStore(tempB.Path);
        int closedPort = TestData.GetUnusedLoopbackPort();
        await using var server = new ScriptedInventoryServer(new[] { new Product("SKU-100", "But bi", 45, 1) });
        await using var engineA = new SyncEngine(storeA, tempA.Combine("config.json"));
        await using var engineB = new SyncEngine(storeB, tempB.Combine("config.json"));

        engineB.Start(IPAddress.Loopback.ToString(), server.Port, "BRANCH_B");
        await TestWait.WaitUntilAsync(
            () => engineB.IsOnline && engineB.GetProducts().Any(p => p.Sku == "SKU-100" && p.Qty == 45),
            TimeSpan.FromSeconds(5),
            "B online with snapshot qty 45");

        engineA.Start(IPAddress.Loopback.ToString(), closedPort, "BRANCH_A");
        await Task.Delay(250);
        Assert.False(engineA.IsOnline);
        engineA.EnqueueInventoryDelta("SKU-100", -5);
        Assert.Equal(40, engineA.GetProducts().Single(p => p.Sku == "SKU-100").Qty);
        await TestWait.WaitUntilAsync(() => engineA.PendingOutboxCount == 1, TimeSpan.FromSeconds(2), "A queued -5 offline");

        engineB.EnqueueInventoryDelta("SKU-100", -3);
        Assert.Equal(42, engineB.GetProducts().Single(p => p.Sku == "SKU-100").Qty);
        await TestWait.WaitUntilAsync(() => server.GetProduct("SKU-100")?.Qty == 42, TimeSpan.FromSeconds(5), "server applies B's -3 to reach 42");
        await TestWait.WaitUntilAsync(() => engineB.GetProducts().Single(p => p.Sku == "SKU-100").Qty == 42, TimeSpan.FromSeconds(5), "B shows 42 after broadcast");
        Assert.Equal(40, engineA.GetProducts().Single(p => p.Sku == "SKU-100").Qty);

        engineA.Start(IPAddress.Loopback.ToString(), server.Port, "BRANCH_A");
        await TestWait.WaitUntilAsync(() => engineA.IsOnline && engineA.PendingOutboxCount == 0, TimeSpan.FromSeconds(8), "A reconnects and flushes -5");
        await TestWait.WaitUntilAsync(() => server.GetProduct("SKU-100")?.Qty == 37, TimeSpan.FromSeconds(5), "server reaches 37");
        await TestWait.WaitUntilAsync(() => engineA.GetProducts().Single(p => p.Sku == "SKU-100").Qty == 37, TimeSpan.FromSeconds(5), "A local reaches 37");
        await TestWait.WaitUntilAsync(() => engineB.GetProducts().Single(p => p.Sku == "SKU-100").Qty == 37, TimeSpan.FromSeconds(5), "B local reaches 37");

        int qtyA = engineA.GetProducts().Single(p => p.Sku == "SKU-100").Qty;
        int qtyB = engineB.GetProducts().Single(p => p.Sku == "SKU-100").Qty;
        int qtyServer = server.GetProduct("SKU-100")!.Qty;
        Assert.Equal(37, qtyA);
        Assert.Equal(37, qtyB);
        Assert.Equal(37, qtyServer);
        Assert.NotEqual(40, qtyA);
        Assert.NotEqual(42, qtyA);
        Assert.Equal(37, new LocalStore(tempA.Path).FindProduct("SKU-100")!.Qty);
        Assert.Equal(37, new LocalStore(tempB.Path).FindProduct("SKU-100")!.Qty);
        Assert.Equal(0, new LocalStore(tempA.Path).OutboxCount);
        Assert.Equal(2, server.ProcessedTxIds.Count);
    }

    [Fact]
    public async Task D4_RenameConflict_RaisesOnNameConflict_AdoptsServerVersionAndLogs()
    {
        using var temp = new TempDirectory();
        var store = new LocalStore(temp.Path);
        store.ReplaceProducts(new[] { new Product("SKU-100", "But bi", 37, 1) });
        int closedPort = TestData.GetUnusedLoopbackPort();
        await using var engine = new SyncEngine(store, temp.Combine("config.json"));
        var conflictTcs = TestData.CreateTcs<NameConflict>();
        var logs = new ConcurrentQueue<string>();
        var productsEvents = new ConcurrentQueue<IReadOnlyList<Product>>();
        engine.OnNameConflict += conflict => conflictTcs.TrySetResult(conflict);
        engine.OnSyncLog += message => logs.Enqueue(message);
        engine.OnProductsUpdated += products => productsEvents.Enqueue(TestData.CopyProducts(products));

        engine.Start(IPAddress.Loopback.ToString(), closedPort, "BRANCH_A");
        await Task.Delay(250);
        Assert.False(engine.IsOnline);
        engine.EnqueueRename("SKU-100", "But bi xanh");
        await TestWait.WaitUntilAsync(() => engine.PendingOutboxCount == 1, TimeSpan.FromSeconds(2), "rename queued offline");
        OutboxItem queued = store.GetOutbox()[0];
        Assert.Equal(ProtocolMessageTypes.UpdateName, queued.Type);
        JsonElement queuedPayload = TestData.ParseJson(queued.PayloadJson);
        Assert.Equal(1, queuedPayload.GetProperty("base_version").GetInt32());
        Assert.Equal("But bi xanh", queuedPayload.GetProperty("new_name").GetString());

        await using var server = new ScriptedInventoryServer(new[] { new Product("SKU-100", "But bi xanh Thien Long", 37, 2) });
        engine.Start(IPAddress.Loopback.ToString(), server.Port, "BRANCH_A");

        NameConflict conflict = await TestWait.AwaitAsync(conflictTcs.Task, TimeSpan.FromSeconds(5), "OnNameConflict raised for stale base_version");
        Assert.Equal(queued.TxId, conflict.TxId);
        Assert.Equal("SKU-100", conflict.Sku);
        Assert.Equal("But bi xanh", conflict.LocalName);
        Assert.Equal("But bi xanh Thien Long", conflict.ServerName);
        Assert.Equal(2, conflict.ServerVersion);

        await TestWait.WaitUntilAsync(() => engine.PendingOutboxCount == 0 && store.OutboxCount == 0, TimeSpan.FromSeconds(3), "conflicted outbox item removed");
        await TestWait.WaitUntilAsync(
            () =>
            {
                Product? product = engine.GetProducts().FirstOrDefault(p => p.Sku == "SKU-100");
                return product is { Name: "But bi xanh Thien Long", Version: 2 };
            },
            TimeSpan.FromSeconds(3),
            "local product adopts server name and version");
        Product local = engine.GetProducts().Single(p => p.Sku == "SKU-100");
        Assert.Equal("But bi xanh Thien Long", local.Name);
        Assert.Equal(2, local.Version);
        Product persisted = new LocalStore(temp.Path).FindProduct("SKU-100")!;
        Assert.Equal("But bi xanh Thien Long", persisted.Name);
        Assert.Equal(2, persisted.Version);
        Assert.Equal(0, new LocalStore(temp.Path).OutboxCount);
        await TestWait.WaitUntilAsync(
            () => logs.Any(l => l.Contains("conflict", StringComparison.OrdinalIgnoreCase) || l.Contains("xung", StringComparison.OrdinalIgnoreCase))
                && logs.Any(l => l.Contains("SKU-100", StringComparison.OrdinalIgnoreCase)),
            TimeSpan.FromSeconds(2),
            "OnSyncLog records conflict details");
        await TestWait.WaitUntilAsync(
            () => productsEvents.Any(list => list.Any(p => p.Sku == "SKU-100" && p.Name == "But bi xanh Thien Long" && p.Version == 2)),
            TimeSpan.FromSeconds(2),
            "OnProductsUpdated raised after conflict reset");
        Assert.Equal("But bi xanh Thien Long", server.GetProduct("SKU-100")!.Name);
        Assert.Equal(2, server.GetProduct("SKU-100")!.Version);
    }

    [Fact]
    public async Task Rename_WhenAccepted_UpdatesServerVersionBroadcastsAndClearsOutbox()
    {
        using var temp = new TempDirectory();
        var store = new LocalStore(temp.Path);
        await using var server = new ScriptedInventoryServer(new[] { new Product("SKU-100", "But bi", 37, 1) });
        await using var engine = new SyncEngine(store, temp.Combine("config.json"));
        var productsEvents = new ConcurrentQueue<IReadOnlyList<Product>>();
        var logs = new ConcurrentQueue<string>();
        engine.OnProductsUpdated += products => productsEvents.Enqueue(TestData.CopyProducts(products));
        engine.OnSyncLog += message => logs.Enqueue(message);

        engine.Start(IPAddress.Loopback.ToString(), server.Port, "BRANCH_A");
        await TestWait.WaitUntilAsync(
            () => engine.IsOnline && engine.GetProducts().Any(p => p.Sku == "SKU-100" && p.Name == "But bi" && p.Version == 1),
            TimeSpan.FromSeconds(5),
            "snapshot with original name");

        engine.EnqueueRename("SKU-100", "But bi xanh");
        await TestWait.WaitUntilAsync(() => engine.PendingOutboxCount == 0 && store.OutboxCount == 0, TimeSpan.FromSeconds(5), "rename ACKed and removed from outbox");
        await TestWait.WaitUntilAsync(
            () =>
            {
                Product? product = engine.GetProducts().FirstOrDefault(p => p.Sku == "SKU-100");
                return product is { Name: "But bi xanh", Version: 2 };
            },
            TimeSpan.FromSeconds(5),
            "broadcast rename updates local product to version 2");
        Product local = engine.GetProducts().Single(p => p.Sku == "SKU-100");
        Assert.Equal("But bi xanh", local.Name);
        Assert.Equal(2, local.Version);
        Product serverProduct = server.GetProduct("SKU-100")!;
        Assert.Equal("But bi xanh", serverProduct.Name);
        Assert.Equal(2, serverProduct.Version);
        Product persisted = new LocalStore(temp.Path).FindProduct("SKU-100")!;
        Assert.Equal("But bi xanh", persisted.Name);
        Assert.Equal(2, persisted.Version);
        Assert.Equal(0, new LocalStore(temp.Path).OutboxCount);
        Assert.Single(server.ProcessedTxIds);
        await TestWait.WaitUntilAsync(
            () => productsEvents.Any(list => list.Any(p => p.Sku == "SKU-100" && p.Name == "But bi xanh" && p.Version == 2)),
            TimeSpan.FromSeconds(2),
            "OnProductsUpdated raised with renamed product");
        await TestWait.WaitUntilAsync(() => logs.Any(l => !string.IsNullOrWhiteSpace(l)), TimeSpan.FromSeconds(2), "OnSyncLog raised");
    }

    [Fact]
    public async Task D5_MidSyncCuts_RetrySameTxIds_AndApplyEachReceiptOnce()
    {
        const int receiptCount = 20;
        using var temp = new TempDirectory();
        var store = new LocalStore(temp.Path);
        store.ReplaceProducts(new[] { new Product("SKU-100", "But bi", 50, 1) });
        int closedPort = TestData.GetUnusedLoopbackPort();
        await using var engine = new SyncEngine(store, temp.Combine("config.json"));
        engine.Start(IPAddress.Loopback.ToString(), closedPort, "BRANCH_A");
        await Task.Delay(250);
        Assert.False(engine.IsOnline);

        for (int i = 0; i < receiptCount; i++)
        {
            engine.EnqueueInventoryDelta("SKU-100", -1);
        }
        Assert.Equal(30, engine.GetProducts().Single(p => p.Sku == "SKU-100").Qty);
        await TestWait.WaitUntilAsync(() => engine.PendingOutboxCount == receiptCount, TimeSpan.FromSeconds(2), "20 receipts queued");
        string[] queuedTxIds = store.GetOutbox().Select(i => i.TxId).ToArray();
        Assert.Equal(receiptCount, queuedTxIds.Length);
        Assert.Equal(receiptCount, queuedTxIds.Distinct().Count());

        await using var server = new ScriptedInventoryServer(new[] { new Product("SKU-100", "But bi", 50, 1) }, dropNewReceiptsBeforeAck: 3);
        engine.Start(IPAddress.Loopback.ToString(), server.Port, "BRANCH_A");

        await TestWait.WaitUntilAsync(
            () => engine.IsOnline
                && engine.PendingOutboxCount == 0
                && store.OutboxCount == 0
                && server.ProcessedTxIds.Count == receiptCount
                && server.GetProduct("SKU-100")?.Qty == 30
                && engine.GetProducts().Any(p => p.Sku == "SKU-100" && p.Qty == 30),
            TimeSpan.FromSeconds(25),
            "network cuts heal and all 20 receipts sync");

        Assert.Equal(receiptCount, server.ProcessedTxIds.Count);
        Assert.Equal(
            queuedTxIds.OrderBy(id => id, StringComparer.Ordinal).ToArray(),
            server.ProcessedTxIds.OrderBy(id => id, StringComparer.Ordinal).ToArray());
        Assert.Equal(30, server.GetProduct("SKU-100")!.Qty);
        Assert.Equal(30, engine.GetProducts().Single(p => p.Sku == "SKU-100").Qty);
        Assert.Equal(30, new LocalStore(temp.Path).FindProduct("SKU-100")!.Qty);
        Assert.Equal(0, new LocalStore(temp.Path).OutboxCount);
        Assert.True(server.Server.AcceptedConnections >= 4, $"Expected at least 4 connections after 3 cuts, got {server.Server.AcceptedConnections}.");
        Assert.Equal(receiptCount + 3, server.TotalDeliveries);
        for (int i = 0; i < 3; i++)
        {
            Assert.Equal(2, server.GetDeliveryCount(queuedTxIds[i]));
        }
        for (int i = 3; i < receiptCount; i++)
        {
            Assert.Equal(1, server.GetDeliveryCount(queuedTxIds[i]));
        }
    }

    [Fact]
    public async Task D6_ColdStart_DownloadsSnapshotPersistsAndRaisesProductsUpdated()
    {
        using var temp = new TempDirectory();
        var store = new LocalStore(temp.Path);
        await using var server = new ScriptedInventoryServer(new[]
        {
            new Product("SKU-100", "But bi", 37, 2),
            new Product("SKU-200", "But chi", 10, 1),
        });
        await using var engine = new SyncEngine(store, temp.Combine("config.json"));
        var productsEvents = new ConcurrentQueue<IReadOnlyList<Product>>();
        engine.OnProductsUpdated += products => productsEvents.Enqueue(TestData.CopyProducts(products));

        engine.Start(IPAddress.Loopback.ToString(), server.Port, "BRANCH_C");
        await TestWait.WaitUntilAsync(() => engine.IsOnline && engine.GetProducts().Count == 2, TimeSpan.FromSeconds(5), "cold client downloads snapshot");
        Assert.True(server.Server.AllEnvelopes.Any(e => e.Type == ProtocolMessageTypes.SyncAllReq), "Client must send SYNC_ALL_REQ on cold start.");

        Product first = engine.GetProducts().Single(p => p.Sku == "SKU-100");
        Assert.Equal(new Product("SKU-100", "But bi", 37, 2), first);
        Product second = engine.GetProducts().Single(p => p.Sku == "SKU-200");
        Assert.Equal(new Product("SKU-200", "But chi", 10, 1), second);
        var reloaded = new LocalStore(temp.Path);
        Assert.Equal(2, reloaded.GetProducts().Count);
        Assert.Equal(first, reloaded.FindProduct("SKU-100")!);
        Assert.Equal(second, reloaded.FindProduct("SKU-200")!);
        Assert.True(File.Exists(reloaded.ProductsPath));
        await TestWait.WaitUntilAsync(
            () => productsEvents.Any(list => list.Count == 2),
            TimeSpan.FromSeconds(2),
            "OnProductsUpdated raised with snapshot");
    }

    [Fact]
    public async Task D7_PendingOutbox_SurvivesRestart_AndSyncsCompletely()
    {
        using var temp = new TempDirectory();
        var store1 = new LocalStore(temp.Path);
        store1.ReplaceProducts(new[] { new Product("SKU-100", "But bi", 50, 1) });
        int closedPort = TestData.GetUnusedLoopbackPort();
        await using var engine1 = new SyncEngine(store1, temp.Combine("config1.json"));
        engine1.Start(IPAddress.Loopback.ToString(), closedPort, "BRANCH_A");
        await Task.Delay(250);
        Assert.False(engine1.IsOnline);

        for (int i = 0; i < 5; i++)
        {
            engine1.EnqueueInventoryDelta("SKU-100", -1);
        }
        await TestWait.WaitUntilAsync(() => engine1.PendingOutboxCount == 5, TimeSpan.FromSeconds(2), "5 receipts queued before crash");
        Assert.Equal(45, engine1.GetProducts().Single(p => p.Sku == "SKU-100").Qty);

        // Engine1 is intentionally left running without StopAsync to simulate a process kill with the outbox on disk.
        var store2 = new LocalStore(temp.Path);
        Assert.Equal(5, store2.OutboxCount);
        string[] persistedTxIds = store2.GetOutbox().Select(i => i.TxId).ToArray();
        Assert.Equal(5, persistedTxIds.Distinct().Count());
        Assert.Equal(45, store2.FindProduct("SKU-100")!.Qty);

        await using var server = new ScriptedInventoryServer(new[] { new Product("SKU-100", "But bi", 50, 1) });
        await using var engine2 = new SyncEngine(store2, temp.Combine("config2.json"));
        engine2.Start(IPAddress.Loopback.ToString(), server.Port, "BRANCH_A");

        await TestWait.WaitUntilAsync(
            () => engine2.IsOnline
                && engine2.PendingOutboxCount == 0
                && server.ProcessedTxIds.Count == 5
                && server.GetProduct("SKU-100")?.Qty == 45
                && engine2.GetProducts().Any(p => p.Sku == "SKU-100" && p.Qty == 45),
            TimeSpan.FromSeconds(15),
            "restarted engine sends all 5 persisted receipts");
        Assert.Equal(5, server.ProcessedTxIds.Count);
        Assert.Equal(
            persistedTxIds.OrderBy(id => id, StringComparer.Ordinal).ToArray(),
            server.ProcessedTxIds.OrderBy(id => id, StringComparer.Ordinal).ToArray());
        Assert.Equal(5, server.TotalDeliveries);
        Assert.Equal(45, server.GetProduct("SKU-100")!.Qty);
        Assert.Equal(45, engine2.GetProducts().Single(p => p.Sku == "SKU-100").Qty);
        var storeAfter = new LocalStore(temp.Path);
        Assert.Equal(0, storeAfter.OutboxCount);
        Assert.Equal(45, storeAfter.FindProduct("SKU-100")!.Qty);
    }

    private static int IndexOfEnvelope(FakeSyncServer server, string type)
    {
        IReadOnlyList<TcpEnvelope> envelopes = server.AllEnvelopes;
        for (int i = 0; i < envelopes.Count; i++)
        {
            if (envelopes[i].Type == type)
            {
                return i;
            }
        }
        return -1;
    }
}
