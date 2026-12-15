# Verification record

Date: 2026-12-15. Branch: `feat/f2-client-sync-engine`.

## Commands and output

### Build

```text
> dotnet build NT106.R14.1-Lab06-Nhom4.slnx --nologo
  Determining projects to restore...
  All projects are up-to-date for restore.
  NT106.R14.1-Lab06-Nhom4 -> ...\bin\Debug\net10.0-windows\NT106.R14.1-Lab06-Nhom4.dll
  ClientCore.Tests -> ...\tests\ClientCore.Tests\bin\Debug\net10.0-windows\ClientCore.Tests.dll

Build succeeded.
    0 Warning(s)
    0 Error(s)
```

### Tests

```text
> dotnet test NT106.R14.1-Lab06-Nhom4.slnx --nologo
  NT106.R14.1-Lab06-Nhom4 -> ...\bin\Debug\net10.0-windows\NT106.R14.1-Lab06-Nhom4.dll
  ClientCore.Tests -> ...\tests\ClientCore.Tests\bin\Debug\net10.0-windows\ClientCore.Tests.dll
Passed!  - Failed:     0, Passed:    55, Skipped:     0, Total:    55, Duration: 21 s - ClientCore.Tests.dll (net10.0)
```

### Formatting

```text
> dotnet format NT106.R14.1-Lab06-Nhom4.slnx --verify-no-changes --no-restore
FORMAT_EXIT=0
```

### Graphify

```text
> graphify update .
[graphify watch] Rebuilt: 680 nodes, 1098 edges, 61 communities
[graphify] graph.json, graph.html and GRAPH_REPORT.md updated in graphify-out
```

### Constraint checks

- `Select-String -Path Client/*.cs -Pattern '127\.0\.0\.1|localhost|SignalR|grpc|WebSocket' -CaseSensitive:$false`:
  no matches.
- Only socket API in `Client/TcpSyncClient.cs` is `System.Net.Sockets.TcpClient`
  and `NetworkStream`; raw TCP only.
- Owned `.cs`, `.md`, `.json` files under 500 lines: largest is
  `Client/TcpSyncClient.cs` (434 lines), `Client/SyncEngine.cs` (417 lines).
- `Form1.cs` and `Program.cs` changed only to file-scoped namespaces and final
  newline to make the repository formatter gate pass; no UI behavior added.

## Scenario coverage (client side)

| Scenario | Automated test evidence |
| --- | --- |
| D1 propagation | `SyncEngineTests.BroadcastUpdate_UpdatesLocalProductAndLogsAck`, D1 propagation test in `SyncEngineScenariosTests` |
| D2 offline detection | `TcpSyncClientTests.OfflineDetection_FiresWithinFiveSeconds_WhenNoPongArrives`, PING framing, reconnect, malformed/oversized frame tests |
| D3 deltas to 37 | `SyncEngineScenariosTests.D3_ConcurrentOfflineAndOnlineDeltas_ConvergeTo37` (45 - 5 - 3 = 37 on both clients and simulated server) |
| D4 rename conflict | `SyncEngineTests.RenameConflict_RemovesOutbox_UpdatesServerTruth_RaisesConflictAndLogs` plus `docs/CLIENT_INTEGRATION.md` dialog rule |
| D5 mid-sync cuts | `SyncEngineScenariosTests.MidSyncCuts_RetrySameTxIds_ExactlyOnceEffect_NoDuplicates` (20 unique receipts, 3 dropped connections, same TxId retried, no lost/duplicate effect) |
| D6 cold-start client | `SyncEngineTests.ColdStartReceivesSyncAllRes_ReplacesProductsAndPersists`, `D7_PendingQueueSurvivesRestart_AndSyncsFiveReceipts` |
| D7 durable queue | `SyncEngineScenariosTests.D7_PendingQueueSurvivesRestart_AndSyncsFiveReceipts`, `LocalStoreTests.Store_ReloadsFromDisk_PreservesFifoAndRemoval` |
| FIFO/ACK safety | `SyncEngineScenariosTests.FifoFlush_WaitsForMatchingAck_IgnoresWrongAck_RemovesOnlyAfterAck` |
| MockMode | `SyncEngineTests.MockMode_WorksWithoutServer_SeedsDrainsOutboxAndStops` |
| Config/connect timeout | `ConfigAndModelsTests.*`, `TcpSyncClientTests.TimingConstants_MatchSpec`, `ConnectTimeout_DoesNotHangOnUnreachableAddress` |

## Not run

- Physical multi-machine LAN demo (D1-D7 on separate machines): F1 server,
  real database, and F3 WinForms UI are outside F2 and not implemented in this
  branch. Client behavior is exercised against an in-process raw TCP fake
  server bound to loopback ephemeral ports in tests.
- WinForms runtime UI and Visual Studio Designer round trip: F2 adds no UI
  screens or controls; only formatting-only namespace normalization touched
  `Form1.cs` and `Program.cs`.
- Process note: initial test files were authored after implementation because
  the delegated tester agent did not deliver before the deadline. The tester
  agent later expanded the suite to 55 tests and reproduced the failing-before
  compile errors (missing `Client` namespace) by running the expanded tests in
  a detached copy of pre-implementation commit `30196cb`. Residual process gap:
  original implementation commit preceded initial test authoring.
