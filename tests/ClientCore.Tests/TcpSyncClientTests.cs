using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using NT106.R14._1_Lab06_Nhom4.Client;
using Xunit;

namespace ClientCore.Tests;

public sealed class TcpSyncClientTests
{
    [Fact]
    public async Task Start_Connects_SendsExactPingFraming_AndExchangesEnvelopes()
    {
        await using var server = new FakeSyncServer();
        await using var client = new TcpSyncClient();
        var onlineTcs = TestData.CreateTcs<bool>();
        var statuses = new ConcurrentBag<bool>();
        var broadcastTcs = TestData.CreateTcs<TcpEnvelope>();
        var clientLogs = new ConcurrentBag<string>();

        client.OnConnectionStatusChanged += isOnline =>
        {
            statuses.Add(isOnline);
            if (isOnline)
            {
                onlineTcs.TrySetResult(true);
            }
        };
        client.OnMessageReceived += envelope =>
        {
            if (envelope.Type == ProtocolMessageTypes.BroadcastUpdate)
            {
                broadcastTcs.TrySetResult(envelope);
            }
        };
        client.OnLog += message => clientLogs.Add(message);

        client.Start(TestData.ConfigFor(server.Port));

        await TestWait.AwaitAsync(onlineTcs.Task, TimeSpan.FromSeconds(5), "client connects and raises online");
        Assert.True(client.IsRunning);
        Assert.True(client.IsConnected);
        Assert.Contains(true, statuses);

        string firstLine = await TestWait.WaitForRawLineAsync(server, _ => true, TimeSpan.FromSeconds(5), "first heartbeat PING frame");
        Assert.Equal("{\"type\":\"PING\",\"payload\":{}}", firstLine);
        Assert.Equal(-1, firstLine.IndexOf('\r'));
        Assert.Equal(-1, firstLine.IndexOf('\uFEFF'));

        string txPayload = JsonSerializer.Serialize(new
        {
            tx_id = "11111111-1111-1111-1111-111111111111",
            branch_id = "BRANCH_A",
            sku = "SKU-100",
            delta = -5,
            timestamp = 1734240000,
        });
        var outgoing = new TcpEnvelope(ProtocolMessageTypes.TxInventory, TestData.ParseJson(txPayload));
        bool sent = await client.SendAsync(outgoing);
        Assert.True(sent);

        TcpEnvelope txEnvelope = await TestWait.WaitForEnvelopeAsync(
            server,
            e => e.Type == ProtocolMessageTypes.TxInventory,
            TimeSpan.FromSeconds(5),
            "TX_INVENTORY reaches server");
        Assert.Equal("SKU-100", txEnvelope.Payload.GetProperty("sku").GetString());
        Assert.Equal(-5, txEnvelope.Payload.GetProperty("delta").GetInt32());
        string rawTxLine = server.AllRawLines.First(line => line.Contains("TX_INVENTORY", StringComparison.Ordinal));
        Assert.Equal(-1, rawTxLine.IndexOf('\r'));
        Assert.Equal(-1, rawTxLine.IndexOf('\n'));
        Assert.Equal(-1, rawTxLine.IndexOf('\uFEFF'));

        ClientConnection connection = server.ActiveConnection!;
        Assert.NotNull(connection);
        await connection.SendAsync(
            ProtocolMessageTypes.BroadcastUpdate,
            "{\"sku\":\"SKU-100\",\"name\":\"But bi\",\"qty\":45,\"version\":2}");

        TcpEnvelope received = await TestWait.AwaitAsync(broadcastTcs.Task, TimeSpan.FromSeconds(5), "client raises OnMessageReceived");
        Assert.Equal(ProtocolMessageTypes.BroadcastUpdate, received.Type);
        Assert.Equal("SKU-100", received.Payload.GetProperty("sku").GetString());
        Assert.Equal(45, received.Payload.GetProperty("qty").GetInt32());

        string secondPing = await TestWait.WaitForRawLineAsync(
            server,
            line => line == "{\"type\":\"PING\",\"payload\":{}}",
            TimeSpan.FromSeconds(4),
            "repeated PING heartbeat");
        Assert.Equal("{\"type\":\"PING\",\"payload\":{}}", secondPing);
    }

    [Fact]
    public async Task Heartbeat_WhenServerStopsResponding_RaisesOfflineWithinFiveSeconds()
    {
        await using var server = new FakeSyncServer();
        await using var client = new TcpSyncClient();
        var onlineTcs = TestData.CreateTcs<bool>();
        var offlineTcs = TestData.CreateTcs<bool>();
        Stopwatch? offlineStopwatch = null;
        TimeSpan? offlineElapsed = null;

        client.OnConnectionStatusChanged += isOnline =>
        {
            if (isOnline)
            {
                onlineTcs.TrySetResult(true);
            }
            else
            {
                offlineElapsed = offlineStopwatch?.Elapsed;
                offlineTcs.TrySetResult(true);
            }
        };

        client.Start(TestData.ConfigFor(server.Port));
        await TestWait.AwaitAsync(onlineTcs.Task, TimeSpan.FromSeconds(5), "initial online");
        await TestWait.WaitForRawLineAsync(
            server,
            line => line.Contains("\"PING\"", StringComparison.Ordinal),
            TimeSpan.FromSeconds(5),
            "first PING before cutting PONG replies");
        await Task.Delay(50);

        server.AutoPong = false;
        offlineStopwatch = Stopwatch.StartNew();

        await TestWait.AwaitAsync(
            offlineTcs.Task,
            TimeSpan.FromSeconds(5),
            "offline event within 5 seconds after server stops replying to PING");
        Assert.NotNull(offlineElapsed);
        Assert.True(
            offlineElapsed!.Value < TimeSpan.FromSeconds(5),
            $"Offline detection took {offlineElapsed.Value.TotalMilliseconds:F0} ms (expected strictly < 5000 ms).");
        Assert.False(client.IsConnected);
    }

    [Fact]
    public async Task Reconnect_AfterServerDropsConnection_ComesOnlineAutomatically()
    {
        await using var server = new FakeSyncServer();
        await using var client = new TcpSyncClient();
        var secondOnlineTcs = TestData.CreateTcs<bool>();
        var offlineTcs = TestData.CreateTcs<bool>();
        int onlineCount = 0;

        client.OnConnectionStatusChanged += isOnline =>
        {
            if (isOnline)
            {
                if (Interlocked.Increment(ref onlineCount) >= 2)
                {
                    secondOnlineTcs.TrySetResult(true);
                }
            }
            else
            {
                offlineTcs.TrySetResult(true);
            }
        };

        client.Start(TestData.ConfigFor(server.Port));
        await TestWait.WaitUntilAsync(
            () => client.IsConnected && onlineCount >= 1 && server.AcceptedConnections >= 1,
            TimeSpan.FromSeconds(5),
            "initial connection");

        server.DropActiveConnections();
        await TestWait.AwaitAsync(offlineTcs.Task, TimeSpan.FromSeconds(5), "offline event after server drops connection");

        var reconnectWatch = Stopwatch.StartNew();
        await TestWait.AwaitAsync(secondOnlineTcs.Task, TimeSpan.FromSeconds(4), "automatic reconnect within 4 seconds");
        TimeSpan elapsed = reconnectWatch.Elapsed;
        Assert.True(client.IsConnected);
        Assert.True(server.AcceptedConnections >= 2, $"Expected at least 2 accepted connections, got {server.AcceptedConnections}.");
        Assert.True(elapsed < TimeSpan.FromSeconds(4), $"Reconnect took {elapsed.TotalMilliseconds:F0} ms.");
    }

    [Fact]
    public async Task StopAsync_ClosesConnection_RaisesOffline_AndSendReturnsFalse()
    {
        await using var server = new FakeSyncServer();
        await using var client = new TcpSyncClient();
        var onlineTcs = TestData.CreateTcs<bool>();
        var offlineTcs = TestData.CreateTcs<bool>();

        client.OnConnectionStatusChanged += isOnline =>
        {
            if (isOnline)
            {
                onlineTcs.TrySetResult(true);
            }
            else
            {
                offlineTcs.TrySetResult(true);
            }
        };

        client.Start(TestData.ConfigFor(server.Port));
        await TestWait.AwaitAsync(onlineTcs.Task, TimeSpan.FromSeconds(5), "online before stop");
        await TestWait.WaitUntilAsync(
            () => server.AcceptedConnections >= 1 && client.IsConnected,
            TimeSpan.FromSeconds(2),
            "server accepted connection");

        await client.StopAsync();

        Assert.False(client.IsRunning);
        Assert.False(client.IsConnected);
        await TestWait.AwaitAsync(offlineTcs.Task, TimeSpan.FromSeconds(2), "offline event on StopAsync");
        bool sent = await client.SendAsync(TestData.Envelope(ProtocolMessageTypes.TxInventory, "{\"tx_id\":\"offline\"}"));
        Assert.False(sent);
        await TestWait.WaitUntilAsync(() => server.ActiveConnection is null, TimeSpan.FromSeconds(2), "server observes client disconnect");
    }

    [Fact]
    public async Task SendAsync_WhenNeverStarted_ReturnsFalse()
    {
        await using var client = new TcpSyncClient();
        Assert.False(client.IsConnected);
        Assert.False(client.IsRunning);
        bool sent = await client.SendAsync(TestData.Envelope(ProtocolMessageTypes.Ping, "{}"));
        Assert.False(sent);
    }

    [Fact]
    public async Task Start_WithUnreachableAddress_DoesNotHangAndNeverReportsOnline()
    {
        await using var client = new TcpSyncClient();
        var statuses = new ConcurrentBag<bool>();
        client.OnConnectionStatusChanged += isOnline => statuses.Add(isOnline);
        var config = new ClientConfig { ServerIp = "192.0.2.1", ServerPort = 9000, BranchId = "BRANCH_A" };

        var startWatch = Stopwatch.StartNew();
        client.Start(config);
        Assert.True(startWatch.Elapsed < TimeSpan.FromSeconds(1), "Start must not block on connect attempts.");
        await Task.Delay(300);
        Assert.False(client.IsConnected);
        Assert.DoesNotContain(true, statuses);

        var stopWatch = Stopwatch.StartNew();
        await TestWait.AwaitAsync(client.StopAsync(), TimeSpan.FromSeconds(4), "StopAsync cancels connect and retry loop");
        Assert.True(stopWatch.Elapsed < TimeSpan.FromSeconds(4), $"StopAsync took {stopWatch.Elapsed.TotalMilliseconds:F0} ms.");
        Assert.False(client.IsConnected);
        Assert.False(client.IsRunning);
    }

    [Fact]
    public async Task ServerSendingMalformedJson_ClosesSessionAndRaisesOffline()
    {
        await using var server = new FakeSyncServer();
        await using var client = new TcpSyncClient();
        var onlineTcs = TestData.CreateTcs<bool>();
        var offlineTcs = TestData.CreateTcs<bool>();
        client.OnConnectionStatusChanged += isOnline =>
        {
            if (isOnline)
            {
                onlineTcs.TrySetResult(true);
            }
            else
            {
                offlineTcs.TrySetResult(true);
            }
        };

        client.Start(TestData.ConfigFor(server.Port));
        await TestWait.AwaitAsync(onlineTcs.Task, TimeSpan.FromSeconds(5), "online");
        await TestWait.WaitUntilAsync(() => server.ActiveConnection is not null, TimeSpan.FromSeconds(2), "active connection");

        await server.ActiveConnection!.SendRawAsync("{not-valid-json");

        await TestWait.AwaitAsync(offlineTcs.Task, TimeSpan.FromSeconds(2), "offline after malformed server frame");
        Assert.False(client.IsConnected);
        Assert.False(await client.SendAsync(TestData.Envelope(ProtocolMessageTypes.TxInventory, "{\"tx_id\":\"offline\"}")));
    }

    [Fact]
    public async Task ServerSendingOversizedFrame_ClosesSessionAndRaisesOffline()
    {
        await using var server = new FakeSyncServer();
        await using var client = new TcpSyncClient();
        var onlineTcs = TestData.CreateTcs<bool>();
        var offlineTcs = TestData.CreateTcs<bool>();
        client.OnConnectionStatusChanged += isOnline =>
        {
            if (isOnline)
            {
                onlineTcs.TrySetResult(true);
            }
            else
            {
                offlineTcs.TrySetResult(true);
            }
        };

        client.Start(TestData.ConfigFor(server.Port));
        await TestWait.AwaitAsync(onlineTcs.Task, TimeSpan.FromSeconds(5), "online");
        await TestWait.WaitUntilAsync(() => server.ActiveConnection is not null, TimeSpan.FromSeconds(2), "active connection");

        string oversizedValidJson = "{\"type\":\"BROADCAST_UPDATE\",\"payload\":{\"pad\":\"" + new string('A', 4 * 1024 * 1024) + "\"}}";
        await server.ActiveConnection!.SendRawAsync(oversizedValidJson);

        await TestWait.AwaitAsync(offlineTcs.Task, TimeSpan.FromSeconds(3), "offline after oversized server frame");
        Assert.False(client.IsConnected);
    }
}
