using System.Text.Json;
using NT106.R14._1_Lab06_Nhom4.Client;
using Xunit;

namespace ClientCore.Tests;

public sealed class ConfigAndModelsTests
{
    [Fact]
    public void Defaults_UsePort9000_AndNeverLoopback()
    {
        ClientConfig config = new();
        Assert.Equal(9000, config.ServerPort);
        Assert.DoesNotContain("127.0.0.1", config.ServerIp);
        Assert.DoesNotContain("localhost", config.ServerIp, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Validate_RejectsMissingServerPortOrBranch()
    {
        Assert.Throws<ArgumentException>(() => new ClientConfig { ServerIp = "", BranchId = "BRANCH_A" }.Validate());
        Assert.Throws<ArgumentException>(() => new ClientConfig { ServerIp = "192.168.1.10", ServerPort = 0, BranchId = "BRANCH_A" }.Validate());
        Assert.Throws<ArgumentException>(() => new ClientConfig { ServerIp = "192.168.1.10", ServerPort = 70000, BranchId = "BRANCH_A" }.Validate());
        Assert.Throws<ArgumentException>(() => new ClientConfig { ServerIp = "192.168.1.10", BranchId = " " }.Validate());
    }

    [Fact]
    public void Config_SaveAndLoad_RoundTripsInConfigFile()
    {
        using TempDirectory temp = TestUtil.NewTempDirectory();
        string path = Path.Combine(temp.Path, "config.json");
        ClientConfig saved = new() { ServerIp = "192.168.1.100", ServerPort = 9001, BranchId = "BRANCH_B" };
        saved.Save(path);

        ClientConfig loaded = ClientConfig.Load(path);
        Assert.Equal("192.168.1.100", loaded.ServerIp);
        Assert.Equal(9001, loaded.ServerPort);
        Assert.Equal("BRANCH_B", loaded.BranchId);
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public void Config_LoadMissingFile_ReturnsDefaults_AndCorruptThrows()
    {
        using TempDirectory temp = TestUtil.NewTempDirectory();
        string missing = Path.Combine(temp.Path, "missing.json");
        ClientConfig config = ClientConfig.Load(missing);
        Assert.Equal(9000, config.ServerPort);

        string corrupt = Path.Combine(temp.Path, "config.json");
        File.WriteAllText(corrupt, "{not-json");
        Assert.Throws<InvalidDataException>(() => ClientConfig.Load(corrupt));
    }

    [Fact]
    public void TcpEnvelope_SerializesTypeAndPayloadWireNames()
    {
        TcpEnvelope envelope = new("TX_INVENTORY", TestUtil.Json("""{"tx_id":"abc","delta":-5}"""));
        string json = JsonSerializer.Serialize(envelope, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        });
        using JsonDocument document = JsonDocument.Parse(json);
        Assert.Equal("TX_INVENTORY", document.RootElement.GetProperty("type").GetString());
        Assert.Equal("abc", document.RootElement.GetProperty("payload").GetProperty("tx_id").GetString());
        Assert.Equal(-5, document.RootElement.GetProperty("payload").GetProperty("delta").GetInt32());
        Assert.DoesNotContain('\n', json);
    }
}
