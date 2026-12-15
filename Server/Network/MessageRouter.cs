using System.Text.Json;
using Lab06.Server.Inventory;
using Lab06.Shared.Protocol;

namespace Lab06.Server.Network;

public sealed class MessageRouter(InventoryService inventory)
{
    public async Task DispatchAsync(ClientConnection client, Envelope envelope, CancellationToken cancellationToken)
    {
        try
        {
            switch (envelope.Type)
            {
                case MessageTypes.PING:
                    client.Enqueue(MessageTypes.PONG, new EmptyPayload());
                    break;
                case MessageTypes.SYNC_ALL_REQ:
                    await inventory.SendSnapshotAsync(client, cancellationToken);
                    break;
                case MessageTypes.TX_INVENTORY:
                    await inventory.HandleInventoryAsync(
                        client, WireCodec.ReadPayload<TxInventoryPayload>(envelope), cancellationToken);
                    break;
                case MessageTypes.UPDATE_NAME:
                    await inventory.HandleRenameAsync(
                        client, WireCodec.ReadPayload<UpdateNamePayload>(envelope), cancellationToken);
                    break;
                default:
                    ServerLog.Warn($"{client.Name}: unknown type {envelope.Type} ignored");
                    break;
            }
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or InvalidOperationException)
        {
            ServerLog.Warn($"{client.Name}: bad {envelope.Type} payload ignored: {ex.Message}");
        }
    }
}
