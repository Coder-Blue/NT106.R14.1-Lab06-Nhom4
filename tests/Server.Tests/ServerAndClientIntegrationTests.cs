using System.Net;
using System.Net.Sockets;
using Lab06.Server.Data;
using Lab06.Server.Inventory;
using Lab06.Server.Network;
using Lab06.Shared.Protocol;
using Microsoft.Data.Sqlite;
using NT106.R14._1_Lab06_Nhom4.Client;
using NT106.R14._1_Lab06_Nhom4.Models;
using NT106.R14._1_Lab06_Nhom4.Services;
using Xunit;

namespace Server.Tests;

public sealed class ServerAndClientIntegrationTests
{
    [Fact]
    public void Repository_AppliesDeltasIdempotently_AndLogsRenameConflicts()
    {
        string dbPath = NewTempFile("repo") + ".db";
        try
        {
            InventoryRepository repository = new(dbPath);
            repository.Initialize();
            Assert.Equal(50, repository.GetAllProducts().Single(p => p.Sku == "SKU-100").Qty);

            ApplyResult applied = repository.ApplyInventory(Tx("tx-1", "SKU-100", -5));
            Assert.Equal(ApplyOutcome.Applied, applied.Outcome);
            Assert.Equal(45, applied.Product!.Qty);
            ApplyResult duplicate = repository.ApplyInventory(Tx("tx-1", "SKU-100", -5));
            Assert.Equal(ApplyOutcome.Duplicate, duplicate.Outcome);
            Assert.Equal(45, duplicate.Product!.Qty);

            for (int i = 0; i < 20; i++)
            {
                Assert.Equal(ApplyOutcome.Applied, repository.ApplyInventory(Tx($"d5-{i}", "SKU-100", -1)).Outcome);
            }

            for (int i = 0; i < 20; i++)
            {
                Assert.Equal(ApplyOutcome.Duplicate, repository.ApplyInventory(Tx($"d5-{i}", "SKU-100", -1)).Outcome);
            }

            Assert.Equal(25, repository.GetAllProducts().Single(p => p.Sku == "SKU-100").Qty);
            Assert.Equal(20L, Scalar(dbPath, "SELECT COUNT(*) FROM Transactions WHERE tx_id LIKE 'd5-%';"));

            ApplyResult conflict = repository.ApplyRename(Rename("r-1", "SKU-100", "But bi xanh", 99));
            Assert.Equal(ApplyOutcome.Conflict, conflict.Outcome);
            Assert.Equal(1L, Scalar(dbPath, "SELECT COUNT(*) FROM ConflictLog;"));
            ApplyResult renamed = repository.ApplyRename(Rename("r-2", "SKU-100", "But bi xanh", 1));
            Assert.Equal(ApplyOutcome.Applied, renamed.Outcome);
            Assert.Equal(2, renamed.Product!.Version);
            Assert.Equal("But bi xanh", renamed.Product.Name);
            Assert.Equal(ApplyOutcome.Duplicate, repository.ApplyRename(Rename("r-2", "SKU-100", "But bi xanh", 1)).Outcome);
        }
        finally
        {
            DeleteDb(dbPath);
        }
    }

    [Fact]
    public async Task RealServerAndTwoClients_D1D3D4_FullFlow()
    {
        string root = NewTempFile("flow");
        Directory.CreateDirectory(root);
        string dbPath = Path.Combine(root, "inventory.db");
        InventoryRepository repository = new(dbPath);
        repository.Initialize();
        ConnectionHub hub = new();
        using InventoryService inventory = new(repository, hub);
        MessageRouter router = new(inventory);
        int port = FreePort();
        TcpServer server = new(port, hub, router, TimeSpan.FromSeconds(10));
        using CancellationTokenSource serverCts = new();
        Task serverTask = server.RunAsync(serverCts.Token);

        SyncEngine? engineA = null;
        SyncEngine? engineB = null;
        try
        {
            string ip = IPAddress.Loopback.ToString();
            engineA = NewEngine(Path.Combine(root, "a"));
            engineB = NewEngine(Path.Combine(root, "b"));
            engineA.Start(ip, port, "BRANCH_A");
            engineB.Start(ip, port, "BRANCH_B");
            await WaitUntilAsync(() =>
                engineA.GetProducts().Any(p => p.Sku == "SKU-100") &&
                engineB.GetProducts().Any(p => p.Sku == "SKU-100"));

            engineA.EnqueueInventoryDelta("SKU-100", -5);
            await WaitUntilAsync(() =>
                engineA.PendingOutboxCount == 0 &&
                Qty(engineA, "SKU-100") == 45 &&
                Qty(engineB, "SKU-100") == 45);

            await engineA.StopAsync();
            engineA.EnqueueInventoryDelta("SKU-100", -5);
            Assert.Equal(40, Qty(engineA, "SKU-100"));
            engineB.EnqueueInventoryDelta("SKU-100", -3);
            await WaitUntilAsync(() => engineB.PendingOutboxCount == 0 && Qty(engineB, "SKU-100") == 42);
            engineA.Start(ip, port, "BRANCH_A");
            await WaitUntilAsync(() =>
                engineA.PendingOutboxCount == 0 &&
                Qty(engineA, "SKU-100") == 37 &&
                Qty(engineB, "SKU-100") == 37);
            Assert.Equal(37, repository.GetAllProducts().Single(p => p.Sku == "SKU-100").Qty);

            TaskCompletionSource<NameConflict> conflictTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
            engineA.OnNameConflict += conflict => conflictTcs.TrySetResult(conflict);
            await engineA.StopAsync();
            engineA.EnqueueRename("SKU-100", "But bi xanh");
            engineB.EnqueueRename("SKU-100", "But bi xanh Thien Long");
            await WaitUntilAsync(() =>
                engineB.PendingOutboxCount == 0 &&
                engineB.GetProducts().Single(p => p.Sku == "SKU-100").Name == "But bi xanh Thien Long" &&
                engineB.GetProducts().Single(p => p.Sku == "SKU-100").Version == 2);
            engineA.Start(ip, port, "BRANCH_A");
            NameConflict conflict = await conflictTcs.Task.WaitAsync(TimeSpan.FromSeconds(8));
            Assert.Equal("But bi xanh", conflict.LocalName);
            Assert.Equal("But bi xanh Thien Long", conflict.ServerName);
            Assert.Equal(2, conflict.ServerVersion);
            await WaitUntilAsync(() => engineA.PendingOutboxCount == 0);
            Assert.Equal("But bi xanh Thien Long", engineA.GetProducts().Single(p => p.Sku == "SKU-100").Name);
            Assert.True(Scalar(dbPath, "SELECT COUNT(*) FROM ConflictLog;") >= 1);

            engineA.EnqueueRename("SKU-100", conflict.LocalName);
            await WaitUntilAsync(() =>
                engineA.PendingOutboxCount == 0 &&
                engineA.GetProducts().Single(p => p.Sku == "SKU-100").Name == "But bi xanh" &&
                engineB.GetProducts().Single(p => p.Sku == "SKU-100").Name == "But bi xanh");
            Assert.Equal(3, repository.GetAllProducts().Single(p => p.Sku == "SKU-100").Version);
        }
        finally
        {
            if (engineA is not null)
            {
                await engineA.DisposeAsync();
            }

            if (engineB is not null)
            {
                await engineB.DisposeAsync();
            }

            await serverCts.CancelAsync();
            try
            {
                await serverTask.WaitAsync(TimeSpan.FromSeconds(3));
            }
            catch
            {
            }

            DeleteDb(dbPath);
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch
            {
            }
        }
    }

    [Fact]
    public async Task AdapterMockMode_ConnectSellRenameAndDispose()
    {
        string dir = NewTempFile("adapter");
        Directory.CreateDirectory(dir);
        try
        {
            SyncEngine engine = new(new LocalStore(dir), Path.Combine(dir, "config.json")) { MockMode = true };
            using SyncEngineInventoryClientService adapter = new(engine);
            TaskCompletionSource<InventoryUpdatedEventArgs> changed =
                new(TaskCreationOptions.RunContinuationsAsynchronously);
            adapter.InventoryChanged += (_, args) =>
            {
                if (args.Items.Count == 1 && args.Items[0].Quantity == 45)
                {
                    changed.TrySetResult(args);
                }
            };

            ConnectResult result = await adapter.ConnectAsync(new ConnectionConfig("192.168.1.100", 9000, "BRANCH_A"));
            Assert.True(result.IsSuccess);
            await WaitUntilAsync(() => adapter.IsOnline && adapter.GetCurrentItems().Count == 1);
            Assert.Equal("BRANCH_A", adapter.BranchId);
            await adapter.SubmitStockDeltaAsync("SKU-100", -5);
            InventoryUpdatedEventArgs updated = await changed.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(45, updated.Items[0].Quantity);
            await WaitUntilAsync(() => adapter.PendingQueueCount == 0);

            await adapter.RenameItemAsync("SKU-100", "But bi xanh", 1);
            await WaitUntilAsync(() => adapter.GetCurrentItems().Single().Name == "But bi xanh");
            await WaitUntilAsync(() => adapter.GetCurrentItems().Single().Version == 2);
        }
        finally
        {
            try
            {
                Directory.Delete(dir, recursive: true);
            }
            catch
            {
            }
        }
    }

    private static SyncEngine NewEngine(string dir)
    {
        Directory.CreateDirectory(dir);
        LocalStore store = new(dir);
        store.ReplaceProducts([new Product("SKU-100", "But bi", 50, 1)]);
        return new SyncEngine(store, Path.Combine(dir, "config.json"));
    }

    private static long Qty(SyncEngine engine, string sku) =>
        engine.GetProducts().Single(p => p.Sku == sku).Qty;

    private static TxInventoryPayload Tx(string txId, string sku, int delta) =>
        new(txId, "BRANCH_A", sku, delta, DateTimeOffset.UtcNow.ToUnixTimeSeconds());

    private static Lab06.Shared.Protocol.UpdateNamePayload Rename(string txId, string sku, string name, int baseVersion) =>
        new(txId, "BRANCH_A", sku, name, baseVersion, DateTimeOffset.UtcNow.ToUnixTimeSeconds());

    private static async Task WaitUntilAsync(Func<bool> condition, int timeoutMs = 8000)
    {
        DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("Condition not met in time.");
            }

            await Task.Delay(25);
        }
    }

    private static int FreePort()
    {
        TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static string NewTempFile(string label) =>
        Path.Combine(Path.GetTempPath(), $"lab06-{label}-{Guid.NewGuid():N}");

    private static long Scalar(string dbPath, string sql)
    {
        using SqliteConnection connection = new($"Data Source={dbPath}");
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(command.ExecuteScalar());
    }

    private static void DeleteDb(string dbPath)
    {
        foreach (string path in new[] { dbPath, dbPath + "-wal", dbPath + "-shm" })
        {
            try
            {
                File.Delete(path);
            }
            catch
            {
            }
        }
    }
}
