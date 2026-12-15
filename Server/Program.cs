using System.Net;
using System.Net.Sockets;
using Lab06.Server;
using Lab06.Server.Data;
using Lab06.Server.Inventory;
using Lab06.Server.Network;

// Usage: dotnet run --project Server -- [port] [databasePath]
var port = args.Length > 0 && int.TryParse(args[0], out var parsedPort) ? parsedPort : 9000;
var databasePath = Path.GetFullPath(args.Length > 1 ? args[1] : "inventory.db");
var idleTimeout = TimeSpan.FromSeconds(10);

var repository = new InventoryRepository(databasePath);
repository.Initialize();
ServerLog.Info($"Database: {databasePath}");

var hub = new ConnectionHub();
using var inventory = new InventoryService(repository, hub);
var router = new MessageRouter(inventory);
var server = new TcpServer(port, hub, router, idleTimeout);

foreach (var address in Dns.GetHostAddresses(Dns.GetHostName()))
{
    if (address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(address))
    {
        ServerLog.Info($"LAN address for clients: {address}:{port}");
    }
}

using var shutdown = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    shutdown.Cancel();
};

await server.RunAsync(shutdown.Token);
ServerLog.Info("Server stopped");
