using System.Text.Json;

namespace NT106.R14._1_Lab06_Nhom4.Client;

internal static class JsonFileStore
{
    public static void WriteAtomic<T>(string path, T value, JsonSerializerOptions options)
    {
        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string tempPath = path + ".tmp";
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(value, options);
        using (FileStream stream = new(
            tempPath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 4096,
            FileOptions.WriteThrough))
        {
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush(flushToDisk: true);
        }

        File.Move(tempPath, path, overwrite: true);
    }

    public static List<T> ReadList<T>(string path, JsonSerializerOptions options)
    {
        if (!File.Exists(path))
        {
            return [];
        }

        string json = File.ReadAllText(path);
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new InvalidDataException($"File '{path}' is empty.");
        }

        try
        {
            return JsonSerializer.Deserialize<List<T>>(json, options) ?? [];
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"File '{path}' is not valid JSON.", ex);
        }
    }
}

public sealed class LocalStore
{
    private readonly object _gate = new();
    private readonly List<Product> _products;
    private readonly List<OutboxItem> _outbox;

    public LocalStore(string? dataDirectory = null)
    {
        DataDirectory = dataDirectory ?? AppDomain.CurrentDomain.BaseDirectory;
        Directory.CreateDirectory(DataDirectory);
        ProductsPath = Path.Combine(DataDirectory, "products.json");
        OutboxPath = Path.Combine(DataDirectory, "outbox.json");
        _products = JsonFileStore.ReadList<Product>(ProductsPath, JsonDefaults.File);
        _outbox = JsonFileStore.ReadList<OutboxItem>(OutboxPath, JsonDefaults.File);
    }

    public string DataDirectory { get; }

    public string ProductsPath { get; }

    public string OutboxPath { get; }

    public int OutboxCount
    {
        get
        {
            lock (_gate)
            {
                return _outbox.Count;
            }
        }
    }

    public IReadOnlyList<Product> GetProducts()
    {
        lock (_gate)
        {
            return [.. _products];
        }
    }

    public Product? FindProduct(string sku)
    {
        lock (_gate)
        {
            return _products.FirstOrDefault(
                product => string.Equals(product.Sku, sku, StringComparison.Ordinal));
        }
    }

    public void ReplaceProducts(IEnumerable<Product> products)
    {
        ArgumentNullException.ThrowIfNull(products);
        lock (_gate)
        {
            _products.Clear();
            _products.AddRange(products);
            PersistProducts();
        }
    }

    public void UpsertProduct(Product product)
    {
        ArgumentNullException.ThrowIfNull(product);
        lock (_gate)
        {
            int index = _products.FindIndex(
                existing => string.Equals(existing.Sku, product.Sku, StringComparison.Ordinal));
            if (index >= 0)
            {
                _products[index] = product;
            }
            else
            {
                _products.Add(product);
            }

            PersistProducts();
        }
    }

    public Product? ApplyInventoryDelta(string sku, int delta)
    {
        lock (_gate)
        {
            int index = _products.FindIndex(
                product => string.Equals(product.Sku, sku, StringComparison.Ordinal));
            if (index < 0)
            {
                return null;
            }

            Product updated = _products[index] with { Qty = _products[index].Qty + delta };
            _products[index] = updated;
            PersistProducts();
            return updated;
        }
    }

    public Product? ApplyRename(string sku, string newName)
    {
        lock (_gate)
        {
            int index = _products.FindIndex(
                product => string.Equals(product.Sku, sku, StringComparison.Ordinal));
            if (index < 0)
            {
                return null;
            }

            Product updated = _products[index] with { Name = newName };
            _products[index] = updated;
            PersistProducts();
            return updated;
        }
    }

    public IReadOnlyList<OutboxItem> GetOutbox()
    {
        lock (_gate)
        {
            return [.. _outbox];
        }
    }

    public OutboxItem? PeekOutbox()
    {
        lock (_gate)
        {
            return _outbox.Count > 0 ? _outbox[0] : null;
        }
    }

    public void EnqueueOutbox(OutboxItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        lock (_gate)
        {
            bool exists = _outbox.Any(
                existing => string.Equals(existing.TxId, item.TxId, StringComparison.OrdinalIgnoreCase));
            if (exists)
            {
                throw new InvalidOperationException($"Outbox item '{item.TxId}' already exists.");
            }

            _outbox.Add(item);
            PersistOutbox();
        }
    }

    public bool RemoveOutbox(string txId)
    {
        lock (_gate)
        {
            int index = _outbox.FindIndex(
                item => string.Equals(item.TxId, txId, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
            {
                return false;
            }

            _outbox.RemoveAt(index);
            PersistOutbox();
            return true;
        }
    }

    private void PersistProducts() => JsonFileStore.WriteAtomic(ProductsPath, _products, JsonDefaults.File);

    private void PersistOutbox() => JsonFileStore.WriteAtomic(OutboxPath, _outbox, JsonDefaults.File);
}
