using System.Collections.Concurrent;
using NT106.R14._1_Lab06_Nhom4.Client;
using Xunit;

namespace ClientCore.Tests;

public sealed class LocalStoreTests
{
    [Fact]
    public void NewStore_InEmptyDirectory_StartsWithEmptyStateAndExpectedPaths()
    {
        using var temp = new TempDirectory();
        var store = new LocalStore(temp.Path);

        Assert.Empty(store.GetProducts());
        Assert.Empty(store.GetOutbox());
        Assert.Equal(0, store.OutboxCount);
        Assert.Null(store.PeekOutbox());
        Assert.Null(store.FindProduct("SKU-100"));
        Assert.Equal(
            Path.GetFullPath(temp.Path).TrimEnd(Path.DirectorySeparatorChar),
            Path.GetFullPath(store.DataDirectory).TrimEnd(Path.DirectorySeparatorChar));
        Assert.Equal("products.json", Path.GetFileName(store.ProductsPath));
        Assert.Equal("outbox.json", Path.GetFileName(store.OutboxPath));
        Assert.Equal(
            Path.GetFullPath(store.DataDirectory).TrimEnd(Path.DirectorySeparatorChar),
            Path.GetFullPath(Path.GetDirectoryName(store.ProductsPath)!).TrimEnd(Path.DirectorySeparatorChar));
        Assert.Equal(
            Path.GetFullPath(store.DataDirectory).TrimEnd(Path.DirectorySeparatorChar),
            Path.GetFullPath(Path.GetDirectoryName(store.OutboxPath)!).TrimEnd(Path.DirectorySeparatorChar));
    }

    [Fact]
    public void EmptyFiles_AreTreatedAsEmptyCollections()
    {
        using var temp = new TempDirectory();
        File.WriteAllText(temp.Combine("products.json"), string.Empty);
        File.WriteAllText(temp.Combine("outbox.json"), string.Empty);

        var store = new LocalStore(temp.Path);

        Assert.Empty(store.GetProducts());
        Assert.Empty(store.GetOutbox());
        Assert.Equal(0, store.OutboxCount);
        Assert.Null(store.PeekOutbox());
    }

    [Fact]
    public void ReplaceProducts_PersistsReloadsAndLeavesNoTempFiles()
    {
        using var temp = new TempDirectory();
        var store = new LocalStore(temp.Path);
        var products = new[]
        {
            new Product("SKU-100", "But bi", 50, 1),
            new Product("SKU-200", "But chi", 10, 2),
        };

        store.ReplaceProducts(products);

        Assert.Equal(products, store.GetProducts().ToArray());
        Assert.Equal(products[0], store.FindProduct("SKU-100"));
        Assert.True(File.Exists(store.ProductsPath));
        AssertNoTempFiles(temp.Path);

        var reloaded = new LocalStore(temp.Path);
        Assert.Equal(products, reloaded.GetProducts().ToArray());

        store.ReplaceProducts(new[] { new Product("SKU-300", "Tay", 5, 1) });
        var replaced = new LocalStore(temp.Path);
        Assert.Equal("SKU-300", replaced.GetProducts().Single().Sku);
        Assert.Null(replaced.FindProduct("SKU-100"));
    }

    [Fact]
    public void UpsertProduct_AddsUpdatesAndReloads()
    {
        using var temp = new TempDirectory();
        var store = new LocalStore(temp.Path);
        var first = new Product("SKU-100", "But bi", 50, 1);
        var second = new Product("SKU-200", "But chi", 10, 1);

        store.UpsertProduct(first);
        store.UpsertProduct(second);
        store.UpsertProduct(first with { Qty = 45, Version = 2 });

        Assert.Equal(2, store.GetProducts().Count);
        Product? updated = store.FindProduct("SKU-100");
        Assert.NotNull(updated);
        Assert.Equal(45, updated!.Qty);
        Assert.Equal(2, updated.Version);
        AssertNoTempFiles(temp.Path);

        var reloaded = new LocalStore(temp.Path);
        Assert.Equal(2, reloaded.GetProducts().Count);
        Assert.Equal(45, reloaded.FindProduct("SKU-100")!.Qty);
        Assert.Equal(2, reloaded.FindProduct("SKU-100")!.Version);
        Assert.Equal("But chi", reloaded.FindProduct("SKU-200")!.Name);
    }

    [Fact]
    public void ApplyInventoryDelta_UpdatesQtyAndReturnsNullForMissingSku()
    {
        using var temp = new TempDirectory();
        var store = new LocalStore(temp.Path);
        store.ReplaceProducts(new[] { new Product("SKU-100", "But bi", 50, 1) });

        Product? sold = store.ApplyInventoryDelta("SKU-100", -5);
        Assert.NotNull(sold);
        Assert.Equal(45, sold!.Qty);
        Assert.Equal("SKU-100", sold.Sku);
        Assert.Equal("But bi", sold.Name);

        Product? imported = store.ApplyInventoryDelta("SKU-100", 20);
        Assert.NotNull(imported);
        Assert.Equal(65, imported!.Qty);

        Product? missing = store.ApplyInventoryDelta("SKU-404", -5);
        Assert.Null(missing);
        Assert.Single(store.GetProducts());
        Assert.Equal(65, new LocalStore(temp.Path).FindProduct("SKU-100")!.Qty);
        AssertNoTempFiles(temp.Path);
    }

    [Fact]
    public void ApplyRename_UpdatesNameAndReturnsNullForMissingSku()
    {
        using var temp = new TempDirectory();
        var store = new LocalStore(temp.Path);
        store.ReplaceProducts(new[] { new Product("SKU-100", "But bi", 50, 1) });

        Product? renamed = store.ApplyRename("SKU-100", "But bi xanh");
        Assert.NotNull(renamed);
        Assert.Equal("But bi xanh", renamed!.Name);
        Assert.Equal(50, renamed.Qty);
        Assert.Equal("SKU-100", renamed.Sku);

        Product? missing = store.ApplyRename("SKU-404", "Khong ton tai");
        Assert.Null(missing);
        Assert.Equal("But bi xanh", new LocalStore(temp.Path).FindProduct("SKU-100")!.Name);
        AssertNoTempFiles(temp.Path);
    }

    [Fact]
    public void Outbox_PersistsFifoOrderRemovesByIdAndReloads()
    {
        using var temp = new TempDirectory();
        var store = new LocalStore(temp.Path);
        OutboxItem item1 = TestData.NewOutboxItem("tx-1", ProtocolMessageTypes.TxInventory, "{\"delta\":-1}");
        OutboxItem item2 = TestData.NewOutboxItem("tx-2", ProtocolMessageTypes.TxInventory, "{\"delta\":-2}");
        OutboxItem item3 = TestData.NewOutboxItem("tx-3", ProtocolMessageTypes.UpdateName, "{\"new_name\":\"X\"}");

        store.EnqueueOutbox(item1);
        store.EnqueueOutbox(item2);
        store.EnqueueOutbox(item3);

        Assert.Equal(3, store.OutboxCount);
        Assert.Equal(new[] { item1, item2, item3 }, store.GetOutbox().ToArray());
        Assert.NotNull(store.PeekOutbox());
        Assert.Equal("tx-1", store.PeekOutbox()!.TxId);
        Assert.True(File.Exists(store.OutboxPath));
        Assert.Contains("tx-2", File.ReadAllText(store.OutboxPath));
        AssertNoTempFiles(temp.Path);

        var reloaded = new LocalStore(temp.Path);
        Assert.Equal(3, reloaded.OutboxCount);
        Assert.Equal(new[] { "tx-1", "tx-2", "tx-3" }, reloaded.GetOutbox().Select(i => i.TxId).ToArray());

        Assert.True(reloaded.RemoveOutbox("tx-2"));
        Assert.False(reloaded.RemoveOutbox("tx-2"));
        Assert.False(reloaded.RemoveOutbox("missing"));
        Assert.Equal(2, reloaded.OutboxCount);
        Assert.Equal(new[] { "tx-1", "tx-3" }, reloaded.GetOutbox().Select(i => i.TxId).ToArray());

        var afterRemove = new LocalStore(temp.Path);
        Assert.Equal(new[] { "tx-1", "tx-3" }, afterRemove.GetOutbox().Select(i => i.TxId).ToArray());
        Assert.True(afterRemove.RemoveOutbox("tx-1"));
        Assert.Equal("tx-3", afterRemove.PeekOutbox()!.TxId);
        AssertNoTempFiles(temp.Path);
    }

    [Fact]
    public void CorruptProductsJson_ThrowsInvalidDataException()
    {
        using var temp = new TempDirectory();
        File.WriteAllText(temp.Combine("products.json"), "{ bad json");

        Assert.Throws<InvalidDataException>(() => new LocalStore(temp.Path));
    }

    [Fact]
    public void CorruptOutboxJson_ThrowsInvalidDataException()
    {
        using var temp = new TempDirectory();
        File.WriteAllText(temp.Combine("outbox.json"), "not json at all");

        Assert.Throws<InvalidDataException>(() => new LocalStore(temp.Path));
    }

    [Fact]
    public void ConcurrentEnqueues_PersistAllItemsWithoutLoss()
    {
        using var temp = new TempDirectory();
        var store = new LocalStore(temp.Path);
        string[] txIds = Enumerable.Range(0, 50).Select(_ => Guid.NewGuid().ToString()).ToArray();
        var errors = new ConcurrentBag<Exception>();

        Parallel.For(0, txIds.Length, i =>
        {
            try
            {
                store.EnqueueOutbox(new OutboxItem(
                    txIds[i],
                    ProtocolMessageTypes.TxInventory,
                    "{\"delta\":-1}",
                    DateTimeOffset.UtcNow));
            }
            catch (Exception ex)
            {
                errors.Add(ex);
            }
        });

        Assert.Empty(errors);
        Assert.Equal(50, store.OutboxCount);
        var reloaded = new LocalStore(temp.Path);
        Assert.Equal(50, reloaded.OutboxCount);
        var persistedIds = reloaded.GetOutbox().Select(i => i.TxId).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(50, persistedIds.Count);
        Assert.Equal(txIds.OrderBy(id => id, StringComparer.Ordinal).ToArray(), persistedIds.OrderBy(id => id, StringComparer.Ordinal).ToArray());
        AssertNoTempFiles(temp.Path);
    }

    private static void AssertNoTempFiles(string directory)
    {
        Assert.DoesNotContain(
            Directory.GetFiles(directory),
            file => file.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase));
    }
}
