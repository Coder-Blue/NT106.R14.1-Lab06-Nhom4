# Verification record

Date: 2026-12-15. Integrated branch: `fix/ui-integration` (F2 main + F1 PR #3 +
F3 PR #4 with real adapter wiring).

## Commands and output

### Build

```text
> dotnet build NT106.R14.1-Lab06-Nhom4.slnx --nologo
Build succeeded.
    2 Warning(s)   (NU1903 SQLitePCLRaw.lib.e_sqlite3 2.1.11 vulnerability advisory)
    0 Error(s)
```

Projects: root WinForms client, `Server/Server.csproj`, `Shared/Shared.csproj`,
`tests/ClientCore.Tests`, `tests/NT106.R14.1-Lab06-Nhom4.Tests`.

### Tests

```text
> dotnet test NT106.R14.1-Lab06-Nhom4.slnx --no-build --nologo
Passed!  - Failed:     0, Passed:    55, Skipped:     0, Total:    55, Duration: 21 s - ClientCore.Tests.dll (net10.0)
Passed!  - Failed:     0, Passed:    17, Skipped:     0, Total:    17, Duration: 741 ms - NT106.R14.1-Lab06-Nhom4.Tests.dll (net10.0)
```

### End-to-end server smoke (real TCP server + SQLite)

Started `Server/bin/Debug/net10.0/Server.dll 9123 <temp>.db` on `0.0.0.0`,
connected one raw TCP client, sent PING, SYNC_ALL_REQ, TX_INVENTORY `-5` for
`SKU-100`:

```text
PONG={"type":"PONG","payload":{}}
SNAPSHOT={"type":"SYNC_ALL_RES","payload":{"products":[{"sku":"SKU-100","name":"But bi","qty":50,"version":1},{"sku":"SKU-200","name":"Vo o li","qty":100,"version":1},{"sku":"SKU-300","name":"Thuoc ke","qty":30,"version":1}]}}
ACK={"type":"ACK","payload":{"tx_id":"11111111-1111-1111-1111-111111111111","status":"OK"}}
BROADCAST={"type":"BROADCAST_UPDATE","payload":{"sku":"SKU-100","name":"But bi","qty":45,"version":1}}
```

### Constraint checks

- Production `Client/*.cs` and `Server/**/*.cs`: no `127.0.0.1`, `localhost`,
  SignalR, gRPC, WebSocket, or RPC codegen references.
- Server binds `IPAddress.Any` / `0.0.0.0` with configurable port (default 9000).
- Client config accepts LAN ServerIp, port, BranchId; no hardcoded localhost.
- Owned `.cs`/`.md`/`.json` files under 500 lines (spot-checked after split;
  `Client/TcpSyncClient.cs` 491 total lines, `Client/SyncEngine.cs` 466 total).

## Scenario coverage (client + server)

| Scenario | Evidence |
| --- | --- |
| D1 propagation | `D1_OnlineEdit_PropagatesToPeerWithinTwoSeconds` (client fake server, <2 s) |
| D2 offline <5 s | `Heartbeat_WhenServerStopsResponding_RaisesOfflineWithinFiveSeconds` |
| D3 deltas to 37 | `D3_OfflineDeltaAndPeerSale_ConvergeTo37OnClientsAndServer` |
| D4 rename conflict | `D4_RenameConflict_RaisesOnNameConflict_AdoptsServerVersionAndLogs`; server `ConflictLog` + `CONFLICT_NAME`; F3 `FormConflict` dialog; audit log now includes UTC timestamp |
| D5 mid-sync cuts | `D5_MidSyncCuts_RetrySameTxIds_AndApplyEachReceiptOnce` (20 receipts, 3 cuts) |
| D6 cold start | `D6_ColdStart_DownloadsSnapshotPersistsAndRaisesProductsUpdated` |
| D7 crash queue | `D7_PendingOutbox_SurvivesRestart_AndSyncsCompletely` |
| FIFO/ACK | `FifoAck_DrainsOneAtATime_IgnoresWrongAck_AndPersistsFinalState` |
| MockMode | `MockMode_SeedsDrainsOutboxAndStops_WithoutNetwork` |
| F3 dialogs/forms | `tests/NT106.R14.1-Lab06-Nhom4.Tests` (17 tests: login validation, config roundtrip, conflict dialog, deltas/rename, background marshaling) |

## Not run / known gaps

- Physical multi-machine LAN demo D1-D7 (separate machines, network adapter
  unplugged) not run in this environment; local raw TCP server smoke and
  in-process fake-server integration tests were run instead.
- WinForms Designer round trip not run.
- `FormAddItem` remains in UI but server protocol has no create-SKU message;
  `SyncEngineInventoryClientService.AddItemAsync` returns a Vietnamese
  unsupported-feature message. Restock (`TX_INVENTORY` positive delta), sell,
  view, rename, conflict resolution, and offline queue all work.
- `SQLitePCLRaw.lib.e_sqlite3` 2.1.11 produces NuGet warning NU1903; upgrade
  package version when network/time allows.
- Process note: initial F2 tests were authored after implementation due to a
  stalled tester agent; expanded suite later reproduced failing-before compile
  errors against pre-implementation commit `30196cb`.
