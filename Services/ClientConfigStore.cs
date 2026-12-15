using NT106.R14._1_Lab06_Nhom4.Client;
using NT106.R14._1_Lab06_Nhom4.Models;

namespace NT106.R14._1_Lab06_Nhom4.Services;

public sealed class ClientConfigStore(string filePath)
{
    public const int DefaultPort = 9000;

    public ClientConfigStore()
        : this(ClientConfig.DefaultPath)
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
            ClientConfig config = ClientConfig.Load(FilePath);
            if (string.IsNullOrWhiteSpace(config.ServerIp) ||
                config.ServerPort is < 1 or > 65535 ||
                string.IsNullOrWhiteSpace(config.BranchId))
            {
                return null;
            }

            return new ConnectionConfig(config.ServerIp.Trim(), config.ServerPort, config.BranchId.Trim());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return null;
        }
    }

    public void Save(ConnectionConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        ClientConfig saved = new()
        {
            ServerIp = config.ServerIp.Trim(),
            ServerPort = config.Port,
            BranchId = config.BranchId.Trim(),
        };
        saved.Save(FilePath);
    }
}
