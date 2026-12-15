using NT106.R14._1_Lab06_Nhom4.Client;
using Xunit;

namespace ClientCore.Tests;

public sealed class LocalStoreTests
{
    [Fact]
    public void NewStore_WithNoFiles_IsEmpty_AndUsesExpectedFileNames()
    {
        using TempDirectory temp = TestUtil.NewTempDirectory();
        LocalStore store = new(temp.Path);
        Assert.Empty(store.GetProducts());
        Assert.Empty(store.GetOutbox());
        Assert.Equal(Path.Combine(temp.Path, "products.json"), store.ProductsPath);
        Assert.Equal(Path.Combine(temp.Path, "outbox.json"), store.OutboxPath);
    }

    [Fact]
    public void Store_PersistsProductsAndOutbox_AtomicWithoutTmp()
    {
        using TempDirectory temp = TestUtil.NewTempDirectory();
        LocalStore store = new(temp.Path);
        store.ReplaceProducts([new Product("SKU-100", "But bi", 50, 1)]);
        OutboxItem first = new(Guid.NewGuid().ToString(), ProtocolMessageTypes.TxInventory, """{"sku":"SKU-100","delta":-5}""", DateTimeOffset.UtcNow);
        store.EnqueueOutbox(first);

        Assert.True(File.Exists(store.ProductsPath));
        Assert.True(File.Exists(store.OutboxPath));
        Assert.False(File.Exists(store.ProductsPath + ".tmp"));
        Assert.False(File.Exists(store.OutboxPath + ".tmp"));
        string json = File.ReadAllText(store.OutboxPath);
        Assert.Contains(first.TxId, json);
    }

    [Fact]
    public void Store_ReloadsFromDisk_PreservesFifoAndRemoval()
    {
        using TempDirectory temp = TestUtil.NewTempDirectory();
        LocalStore first = new(temp.Path);
        first.ReplaceProducts([new Product("SKU-100", "But bi", 50, 1)]);
        for (int i = 0; i < 5; i++)
        {
            first.EnqueueOutbox(new OutboxItem(
                $"tx-{i}",
                ProtocolMessageTypes.TxInventory,
                $$"""{"seq":{{i}}}""",
                DateTimeOffset.UtcNow.AddSeconds(i)));
        }

        LocalStore reloaded = new(temp.Path);
        Assert.Equal(5, reloaded.OutboxCount);
        Assert.Equal(["tx-0", "tx-1", "tx-2", "tx-3", "tx-4"], reloaded.GetOutbox().Select(x => x.TxId));
        Assert.Equal("tx-0", reloaded.PeekOutbox()?.TxId);
        Assert.True(reloaded.RemoveOutbox("tx-0"));
        Assert.False(reloaded.RemoveOutbox("missing"));

        LocalStore afterRemove = new(temp.Path);
        Assert.Equal(["tx-1", "tx-2", "tx-3", "tx-4"], afterRemove.GetOutbox().Select(x => x.TxId));
        Assert.Equal(50, afterRemove.FindProduct("SKU-100")?.Qty);
    }

    [Fact]
    public void Store_UpdatesQtyAndName_AndPersists()
    {
        using TempDirectory temp = TestUtil.NewTempDirectory();
        LocalStore store = new(temp.Path);
        store.ReplaceProducts([new Product("SKU-100", "But bi", 50, 1)]);
        Product? updated = store.ApplyInventoryDelta("SKU-100", -5);
        Assert.Equal(45, updated?.Qty);
        Assert.Equal(40, store.ApplyInventoryDelta("SKU-100", -5)?.Qty);
        Assert.Null(store.ApplyInventoryDelta("missing", -1));
        Product? renamed = store.ApplyRename("SKU-100", "But bi xanh");
        Assert.Equal("But bi xanh", renamed?.Name);
        Assert.Null(store.ApplyRename("missing", "x"));

        LocalStore reloaded = new(temp.Path);
        Product product = Assert.Single(reloaded.GetProducts());
        Assert.Equal(40, product.Qty);
        Assert.Equal("But bi xanh", product.Name);
        Assert.Equal(1, product.Version);
    }

    [Fact]
    public void Store_CorruptFile_ThrowsInvalidDataException()
    {
        using TempDirectory temp = TestUtil.NewTempDirectory();
        File.WriteAllText(Path.Combine(temp.Path, "outbox.json"), "{broken");
        Assert.Throws<InvalidDataException>(() => new LocalStore(temp.Path));
    }

    [Fact]
    public async Task Store_ConcurrentEnqueue_IsThreadSafeAndKeepsAllItems()
    {
        using TempDirectory temp = TestUtil.NewTempDirectory();
        LocalStore store = new(temp.Path);
        Task[] tasks = [.. Enumerable.Range(0, 20).Select(i => Task.Run(() =>
            store.EnqueueOutbox(new OutboxItem($"tx-{i}", ProtocolMessageTypes.TxInventory, "{}", DateTimeOffset.UtcNow))))];
        await Task.WhenAll(tasks);
        Assert.Equal(20, store.OutboxCount);
        Assert.Equal(20, new LocalStore(temp.Path).OutboxCount);
    }
}
