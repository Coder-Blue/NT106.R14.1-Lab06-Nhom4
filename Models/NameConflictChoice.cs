namespace NT106.R14._1_Lab06_Nhom4.Models;

public enum NameConflictChoice
{
    KeepLocal,
    UseServer
}

public sealed record NameConflictResolution(
    string TxId,
    string Sku,
    NameConflictChoice Choice,
    string ResolvedName,
    int ServerVersion);
