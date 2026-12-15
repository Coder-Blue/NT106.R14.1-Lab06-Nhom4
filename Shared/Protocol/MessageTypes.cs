namespace Lab06.Shared.Protocol;

public static class MessageTypes
{
    public const string PING = "PING";
    public const string PONG = "PONG";
    public const string SYNC_ALL_REQ = "SYNC_ALL_REQ";
    public const string SYNC_ALL_RES = "SYNC_ALL_RES";
    public const string TX_INVENTORY = "TX_INVENTORY";
    public const string UPDATE_NAME = "UPDATE_NAME";
    public const string ACK = "ACK";
    public const string CONFLICT_NAME = "CONFLICT_NAME";
    public const string BROADCAST_UPDATE = "BROADCAST_UPDATE";
}

public static class AckStatus
{
    // OK: applied now. DUPLICATE: tx_id was applied earlier, nothing changed.
    // REJECTED: invalid operation, will never apply; the client must drop it from the outbox.
    public const string OK = "OK";
    public const string DUPLICATE = "DUPLICATE";
    public const string REJECTED = "REJECTED";
}
