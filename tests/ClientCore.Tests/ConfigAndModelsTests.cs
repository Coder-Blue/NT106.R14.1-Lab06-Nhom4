using System.Text.Json;
using NT106.R14._1_Lab06_Nhom4.Client;
using Xunit;

namespace ClientCore.Tests;

public sealed class ConfigAndModelsTests
{
    [Fact]
    public void ProtocolMessageTypes_ExposeGoalWireValues()
    {
        Assert.Equal("PING", ProtocolMessageTypes.Ping);
        Assert.Equal("PONG", ProtocolMessageTypes.Pong);
        Assert.Equal("SYNC_ALL_REQ", ProtocolMessageTypes.SyncAllReq);
        Assert.Equal("SYNC_ALL_RES", ProtocolMessageTypes.SyncAllRes);
        Assert.Equal("TX_INVENTORY", ProtocolMessageTypes.TxInventory);
        Assert.Equal("UPDATE_NAME", ProtocolMessageTypes.UpdateName);
        Assert.Equal("ACK", ProtocolMessageTypes.Ack);
        Assert.Equal("CONFLICT_NAME", ProtocolMessageTypes.ConflictName);
        Assert.Equal("BROADCAST_UPDATE", ProtocolMessageTypes.BroadcastUpdate);
    }

    [Fact]
    public void ClientConfig_Defaults_UsePort9000AndNonLoopbackServer()
    {
        var config = new ClientConfig();
        Assert.Equal(9000, config.ServerPort);
        Assert.NotNull(config.ServerIp);
        Assert.False(config.ServerIp.Contains("127.0.0.1", StringComparison.OrdinalIgnoreCase));
        Assert.False(config.ServerIp.Contains("localhost", StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(config.BranchId);
    }

    [Fact]
    public void ClientConfig_Validate_AcceptsValidConfigAndPortBoundaries()
    {
        foreach (int port in new[] { 1, 9000, 65535 })
        {
            var config = new ClientConfig { ServerIp = "192.168.1.100", ServerPort = port, BranchId = "BRANCH_A" };
            config.Validate();
        }
    }

    [Theory]
    [InlineData("", 9000, "BRANCH_A")]
    [InlineData("   ", 9000, "BRANCH_A")]
    [InlineData("192.168.1.100", 0, "BRANCH_A")]
    [InlineData("192.168.1.100", -1, "BRANCH_A")]
    [InlineData("192.168.1.100", 65536, "BRANCH_A")]
    [InlineData("192.168.1.100", 9000, "")]
    [InlineData("192.168.1.100", 9000, "   ")]
    public void ClientConfig_Validate_RejectsInvalidValues(string serverIp, int port, string branchId)
    {
        var config = new ClientConfig { ServerIp = serverIp, ServerPort = port, BranchId = branchId };
        Assert.Throws<ArgumentException>(() => config.Validate());
    }

    [Fact]
    public void ClientConfig_SaveAndLoad_RoundTripsValuesCreatesDirectoriesAndLeavesNoTempFiles()
    {
        using var temp = new TempDirectory();
        string configPath = temp.Combine("nested", "dir", "config.json");
        var original = new ClientConfig
        {
            ServerIp = "192.168.1.100",
            ServerPort = 9123,
            BranchId = "BRANCH_B",
        };

        original.Save(configPath);

        Assert.True(File.Exists(configPath));
        string[] tempFiles = Directory.GetFiles(Path.GetDirectoryName(configPath)!, "*.tmp");
        Assert.Empty(tempFiles);
        var loaded = ClientConfig.Load(configPath);
        Assert.Equal("192.168.1.100", loaded.ServerIp);
        Assert.Equal(9123, loaded.ServerPort);
        Assert.Equal("BRANCH_B", loaded.BranchId);
    }

    [Fact]
    public void ClientConfig_Load_WhenMissing_ReturnsDefaultConfig()
    {
        using var temp = new TempDirectory();
        string configPath = temp.Combine("missing.json");

        var loaded = ClientConfig.Load(configPath);

        Assert.Equal(9000, loaded.ServerPort);
        Assert.NotNull(loaded.ServerIp);
        Assert.False(loaded.ServerIp.Contains("127.0.0.1", StringComparison.OrdinalIgnoreCase));
        Assert.False(loaded.ServerIp.Contains("localhost", StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(loaded.BranchId);
        Assert.False(File.Exists(configPath));
    }

    [Fact]
    public void ClientConfig_Load_WhenCorruptJson_ThrowsInvalidDataException()
    {
        using var temp = new TempDirectory();
        string configPath = temp.Combine("config.json");
        File.WriteAllText(configPath, "{ not valid json");

        Assert.Throws<InvalidDataException>(() => ClientConfig.Load(configPath));
    }

    [Fact]
    public void TcpEnvelope_SerializesAsSingleLineEnvelopeWithLowercaseTypeAndPayload()
    {
        JsonElement payload = TestData.ParseJson("{\"tx_id\":\"abc\",\"status\":\"OK\"}");
        var envelope = new TcpEnvelope(ProtocolMessageTypes.Ack, payload);

        string json = JsonSerializer.Serialize(envelope);

        Assert.DoesNotContain("\n", json);
        Assert.DoesNotContain("\r", json);
        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        Assert.Equal("ACK", root.GetProperty("type").GetString());
        Assert.Equal("abc", root.GetProperty("payload").GetProperty("tx_id").GetString());
        Assert.Equal("OK", root.GetProperty("payload").GetProperty("status").GetString());
        Assert.Equal(2, root.EnumerateObject().Count());
        Assert.False(root.TryGetProperty("Type", out _));
        Assert.False(root.TryGetProperty("Payload", out _));
        Assert.Equal(ProtocolMessageTypes.Ack, envelope.Type);
        Assert.Equal("abc", envelope.Payload.GetProperty("tx_id").GetString());
    }

    [Fact]
    public void Records_ExposeDocumentedProperties()
    {
        var product = new Product("SKU-100", "But bi", 50, 1);
        Assert.Equal("SKU-100", product.Sku);
        Assert.Equal("But bi", product.Name);
        Assert.Equal(50, product.Qty);
        Assert.Equal(1, product.Version);
        Assert.Equal(new Product("SKU-100", "But bi", 50, 1), product);

        DateTimeOffset createdAt = DateTimeOffset.UtcNow;
        var item = new OutboxItem("tx-1", ProtocolMessageTypes.TxInventory, "{\"delta\":-5}", createdAt);
        Assert.Equal("tx-1", item.TxId);
        Assert.Equal(ProtocolMessageTypes.TxInventory, item.Type);
        Assert.Equal("{\"delta\":-5}", item.PayloadJson);
        Assert.Equal(createdAt, item.CreatedAt);

        var conflict = new NameConflict("tx-2", "SKU-100", "But bi xanh", "But bi xanh Thien Long", 2);
        Assert.Equal("tx-2", conflict.TxId);
        Assert.Equal("SKU-100", conflict.Sku);
        Assert.Equal("But bi xanh", conflict.LocalName);
        Assert.Equal("But bi xanh Thien Long", conflict.ServerName);
        Assert.Equal(2, conflict.ServerVersion);
    }
}
