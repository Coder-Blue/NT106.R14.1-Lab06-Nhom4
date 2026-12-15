using NT106.R14._1_Lab06_Nhom4.Models;
using NT106.R14._1_Lab06_Nhom4.Services;
using Xunit;

namespace NT106.R14._1_Lab06_Nhom4.Tests;

public sealed class ClientConfigStoreTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"lab06-config-{Guid.NewGuid():N}");

    public ClientConfigStoreTests()
    {
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public void Load_WhenFileMissing_ReturnsNullWithoutHardcodingLocalhost()
    {
        var store = new ClientConfigStore(Path.Combine(_tempDir, "missing.json"));

        ConnectionConfig? loaded = store.Load();

        Assert.Null(loaded);
    }

    [Fact]
    public void SaveThenLoad_RoundTripsLanConfig()
    {
        string path = Path.Combine(_tempDir, "config.json");
        var store = new ClientConfigStore(path);
        var expected = new ConnectionConfig("192.168.1.100", 9000, "BRANCH_A");

        store.Save(expected);
        ConnectionConfig? actual = store.Load();

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Load_WhenJsonIsCorrupt_ReturnsNullSafely()
    {
        string path = Path.Combine(_tempDir, "broken.json");
        File.WriteAllText(path, "{ not valid json");
        var store = new ClientConfigStore(path);

        ConnectionConfig? loaded = store.Load();

        Assert.Null(loaded);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
