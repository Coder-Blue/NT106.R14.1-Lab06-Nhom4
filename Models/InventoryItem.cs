namespace NT106.R14._1_Lab06_Nhom4.Models;

public sealed record InventoryItem(
    string Sku,
    string Name,
    int Quantity,
    int Version,
    DateTimeOffset LastUpdated);
