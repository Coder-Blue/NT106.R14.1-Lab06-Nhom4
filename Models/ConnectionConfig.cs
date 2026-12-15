namespace NT106.R14._1_Lab06_Nhom4.Models;

public sealed record ConnectionConfig(string ServerIp, int Port, string BranchId);

public sealed record ConnectResult(bool IsSuccess, bool IsOnline, string? ErrorMessage = null)
{
    public static ConnectResult ConnectedOnline() => new(true, true);

    public static ConnectResult StartedOffline(string reason) => new(true, false, reason);

    public static ConnectResult Failed(string errorMessage) => new(false, false, errorMessage);
}
