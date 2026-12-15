using System.Collections.Concurrent;
using System.Net;
using NT106.R14._1_Lab06_Nhom4.Client;
using Xunit;

namespace ClientCore.Tests;

public sealed class SyncEngineScenariosTests
{
    private static SyncEngine NewEngine(TempDirectory temp)
    {
        LocalStore store = new(temp.Path);
        return new SyncEngine(store, Path.Combine(temp.Path, "config.json"));
    }

    private static void SeedProduct(LocalStore store, int qty, int version = 1, string name = "But bi") =>
        store.ReplaceProducts([new Product("SKU-100", name, qty, version)]);

    [Fact]
    public async Task FifoFlush_WaitsForMatchingAck_IgnoresWrongAck_RemovesOnlyAfterAck()
    {
        using TempDirectory temp = TestUtil.NewTempDirectory();
        LocalStore store = new(temp.Path);
        SeedProduct(store, 50);
        await using FakeSyncServer server = new();
        TaskCompletionSource<bool> releaseFirst = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<string> firstTx = new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<string> acked = [];
        server.OnEnvelope = async (envelope, connection) =>
        {
            if (envelope.Type == ProtocolMessageTypes.SyncAllReq)
            {
                await connection.SendAsync(new TcpEnvelope(
                    ProtocolMessageTypes.SyncAllRes,
                    TestUtil.Json("""{"products":[{"sku":"SKU-100","name":"But bi","qty":50,"version":1}]}""")));
                return;
            }

            if (envelope.Type != ProtocolMessageTypes.TxInventory)
            {
                return;
            }

            string txId = envelope.Payload.GetProperty("tx_id").GetString()!;
            if (firstTx.Task.IsCompleted)
            {
                await connection.SendAsync(new TcpEnvelope(
                    ProtocolMessageTypes.Ack,
                    TestUtil.Json($$"""{"tx_id":"{{txId}}","status":"OK"}""")));
                lock (acked)
                {
                    acked.Add(txId);
                }

                return;
            }

            firstTx.TrySetResult(txId);
            await connection.SendAsync(new TcpEnvelope(
                ProtocolMessageTypes.Ack,
                TestUtil.Json("""{"tx_id":"wrong-tx","status":"OK"}""")));
            await releaseFirst.Task;
            await connection.SendAsync(new TcpEnvelope(
                ProtocolMessageTypes.Ack,
                TestUtil.Json($$"""{"tx_id":"{{txId}}","status":"OK"}""")));
            lock (acked)
            {
                acked.Add(txId);
            }
        };

        SyncEngine engine = NewEngine(temp);
        string ip = IPAddress.Loopback.ToString();
        engine.Start(ip, TestUtil.UnusedLoopbackPort(), "BRANCH_A");
        engine.EnqueueInventoryDelta("SKU-100", -1);
        engine.EnqueueInventoryDelta("SKU-100", -2);
        engine.EnqueueInventoryDelta("SKU-100", -3);
        IReadOnlyList<OutboxItem> queued = new LocalStore(temp.Path).GetOutbox();
        Assert.Equal(3, queued.Count);

        engine.Start(ip, server.Port, "BRANCH_A");
        string first = await firstTx.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(queued[0].TxId, first);
        await Task.Delay(250);
        Assert.Equal(1, server.Received.Count(x => x.Type == ProtocolMessageTypes.TxInventory));
        Assert.Equal(3, engine.PendingOutboxCount);

        releaseFirst.TrySetResult(true);
        await TestUtil.WaitUntilAsync(() => engine.PendingOutboxCount == 0, 8000);
        List<string> sentOrder;
        lock (acked)
        {
            sentOrder = [.. acked];
        }

        Assert.Equal(queued.Select(x => x.TxId).ToArray(), server.Received
            .Where(x => x.Type == ProtocolMessageTypes.TxInventory)
            .Select(x => x.Payload.GetProperty("tx_id").GetString())
            .ToArray());
        Assert.Equal(3, sentOrder.Count);
        Assert.Empty(store.GetOutbox());
        await engine.StopAsync();
    }

    [Fact]
    public async Task MidSyncCuts_RetrySameTxIds_ExactlyOnceEffect_NoDuplicates()
    {
        using TempDirectory temp = TestUtil.NewTempDirectory();
        LocalStore store = new(temp.Path);
        SeedProduct(store, 30);
        await using FakeSyncServer server = new();
        object stateGate = new();
        int serverQty = 30;
        HashSet<string> applied = [];
        ConcurrentDictionary<string, int> deliveries = new();
        HashSet<FakeConnection> dropped = [];

        server.OnEnvelope = async (envelope, connection) =>
        {
            if (envelope.Type == ProtocolMessageTypes.SyncAllReq)
            {
                int qty;
                lock (stateGate)
                {
                    qty = serverQty;
                }

                await connection.SendAsync(new TcpEnvelope(
                    ProtocolMessageTypes.SyncAllRes,
                    TestUtil.Json(
                        $$"""{"products":[{"sku":"SKU-100","name":"But bi","qty":{{qty}},"version":1}]}""")));
                return;
            }

            if (envelope.Type != ProtocolMessageTypes.TxInventory)
            {
                return;
            }

            string txId = envelope.Payload.GetProperty("tx_id").GetString()!;
            int delta = envelope.Payload.GetProperty("delta").GetInt32();
            deliveries.AddOrUpdate(txId, 1, (_, count) => count + 1);
            bool shouldDrop;
            int newQty;
            lock (stateGate)
            {
                shouldDrop = dropped.Count < 3 && dropped.Add(connection);
                if (applied.Add(txId))
                {
                    serverQty += delta;
                }

                newQty = serverQty;
            }

            if (shouldDrop)
            {
                connection.Close();
                return;
            }

            await connection.SendAsync(new TcpEnvelope(
                ProtocolMessageTypes.Ack,
                TestUtil.Json($$"""{"tx_id":"{{txId}}","status":"OK"}""")));
            await server.BroadcastAsync(new TcpEnvelope(
                ProtocolMessageTypes.BroadcastUpdate,
                TestUtil.Json($$"""{"sku":"SKU-100","name":"But bi","qty":{{newQty}},"version":1}""")));
        };

        SyncEngine engine = NewEngine(temp);
        string ip = IPAddress.Loopback.ToString();
        engine.Start(ip, TestUtil.UnusedLoopbackPort(), "BRANCH_A");
        for (int i = 0; i < 20; i++)
        {
            engine.EnqueueInventoryDelta("SKU-100", -1);
        }

        engine.Start(ip, server.Port, "BRANCH_A");
        await TestUtil.WaitUntilAsync(() => engine.PendingOutboxCount == 0, 20000);
        await TestUtil.WaitUntilAsync(() => engine.GetProducts().Single().Qty == 10, 5000);

        Assert.Equal(20, deliveries.Count);
        Assert.All(deliveries.Values, count => Assert.True(count >= 1));
        Assert.Contains(deliveries.Values, count => count > 1);
        Assert.Equal(20, applied.Count);
        Assert.Equal(10, serverQty);
        Assert.Equal(10, new LocalStore(temp.Path).FindProduct("SKU-100")?.Qty);
        Assert.Empty(new LocalStore(temp.Path).GetOutbox());
        await engine.StopAsync();
    }

    [Fact]
    public async Task D3_ConcurrentOfflineAndOnlineDeltas_ConvergeTo37()
    {
        using TempDirectory tempA = TestUtil.NewTempDirectory();
        using TempDirectory tempB = TestUtil.NewTempDirectory();
        LocalStore storeA = new(tempA.Path);
        LocalStore storeB = new(tempB.Path);
        SeedProduct(storeA, 45);
        SeedProduct(storeB, 45);
        await using FakeSyncServer server = new();
        object stateGate = new();
        int serverQty = 45;
        HashSet<string> applied = [];

        server.OnEnvelope = async (envelope, connection) =>
        {
            if (envelope.Type == ProtocolMessageTypes.SyncAllReq)
            {
                int qty;
                lock (stateGate)
                {
                    qty = serverQty;
                }

                await connection.SendAsync(new TcpEnvelope(
                    ProtocolMessageTypes.SyncAllRes,
                    TestUtil.Json(
                        $$"""{"products":[{"sku":"SKU-100","name":"But bi","qty":{{qty}},"version":1}]}""")));
                return;
            }

            if (envelope.Type != ProtocolMessageTypes.TxInventory)
            {
                return;
            }

            string txId = envelope.Payload.GetProperty("tx_id").GetString()!;
            int delta = envelope.Payload.GetProperty("delta").GetInt32();
            int newQty;
            lock (stateGate)
            {
                if (applied.Add(txId))
                {
                    serverQty += delta;
                }

                newQty = serverQty;
            }

            await connection.SendAsync(new TcpEnvelope(
                ProtocolMessageTypes.Ack,
                TestUtil.Json($$"""{"tx_id":"{{txId}}","status":"OK"}""")));
            await server.BroadcastAsync(new TcpEnvelope(
                ProtocolMessageTypes.BroadcastUpdate,
                TestUtil.Json($$"""{"sku":"SKU-100","name":"But bi","qty":{{newQty}},"version":1}""")));
        };

        SyncEngine engineB = new(storeB, Path.Combine(tempB.Path, "config.json"));
        SyncEngine engineA = new(storeA, Path.Combine(tempA.Path, "config.json"));
        string ip = IPAddress.Loopback.ToString();
        engineB.Start(ip, server.Port, "BRANCH_B");
        await TestUtil.WaitUntilAsync(() => engineB.IsOnline, 5000);
        engineB.EnqueueInventoryDelta("SKU-100", -3);
        await TestUtil.WaitUntilAsync(() => engineB.PendingOutboxCount == 0 && engineB.GetProducts().Single().Qty == 42, 5000);

        engineA.Start(ip, TestUtil.UnusedLoopbackPort(), "BRANCH_A");
        engineA.EnqueueInventoryDelta("SKU-100", -5);
        Assert.Equal(40, engineA.GetProducts().Single().Qty);
        engineA.Start(ip, server.Port, "BRANCH_A");

        await TestUtil.WaitUntilAsync(
            () => engineA.PendingOutboxCount == 0
                && engineA.GetProducts().Single().Qty == 37
                && engineB.GetProducts().Single().Qty == 37
                && serverQty == 37,
            10000);
        Assert.Equal(37, new LocalStore(tempA.Path).FindProduct("SKU-100")?.Qty);
        Assert.Equal(37, new LocalStore(tempB.Path).FindProduct("SKU-100")?.Qty);
        await engineA.StopAsync();
        await engineB.StopAsync();
    }

    [Fact]
    public async Task D7_PendingQueueSurvivesRestart_AndSyncsFiveReceipts()
    {
        using TempDirectory temp = TestUtil.NewTempDirectory();
        LocalStore store = new(temp.Path);
        SeedProduct(store, 50);
        SyncEngine first = new(store, Path.Combine(temp.Path, "config.json"));
        string ip = IPAddress.Loopback.ToString();
        first.Start(ip, TestUtil.UnusedLoopbackPort(), "BRANCH_A");
        for (int i = 0; i < 5; i++)
        {
            first.EnqueueInventoryDelta("SKU-100", -1);
        }

        Assert.Equal(5, first.PendingOutboxCount);
        LocalStore reloaded = new(temp.Path);
        Assert.Equal(5, reloaded.OutboxCount);
        List<string> expectedTx = reloaded.GetOutbox().Select(x => x.TxId).ToList();
        await first.StopAsync();

        await using FakeSyncServer server = new();
        ConcurrentBag<string> delivered = [];
        server.OnEnvelope = async (envelope, connection) =>
        {
            if (envelope.Type == ProtocolMessageTypes.SyncAllReq)
            {
                await connection.SendAsync(new TcpEnvelope(
                    ProtocolMessageTypes.SyncAllRes,
                    TestUtil.Json("""{"products":[{"sku":"SKU-100","name":"But bi","qty":45,"version":1}]}""")));
            }
            else if (envelope.Type == ProtocolMessageTypes.TxInventory)
            {
                string txId = envelope.Payload.GetProperty("tx_id").GetString()!;
                delivered.Add(txId);
                await connection.SendAsync(new TcpEnvelope(
                    ProtocolMessageTypes.Ack,
                    TestUtil.Json($$"""{"tx_id":"{{txId}}","status":"OK"}""")));
            }
        };

        SyncEngine second = new(new LocalStore(temp.Path), Path.Combine(temp.Path, "config.json"));
        second.Start(ip, server.Port, "BRANCH_A");
        await TestUtil.WaitUntilAsync(() => second.PendingOutboxCount == 0, 10000);
        Assert.Equal(expectedTx.OrderBy(x => x), delivered.OrderBy(x => x));
        Assert.Equal(5, delivered.Distinct().Count());
        await second.StopAsync();
    }
}
