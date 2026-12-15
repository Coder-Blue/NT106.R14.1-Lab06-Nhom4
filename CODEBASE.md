# CODEBASE.md

This document maps the repository as it exists. `TARGET.md` records the
assignment brief; `GOAL.md` records the binding protocol, LAN deployment, and
team-division specification.

## Current state

- Root `NT106.R14.1-Lab06-Nhom4.csproj`: .NET 10 WinForms client (`net10.0-windows`),
  excluding `Server/**` and `Shared/**` from compile items.
  - `Program.cs` composes `ClientConfigStore` and
    `SyncEngineInventoryClientService` (real F2 engine adapter), then opens
    `FormLogin` and `FormMain`.
  - `Forms/`: Designer-compatible WinForms screens (`FormLogin`, `FormMain`,
    `FormRenameItem`, `FormConflict`) with Vietnamese copy.
  - `Models/` and `Services/`: UI presentation models, `IInventoryClientService`,
    `SyncEngineInventoryClientService`, and unified `ClientConfigStore` backed by
    F2 `ClientConfig`.
- `Client/` (`NT106.R14._1_Lab06_Nhom4.Client`): F2 backend.
  - `Models.cs`: config, products, outbox, wire DTOs, protocol constants.
  - `LocalStore.cs`: atomic `products.json` / FIFO `outbox.json` persistence.
  - `TcpSyncClient.cs`: raw TCP, 2 s connect timeout, 1.5 s heartbeat, 3 s PONG
    timeout, 2 s reconnect, newline UTF-8 JSON framing.
  - `SyncEngine.cs` + `SyncEngine.Messages.cs` + `SyncEngine.Events.cs`:
    optimistic local updates, durable enqueue, FIFO ACK flush with same-`TxId`
    retry, snapshot/bootstrap, broadcasts, `CONFLICT_NAME`, ordered events,
    `MockMode`.
- `Shared/` (`net10.0` library): server-side protocol records, newline JSON
  codec, frame reader/writer used by `Server/`.
- `Server/` (`net10.0` console): multithreaded TCP server on `0.0.0.0:9000`,
  SQLite database (`Products`, `Transactions` with `tx_id` PK, `ConflictLog`),
  delta stock updates, idempotent transactions, version-checked renames,
  broadcast, client idle timeout. Run docs in `docs/server.md`.
- `tests/ClientCore.Tests/`: 55 xUnit tests for F2 config, store, TCP client,
  sync engine, MockMode, D1/D3/D4/D5/D6/D7 client scenarios.
- `tests/NT106.R14.1-Lab06-Nhom4.Tests/`: 16 STA WinForms/config tests for F3.
- `tests/Server.Tests/`: 3 xUnit tests for SQLite repository idempotency/rename
  conflict log + real TCP server with two real `SyncEngine` clients
  (D1/D3/D4) + UI adapter MockMode integration.
- `docs/adr/0001-client-sync-engine.md`: F2 contract and D3/D4 rules;
  `docs/CLIENT_INTEGRATION.md`: F3 wiring guide; `docs/VERIFICATION.md`:
  recorded command evidence; `docs/server.md`: server run/query guide.
- `.agents/skills/` managed skills pinned in `skills-lock.json`, including
  `ponytail` and `caveman`.

## Boundaries preserved

- UI -> adapter (`IInventoryClientService`) -> `SyncEngine` -> `LocalStore` +
  `TcpSyncClient`; domain/sync code has no UI controls.
- Server transport -> `InventoryService` -> `InventoryRepository` -> SQLite.
- Raw TCP sockets only; client production code has no hardcoded
  `127.0.0.1`/`localhost`; server binds `0.0.0.0`.
- Outbox is durable on disk before UI success; stock merges as signed deltas;
  rename conflicts surface via `CONFLICT_NAME` and explicit F3 dialog, never
  silently overwritten.
- Unsupported add-SKU UI/dead code was removed; `Microsoft.Data.Sqlite` is
  upgraded to 10.0.13 (clean build, no NU1903 warning). Team assignment table:
  `docs/TEAM_ASSIGNMENT.md`.
