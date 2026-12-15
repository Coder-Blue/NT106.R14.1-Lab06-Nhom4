using System.Text.Json;
using System.Text.Json.Serialization;
using NT106.R14._1_Lab06_Nhom4.Models;

namespace NT106.R14._1_Lab06_Nhom4.Services;

public sealed class ClientConfigStore(string filePath)
{
    public const int DefaultPort = 9000;

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public ClientConfigStore()
        : this(Path.Combine(AppContext.BaseDirectory, "config.json"))
    {
    }

    public string FilePath { get; } = filePath;

    public ConnectionConfig? Load()
    {
        if (!File.Exists(FilePath))
        {
            return null;
        }

        try
        {
            string json = File.ReadAllText(FilePath);
            StoredConnectionConfig? dto = JsonSerializer.Deserialize<StoredConnectionConfig>(json, SerializerOptions);
            if (dto is null ||
                string.IsNullOrWhiteSpace(dto.ServerIp) ||
                dto.Port is < 1 or > 65535 ||
                string.IsNullOrWhiteSpace(dto.BranchId))
            {
                return null;
            }

            return new ConnectionConfig(dto.ServerIp.Trim(), dto.Port, dto.BranchId.Trim());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    public void Save(ConnectionConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        string? directory = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var dto = new StoredConnectionConfig
        {
            ServerIp = config.ServerIp.Trim(),
            Port = config.Port,
            BranchId = config.BranchId.Trim()
        };

        string json = JsonSerializer.Serialize(dto, SerializerOptions);
        File.WriteAllText(FilePath, json);
    }

    private sealed class StoredConnectionConfig
    {
        [JsonPropertyName("server_ip")]
        public string? ServerIp { get; set; }

        [JsonPropertyName("port")]
        public int Port { get; set; }

        [JsonPropertyName("branch_id")]
        public string? BranchId { get; set; }
    }
}
