# Verification record

Date: 2026-12-15. Final check on `main` + `final-check` cleanup branch.

## Commands and output

### Build

```text
> dotnet build NT106.R14.1-Lab06-Nhom4.slnx --nologo
Build succeeded.
    0 Warning(s)
    0 Error(s)
```

Projects: root WinForms client, `Server/Server.csproj`, `Shared/Shared.csproj`,
`tests/ClientCore.Tests`, `tests/NT106.R14.1-Lab06-Nhom4.Tests`,
`tests/Server.Tests`. `Microsoft.Data.Sqlite` upgraded to 10.0.13 (removed
NU1903 SQLitePCLRaw warning).

### Tests

```text
> dotnet test NT106.R14.1-Lab06-Nhom4.slnx --no-build --nologo
Passed!  - Failed: 0, Passed: 55, Skipped: 0, Total: 55 - ClientCore.Tests.dll
Passed!  - Failed: 0, Passed: 16, Skipped: 0, Total: 16 - NT106.R14.1-Lab06-Nhom4.Tests.dll
Passed!  - Failed: 0, Passed:  3, Skipped: 0, Total:  3 - Server.Tests.dll
Total: 74 passed, 0 failed.
```

### End-to-end integration test evidence (`tests/Server.Tests`)

- `RealServerAndTwoClients_D1D3D4_FullFlow`: starts real `TcpServer` +
  `InventoryService` + SQLite on loopback, connects two real `SyncEngine`
  clients (A/B): D1 -5 propagates to 45; A offline -5 (40), B online -3 (42),
  reconnect A -> 37 on A, B, SQLite (D3); offline rename vs online rename ->
  `CONFLICT_NAME`, outbox cleared, server truth adopted, `ConflictLog` row
  written, KeepLocal re-enqueue wins with version 3 (D4).
- `Repository_AppliesDeltasIdempotently_AndLogsRenameConflicts`: 20 D5 receipts
  applied once, resends return `DUPLICATE`, DB Transaction count 20; stale
  rename conflict writes `ConflictLog`; valid rename increments version.
- `AdapterMockMode_ConnectSellRenameAndDispose`: F3 adapter
  `SyncEngineInventoryClientService` drives real `SyncEngine`; connect, sell
  -5, queue drain, rename, version broadcast.
- Earlier raw TCP smoke also verified `PONG`, seeded `SYNC_ALL_RES`, `ACK OK`,
  `BROADCAST_UPDATE qty=45` from the standalone server binary.

### Constraint checks

- Production `Client/*.cs` and `Server/**/*.cs`: no `127.0.0.1`, `localhost`,
  SignalR, gRPC, WebSocket, or RPC codegen references.
- Server binds `IPAddress.Any` / `0.0.0.0` with configurable port (default 9000);
  SQLite real database with `Transactions.tx_id` primary key.
- Client config accepts LAN ServerIp, port, BranchId; no hardcoded localhost.
- Dead `FormAddItem`/unsupported add-SKU UI removed; UI now exposes sell,
  restock, view, rename, conflict resolution, status and sync log only.
- Owned `.cs`/`.md`/`.json` files under 500 lines; `dotnet format --verify-no-changes`
  exit 0.

## PDF requirement checklist

| Requirement | Status / evidence |
| --- | --- |
| WinForms C# .NET client | `Forms/FormLogin`, `FormMain`, `FormRenameItem`, `FormConflict`; 16 STA tests |
| Server any language + real DB | C# server + SQLite (`Products`, `Transactions`, `ConflictLog`); repository + integration tests |
| Raw TCP sockets only | `TcpSyncClient` + `Server/Network`; no forbidden frameworks |
| Separate LAN machines / configurable IP, port, branch | `FormLogin` + `ClientConfigStore` + `config.json`; server binds `0.0.0.0`; docs in README/`docs/server.md` |
| Offline sell/import/view | `TX_INVENTORY` signed deltas; local optimistic cache + durable outbox; UI sell/restock |
| D1 propagation | Client test + real-server two-client integration test |
| D2 offline <5 s | `Heartbeat_WhenServerStopsResponding_RaisesOfflineWithinFiveSeconds` (~3 s PONG timeout) |
| D3 merge to 37 | Client test + real-server integration test (37 on A, B, SQLite) |
| D4 rename conflict | `CONFLICT_NAME`, server `ConflictLog`, F3 `FormConflict` dialog, UTC audit log; integration test |
| D5 mid-sync cuts | 20 receipts, same TxId retried, duplicate ACK final status, DB unique count 20 |
| D6 cold client | `SYNC_ALL_REQ`/`SYNC_ALL_RES` bootstrap test |
| D7 kill with queue | Atomic disk outbox, reload test with 5 pending receipts synced |
| Commits from all members | `docs/TEAM_ASSIGNMENT.md` + git history (`mewkn18`, `huynhnamen`, `Coder-Blue`) |
| No add-SKU dead UI | Removed `FormAddItem`, `btnAddItem`, `AddItemAsync`; protocol has no create-SKU message |

## Not run / known gaps

- Physical multi-machine LAN demo D1-D7 (separate machines, unplugged adapter)
  is a manual classroom step; local real-server and fake-server tests cover logic.
- WinForms Designer round trip not run in this environment.
- Assignment table is in `docs/TEAM_ASSIGNMENT.md`; submit/freeze after demo.
