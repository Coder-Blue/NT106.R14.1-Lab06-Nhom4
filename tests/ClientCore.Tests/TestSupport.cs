using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using NT106.R14._1_Lab06_Nhom4.Client;
using Xunit;
using Xunit.Sdk;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace ClientCore.Tests;

public sealed class TempDirectory : IDisposable
{
    public string Path { get; }

    public TempDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "NT106-Lab06-Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Combine(params string[] parts)
    {
        string[] all = [Path, .. parts];
        return System.IO.Path.Combine(all);
    }

    public void Dispose()
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                if (Directory.Exists(Path))
                {
                    Directory.Delete(Path, recursive: true);
                }
                return;
            }
            catch (IOException)
            {
                Thread.Sleep(50);
            }
            catch (UnauthorizedAccessException)
            {
                Thread.Sleep(50);
            }
        }
    }
}

public static class TestWait
{
    public static async Task<T> AwaitAsync<T>(Task<T> task, TimeSpan timeout, string because)
    {
        try
        {
            return await task.WaitAsync(timeout).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            throw new XunitException($"Timed out after {timeout.TotalMilliseconds:F0} ms waiting for: {because}");
        }
    }

    public static async Task AwaitAsync(Task task, TimeSpan timeout, string because)
    {
        try
        {
            await task.WaitAsync(timeout).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            throw new XunitException($"Timed out after {timeout.TotalMilliseconds:F0} ms waiting for: {because}");
        }
    }

    public static async Task WaitUntilAsync(Func<bool> condition, TimeSpan timeout, string because)
    {
        DateTime deadline = DateTime.UtcNow + timeout;
        while (true)
        {
            if (condition())
            {
                return;
            }
            if (DateTime.UtcNow >= deadline)
            {
                throw new XunitException($"Timed out after {timeout.TotalMilliseconds:F0} ms waiting for: {because}");
            }
            await Task.Delay(20).ConfigureAwait(false);
        }
    }

    public static async Task<TcpEnvelope?> TryWaitForEnvelopeAsync(FakeSyncServer server, Func<TcpEnvelope, bool> predicate, TimeSpan timeout)
    {
        DateTime deadline = DateTime.UtcNow + timeout;
        while (true)
        {
            TimeSpan remaining = deadline - DateTime.UtcNow;
            if (remaining <= TimeSpan.Zero)
            {
                return null;
            }
            bool available;
            using (var cts = new CancellationTokenSource(remaining))
            {
                try
                {
                    available = await server.WaitForReceivedAsync(cts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return null;
                }
            }
            if (!available)
            {
                return null;
            }
            while (server.TryReadReceived(out TcpEnvelope? envelope) && envelope is not null)
            {
                if (predicate(envelope))
                {
                    return envelope;
                }
            }
        }
    }

    public static async Task<TcpEnvelope> WaitForEnvelopeAsync(FakeSyncServer server, Func<TcpEnvelope, bool> predicate, TimeSpan timeout, string because)
    {
        TcpEnvelope? envelope = await TryWaitForEnvelopeAsync(server, predicate, timeout).ConfigureAwait(false);
        if (envelope is null)
        {
            string seen = string.Join(", ", server.AllEnvelopes.Select(e => e.Type));
            string error = server.LastError is null ? string.Empty : $" Server error: {server.LastError.Message}";
            throw new XunitException($"Timed out after {timeout.TotalMilliseconds:F0} ms waiting for envelope: {because}. Seen: [{seen}].{error}");
        }
        return envelope;
    }

    public static async Task<string?> TryWaitForRawLineAsync(FakeSyncServer server, Func<string, bool> predicate, TimeSpan timeout)
    {
        DateTime deadline = DateTime.UtcNow + timeout;
        while (true)
        {
            TimeSpan remaining = deadline - DateTime.UtcNow;
            if (remaining <= TimeSpan.Zero)
            {
                return null;
            }
            bool available;
            using (var cts = new CancellationTokenSource(remaining))
            {
                try
                {
                    available = await server.WaitForRawLineAsync(cts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return null;
                }
            }
            if (!available)
            {
                return null;
            }
            while (server.TryReadRawLine(out string? line) && line is not null)
            {
                if (predicate(line))
                {
                    return line;
                }
            }
        }
    }

    public static async Task<string> WaitForRawLineAsync(FakeSyncServer server, Func<string, bool> predicate, TimeSpan timeout, string because)
    {
        string? line = await TryWaitForRawLineAsync(server, predicate, timeout).ConfigureAwait(false);
        if (line is null)
        {
            string seen = string.Join(" | ", server.AllRawLines);
            throw new XunitException($"Timed out after {timeout.TotalMilliseconds:F0} ms waiting for raw line: {because}. Seen: [{seen}]");
        }
        return line;
    }
}

public static class TestData
{
    public static TaskCompletionSource<T> CreateTcs<T>() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    public static ClientConfig ConfigFor(int port, string branchId = "BRANCH_A", string? serverIp = null)
    {
        return new ClientConfig
        {
            ServerIp = serverIp ?? IPAddress.Loopback.ToString(),
            ServerPort = port,
            BranchId = branchId,
        };
    }

    public static int GetUnusedLoopbackPort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    public static JsonElement ParseJson(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    public static TcpEnvelope Envelope(string type, string payloadJson = "{}")
    {
        return new TcpEnvelope(type, ParseJson(payloadJson));
    }

    public static string ProductJson(Product product)
    {
        return JsonSerializer.Serialize(new
        {
            sku = product.Sku,
            name = product.Name,
            qty = product.Qty,
            version = product.Version,
        });
    }

    public static IReadOnlyList<Product> CopyProducts(IEnumerable<Product> products)
    {
        return products.ToArray();
    }

    public static OutboxItem NewOutboxItem(string? txId = null, string type = "TX_INVENTORY", string payloadJson = "{\"delta\":-1}")
    {
        return new OutboxItem(txId ?? Guid.NewGuid().ToString(), type, payloadJson, DateTimeOffset.UtcNow);
    }
}
