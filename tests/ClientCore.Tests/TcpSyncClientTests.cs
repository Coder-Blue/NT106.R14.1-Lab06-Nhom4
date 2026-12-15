using System.Diagnostics;
using System.Net;
using NT106.R14._1_Lab06_Nhom4.Client;
using Xunit;

namespace ClientCore.Tests;

public sealed class TcpSyncClientTests
{
    private static ClientConfig ConfigFor(int port) =>
        new() { ServerIp = IPAddress.Loopback.ToString(), ServerPort = port, BranchId = "BRANCH_A" };

    [Fact]
    public void TimingConstants_MatchSpec()
    {
        Assert.Equal(TimeSpan.FromMilliseconds(2000), TcpSyncClient.ConnectTimeout);
        Assert.Equal(TimeSpan.FromMilliseconds(1500), TcpSyncClient.HeartbeatInterval);
        Assert.Equal(TimeSpan.FromMilliseconds(3000), TcpSyncClient.PongTimeout);
        Assert.Equal(TimeSpan.FromMilliseconds(2000), TcpSyncClient.ReconnectDelay);
        Assert.Equal(2500, TcpSyncClient.SocketTimeoutMilliseconds);
    }

    [Fact]
    public async Task Connects_SendsPingLine_SendsEnvelope_AndStopsCleanly()
    {
        await using FakeSyncServer server = new();
        await using TcpSyncClient client = new();
        TaskCompletionSource<bool> online = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<bool> offline = new(TaskCreationOptions.RunContinuationsAsynchronously);
        client.OnConnectionStatusChanged += state =>
        {
            if (state)
            {
                online.TrySetResult(true);
            }
            else
            {
                offline.TrySetResult(true);
            }
        };

        client.Start(ConfigFor(server.Port));
        await online.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(client.IsConnected);

        await TestUtil.WaitUntilAsync(() => server.RawLines.Count > 0);
        Assert.Equal("""{"type":"PING","payload":{}}""", server.RawLines[0]);
        Assert.DoesNotContain('\r', server.RawLines[0]);

        TcpEnvelope envelope = new("TX_INVENTORY", TestUtil.Json("""{"tx_id":"t1","delta":-5}"""));
        Assert.True(await client.SendAsync(envelope));
        await TestUtil.WaitUntilAsync(() => server.Received.Any(x => x.Type == "TX_INVENTORY"));

        await client.StopAsync();
        await offline.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.False(client.IsConnected);
    }

    [Fact]
    public async Task OfflineDetection_FiresWithinFiveSeconds_WhenNoPongArrives()
    {
        await using FakeSyncServer server = new() { AutoPong = false };
        await using TcpSyncClient client = new();
        TaskCompletionSource<bool> online = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<bool> offline = new(TaskCreationOptions.RunContinuationsAsynchronously);
        client.OnConnectionStatusChanged += state =>
        {
            if (state)
            {
                online.TrySetResult(true);
            }
            else
            {
                offline.TrySetResult(true);
            }
        };

        client.Start(ConfigFor(server.Port));
        await online.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Stopwatch stopwatch = Stopwatch.StartNew();
        await offline.Task.WaitAsync(TimeSpan.FromSeconds(5));
        stopwatch.Stop();

        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(5), $"Offline after {stopwatch.Elapsed}.");
        Assert.False(client.IsConnected);
    }

    [Fact]
    public async Task Reconnects_AutomaticallyAfterServerClosesConnection()
    {
        await using FakeSyncServer server = new();
        await using TcpSyncClient client = new();
        int onlineCount = 0;
        TaskCompletionSource<bool> firstOnline = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<bool> offline = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<bool> secondOnline = new(TaskCreationOptions.RunContinuationsAsynchronously);
        client.OnConnectionStatusChanged += state =>
        {
            if (state)
            {
                if (Interlocked.Increment(ref onlineCount) == 1)
                {
                    firstOnline.TrySetResult(true);
                }
                else
                {
                    secondOnline.TrySetResult(true);
                }
            }
            else if (onlineCount > 0)
            {
                offline.TrySetResult(true);
            }
        };

        client.Start(ConfigFor(server.Port));
        await firstOnline.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await TestUtil.WaitUntilAsync(() => server.Latest is not null);
        server.Latest?.Close();
        await offline.Task.WaitAsync(TimeSpan.FromSeconds(3));
        await secondOnline.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(onlineCount >= 2);
        Assert.True(client.IsConnected);
        await client.StopAsync();
    }

    [Fact]
    public async Task ConnectTimeout_DoesNotHangOnUnreachableAddress()
    {
        await using TcpSyncClient client = new();
        TaskCompletionSource<string> log = new(TaskCreationOptions.RunContinuationsAsynchronously);
        client.OnLog += message => log.TrySetResult(message);
        Stopwatch stopwatch = Stopwatch.StartNew();
        client.Start(new ClientConfig { ServerIp = "192.0.2.1", ServerPort = 9000, BranchId = "BRANCH_A" });
        string firstLog = await log.Task.WaitAsync(TimeSpan.FromSeconds(4));
        stopwatch.Stop();
        await client.StopAsync();

        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(4), $"First attempt took {stopwatch.Elapsed}: {firstLog}");
        Assert.False(client.IsConnected);
    }

    [Fact]
    public async Task SendAsync_ReturnsFalseWhenOffline()
    {
        await using TcpSyncClient client = new();
        TcpEnvelope envelope = new("PING", TestUtil.EmptyObject());
        Assert.False(await client.SendAsync(envelope));
    }
}
