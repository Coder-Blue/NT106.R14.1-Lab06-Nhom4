using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NT106.R14._1_Lab06_Nhom4.Client;

public static class ProtocolMessageTypes
{
    public const string Ping = "PING";
    public const string Pong = "PONG";
    public const string SyncAllReq = "SYNC_ALL_REQ";
    public const string SyncAllRes = "SYNC_ALL_RES";
    public const string TxInventory = "TX_INVENTORY";
    public const string UpdateName = "UPDATE_NAME";
    public const string Ack = "ACK";
    public const string ConflictName = "CONFLICT_NAME";
    public const string BroadcastUpdate = "BROADCAST_UPDATE";
}

internal static class JsonDefaults
{
    public static readonly JsonSerializerOptions Wire = CreateOptions(writeIndented: false);
    public static readonly JsonSerializerOptions File = CreateOptions(writeIndented: true);

    public static JsonElement EmptyPayload() =>
        JsonSerializer.SerializeToElement(new Dictionary<string, object>(), Wire);

    private static JsonSerializerOptions CreateOptions(bool writeIndented) =>
        new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            WriteIndented = writeIndented,
        };
}

public sealed class ClientConfig
{
    public string ServerIp { get; set; } = string.Empty;

    public int ServerPort { get; set; } = 9000;

    public string BranchId { get; set; } = string.Empty;

    public static string DefaultPath =>
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json");

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(ServerIp))
        {
            throw new ArgumentException("ServerIp is required.", nameof(ServerIp));
        }

        if (ServerPort is < 1 or > 65535)
        {
            throw new ArgumentException("ServerPort must be between 1 and 65535.", nameof(ServerPort));
        }

        if (string.IsNullOrWhiteSpace(BranchId))
        {
            throw new ArgumentException("BranchId is required.", nameof(BranchId));
        }
    }

    public static ClientConfig Load(string? configPath = null)
    {
        string path = configPath ?? DefaultPath;
        if (!File.Exists(path))
        {
            return new ClientConfig();
        }

        string json = File.ReadAllText(path);
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new InvalidDataException($"Config file '{path}' is empty.");
        }

        try
        {
            return JsonSerializer.Deserialize<ClientConfig>(json, JsonDefaults.File) ?? new ClientConfig();
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"Config file '{path}' is not valid JSON.", ex);
        }
    }

    public void Save(string? configPath = null)
    {
        string path = configPath ?? DefaultPath;
        JsonFileStore.WriteAtomic(path, this, JsonDefaults.File);
    }
}

public sealed record Product(string Sku, string Name, int Qty, int Version);

public sealed record OutboxItem(string TxId, string Type, string PayloadJson, DateTimeOffset CreatedAt);

public sealed record TcpEnvelope(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("payload")] JsonElement Payload);

public sealed record NameConflict(
    string TxId,
    string Sku,
    string LocalName,
    string ServerName,
    int ServerVersion);

public sealed record InventoryDeltaPayload(
    [property: JsonPropertyName("tx_id")] string TxId,
    [property: JsonPropertyName("branch_id")] string BranchId,
    [property: JsonPropertyName("sku")] string Sku,
    [property: JsonPropertyName("delta")] int Delta,
    [property: JsonPropertyName("timestamp")] long Timestamp);

public sealed record UpdateNamePayload(
    [property: JsonPropertyName("tx_id")] string TxId,
    [property: JsonPropertyName("branch_id")] string BranchId,
    [property: JsonPropertyName("sku")] string Sku,
    [property: JsonPropertyName("new_name")] string NewName,
    [property: JsonPropertyName("base_version")] int BaseVersion,
    [property: JsonPropertyName("timestamp")] long Timestamp);

public sealed record SyncAllResPayload(
    [property: JsonPropertyName("products")] List<Product> Products);

public sealed record BroadcastUpdatePayload(
    [property: JsonPropertyName("sku")] string Sku,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("qty")] int Qty,
    [property: JsonPropertyName("version")] int Version);

public sealed record AckPayload(
    [property: JsonPropertyName("tx_id")] string TxId,
    [property: JsonPropertyName("status")] string Status);

public sealed record ConflictNamePayload(
    [property: JsonPropertyName("tx_id")] string TxId,
    [property: JsonPropertyName("sku")] string Sku,
    [property: JsonPropertyName("local_name")] string LocalName,
    [property: JsonPropertyName("server_name")] string ServerName,
    [property: JsonPropertyName("server_version")] int ServerVersion);
