# ADR 0001: F2 Client Core, Durable Outbox, and TCP Sync Engine

- Status: Accepted (binding contract for F2 implementation and F3 UI integration)
- Date: 2026-12-15
- Owner: F2 (client core, local disk persistence, offline outbox, TCP sync engine)
- Scope: `Client/`, `tests/ClientCore.Tests/`, `docs/adr/`
- References: `AGENTS.md`, `TARGET.md`, `GOAL.md`, `CODEBASE.md`, `CODING_CONVENTION.md`

## Context

`NT106.R14.1-Lab06-Nhom4` is Lab 06, De A - Offline inventory: a multi-branch
WinForms client that keeps selling while disconnected and converges with a
central server over raw TCP sockets on a LAN.

`GOAL.md` is the binding specification for the wire protocol, LAN deployment,
and team division F1-F3. This ADR does not rewrite `GOAL.md`; it records the
binding implementation contract for Member 2 (F2) and the interface Member 3
(F3) consumes. It also records the published conflict rule for D4 and the
stock-delta design behind D3 (`45 - 5 - 3 = 37`) before implementation starts.

Team division stays aligned with `GOAL.md`:

- F1: multithreaded TCP server on `0.0.0.0:9000`, real database, `Products`
  and `Transactions` with `tx_id` primary key, delta math, rename version
  checks, broadcasts.
- F2: LAN TCP client core, config, local disk cache, durable outbox, heartbeat
  and offline detection, FIFO flush, reconnect, sync conflict handling on the
  client side.
- F3: WinForms UI, config inputs, DataGridView, online/offline indicator,
  transaction inputs, thread marshaling, explicit rename-conflict dialog and
  audit trace.

## Decision

### 1. Layout and dependency direction

The client backend lives in `Client/` under namespace
`NT106.R14._1_Lab06_Nhom4.Client`, separated from the WinForms UI. F2 adds no
UI behavior to `Form1.cs`, `Form1.Designer.cs`, `Form1.resx`, or `Program.cs`;
only a formatting-only file-scoped namespace normalization touches the first
two.

Folder layout:

```text
Client/
  Models.cs
  LocalStore.cs
  TcpSyncClient.cs
  SyncEngine.cs
tests/ClientCore.Tests/
docs/
  adr/
    0001-client-sync-engine.md
```

Dependency direction is one-way:

```text
WinForms UI (F3)
  -> SyncEngine
       -> LocalStore
       -> TcpSyncClient
       -> Models and protocol DTOs
```

- `Models.cs` holds pure DTOs and config types only: no UI controls, sockets,
  timers, or database handles.
- `SyncEngine` is the single seam F3 depends on. It owns protocol
  orchestration, outbox flushing, optimistic cache updates, conflict handling,
  and events.
- `LocalStore` owns crash-safe disk persistence for `products.json` and
  `outbox.json`. It does not perform networking.
- `TcpSyncClient` owns raw TCP connect, line framing, heartbeat, reconnect,
  and frame validation. It does not decide stock or conflict rules.
- Tests live in `tests/ClientCore.Tests/`, an xUnit project targeting
  `net10.0-windows` that references the root WinForms project. When the test
  project is added, the root WinForms project must not compile test sources
  through its default glob.
- Default persistence directory is `AppDomain.CurrentDomain.BaseDirectory`.
  `LocalStore` and the config path are injectable for tests so tests use a
  temp directory and never touch the application directory.
- Future boundaries: F1 owns server source, database, and migrations; F3 owns
  all WinForms files, dialogs, presentation state, and Vietnamese user copy;
  F2 owns `Client/*` and its tests. F3 wiring examples belong in
  `docs/CLIENT_INTEGRATION.md`, not repeated in code comments. Obey the
  minimal-comments rule: short plain comments only for non-obvious invariants
  or protocol constraints.

### 2. Wire protocol

Raw TCP sockets only. Forbidden: SignalR, gRPC, built-in WebSocket, or
RPC code-generation libraries.

Every frame is a single-line UTF-8 (no BOM) JSON envelope terminated by `\n`:

```text
{"type":"MESSAGE_TYPE","payload":{...}}\n
```

- No embedded literal newlines inside a frame.
- Payload keys are `snake_case` on the wire, even though C# properties are
  `PascalCase`; serialize with `System.Text.Json` using explicit wire names or
  a stable encoder.
- `tx_id` is a client-generated GUID string. `timestamp` is Unix seconds UTC
  (`DateTimeOffset.UtcNow.ToUnixTimeSeconds()`). `delta` is a signed integer.

Supported message types and payload fields (per `GOAL.md`):

| Type             | Direction | Payload fields                                            |
| ---------------- | --------- | --------------------------------------------------------- |
| `PING`           | C -> S    | `{}`                                                      |
| `PONG`           | S -> C    | `{}`                                                      |
| `SYNC_ALL_REQ`   | C -> S    | `{}`                                                      |
| `SYNC_ALL_RES`   | S -> C    | `products: [{sku, name, qty, version}]`                   |
| `TX_INVENTORY`   | C -> S    | `tx_id, branch_id, sku, delta, timestamp`                 |
| `UPDATE_NAME`    | C -> S    | `tx_id, branch_id, sku, new_name, base_version, timestamp`|
| `ACK`            | S -> C    | `tx_id, status`                                           |
| `CONFLICT_NAME`  | S -> C    | `tx_id, sku, local_name, server_name, server_version`     |
| `BROADCAST_UPDATE` | S -> C  | `sku, name, qty, version`                                 |

LAN deployment rules:

- The server binds `0.0.0.0` on a configurable port, default `9000` (F1).
- The client never hardcodes `127.0.0.1` or `localhost`. It accepts
  `ServerIp`, `ServerPort` (default `9000`), and unique `BranchId` through
  `config.json` and `SyncEngine.Start(serverIp, port, branchId)`.
- Test fixtures may bind a loopback listener on an ephemeral port to exercise
  the raw TCP client; production code paths always use the configured LAN
  address.

`TcpSyncClient` contract:

- Connect with `ConnectAsync` guarded by a strict 2000 ms cancellation timeout.
- Set `NoDelay = true`.
- Set `ReceiveTimeout = SendTimeout = 2500` ms.
- Use `NetworkStream`, `StreamReader`, and `StreamWriter` with UTF-8 without
  BOM and `\n` line termination; flush every outbound frame.
- Read line-buffered frames; reject and close the session on malformed JSON,
  unknown envelope shape, or any frame larger than 1 MiB.
- Send `PING` every 1500 ms while connected. Any `PONG` resets the heartbeat
  timer. If no `PONG` arrives within 3000 ms, mark the connection dead and
  raise `OnConnectionStatusChanged(false)` so offline is detected strictly
  within 5 seconds (D2).
- While offline, retry connecting every 2000 ms until stopped or reconnected.
- On every successful connection, `SyncEngine` immediately sends
  `SYNC_ALL_REQ`, applies `SYNC_ALL_RES`, and continues FIFO outbox flushing.
  This applies to fresh clients (D6) and reconnecting clients alike.

### 3. Durable local store and outbox (D5, D7)

Files in the injectable persistence directory (default
`AppDomain.CurrentDomain.BaseDirectory`):

- `products.json`: local inventory cache of products
  (`sku`, `name`, `qty`, `version`).
- `outbox.json`: FIFO queue of outbox items
  (`TxId`, `Type`, `PayloadJson`, `CreatedAt`), where `Type` is
  `TX_INVENTORY` or `UPDATE_NAME`.
- `config.json`: `ClientConfig` (`ServerIp`, `ServerPort`, `BranchId`).

Atomic persistence contract:

1. Serialize to `<file>.tmp`.
2. Flush the file to disk (`FileStream.Flush(true)` / WriteThrough semantics).
3. Replace with `File.Move(tmp, path, overwrite: true)`.

Additional `LocalStore` rules:

- All reads and writes are thread-safe through locks (`lock` or
  `SemaphoreSlim`).
- State reloads from disk on construction.
- A missing file means empty state; it is not an error.
- Corrupt JSON fails loudly with `InvalidDataException`; never silently reset
  or delete user data.
- Every outbox enqueue, outbox removal, and product cache change is persisted
  before the corresponding in-memory state is treated as saved.

Enqueue contract:

- `EnqueueInventoryDelta` and `EnqueueRename` generate a new Guid `TxId` and
  serialize the payload before returning.
- Persist the outbox to disk before updating the local product cache and before
  returning success to the UI, so a Task Manager kill never loses accepted work
  (D7).
- Local product cache updates optimistically: stock delta adjusts `Qty`;
  rename updates `Name` while keeping the last known server `Version`. Persist
  `products.json`.
- Then trigger a background flush attempt if online. Enqueue calls never block
  on network I/O.

Flush and idempotency contract:

- Flush `outbox.json` strictly in FIFO order, with exactly one item in flight.
- Register the ACK waiter for the item's `TxId` before sending the frame so a
  fast `ACK` cannot race the waiter.
- Remove the head item from `outbox.json` only after a matching `ACK` with the
  same `tx_id` arrives, or after `CONFLICT_NAME` for that `tx_id` (section 4).
- If the connection drops before the `ACK`, keep the item at the head
  unchanged and retry with the same `TxId` after reconnect. Never mint a new
  `TxId` for a retry.
- Delivery is at-least-once; the server deduplicates through the
  `Transactions.tx_id` primary key, producing exactly-once effects (D5).
- Stock changes are always signed deltas on the wire. Never send absolute
  stock values.

### 4. Stock and rename conflict rules (D3, D4)

#### D3: stock merges as deltas

Starting from 45 after D1, offline A sells 5 (`delta = -5`) and online B sells
3 (`delta = -3`). When A reconnects, the server applies additive deltas:
`45 - 3 - 5 = 37` regardless of arrival order. Final stock is 37 on A, B, and
in the database.

- The client updates its local `Qty` optimistically when enqueuing a delta and
  persists `products.json`.
- The server computes `qty = qty + delta` transactionally and broadcasts the
  authoritative `BROADCAST_UPDATE` with `sku`, `name`, `qty`, `version`.
- Every client replaces or upserts the local product from `BROADCAST_UPDATE`,
  persists `products.json`, and raises `OnProductsUpdated`.
- Clients never overwrite server stock with a stale absolute value.

#### D4: published rename-conflict rule (binding for F2 and F3)

1. `EnqueueRename` captures `base_version` from the local product's current
   `Version` at enqueue time and places `UPDATE_NAME` in the outbox.
2. The server compares `base_version` with the current database `version`. If
   they differ, the server rejects the rename and sends `CONFLICT_NAME` with
   `tx_id`, `sku`, `local_name`, `server_name`, `server_version`, leaving
   authoritative state unchanged.
3. On `CONFLICT_NAME`, F2:
   - removes the conflicted `TxId` from the outbox and persists `outbox.json`;
   - sets the local product `Name` to `server_name` and `Version` to
     `server_version` (server truth), preserves `Qty`, persists
     `products.json`, and notifies `OnProductsUpdated`;
   - records the conflict in the audit log via `OnSyncLog` with SKU, local
     name, server name, and server version;
   - raises `OnNameConflict(NameConflict)` with `TxId`, `Sku`, `LocalName`,
     `ServerName`, and `ServerVersion`.
4. F3 must show an explicit conflict dialog presenting both the local name and
   the server name and let the user choose. The conflict is never resolved
   silently.
5. Resolution:
   - If the user chooses the local name, F3 calls
     `EnqueueRename(sku, localName)` again; because the local product
     `Version` is now `server_version`, the new `UPDATE_NAME` carries the
     current `base_version` and can succeed.
   - If the user chooses the server name, no further message is required; the
     local cache already matches server truth.
6. The conflict and the user's resolution choice (SKU, both names, chosen
   side, UTC time) must be written to the visible audit trace/log. F2 emits
   the detection entry through `OnSyncLog`; F3 records the resolution choice
   in its audit log/dialog trace. No silent overwrite is permitted.

If another client renames the item again before the user resolves a local
choice, a second `CONFLICT_NAME` occurs and the dialog repeats; the rule is
never bypassed silently.

### 5. UI integration contract (F2 -> F3)

Public `SyncEngine` surface:

```csharp
namespace NT106.R14._1_Lab06_Nhom4.Client;

public sealed class SyncEngine : IAsyncDisposable
{
  public SyncEngine();
  public SyncEngine(LocalStore store, string? configPath = null);

  public bool MockMode { get; set; }
  public bool IsOnline { get; }
  public ClientConfig? CurrentConfig { get; }
  public int PendingOutboxCount { get; }

  public void Start(string serverIp, int port, string branchId);
  public Task StopAsync();
  public void EnqueueInventoryDelta(string sku, int delta);
  public void EnqueueRename(string sku, string newName);
  public IReadOnlyList<Product> GetProducts();
  public ValueTask DisposeAsync();

  public event Action<bool>? OnConnectionStatusChanged;
  public event Action<IReadOnlyList<Product>>? OnProductsUpdated;
  public event Action<NameConflict>? OnNameConflict;
  public event Action<string>? OnSyncLog;
}
```

Model contracts:

- `ClientConfig`: `ServerIp`, `ServerPort` (default `9000`), `BranchId`.
  Loaded from `config.json` when present; saved by `Start`.
- `Product`: `Sku`, `Name`, `Qty`, `Version`.
- `OutboxItem`: `TxId`, `Type`, `PayloadJson`, `CreatedAt`.
- `TcpEnvelope`: `Type`, `Payload`.
- `NameConflict`: `TxId`, `Sku`, `LocalName`, `ServerName`, `ServerVersion`.

Behavior:

- The parameterless constructor uses `AppDomain.CurrentDomain.BaseDirectory`
  for persistence and `config.json` there. The second constructor accepts an
  injected `LocalStore`; `configPath` overrides the config file location
  (null uses the default `config.json` path).
- `Start` validates `serverIp` (non-empty), `port` (1-65535), and `branchId`
  (non-empty), saves `config.json`, records `CurrentConfig`, and starts the
  background connection, heartbeat, sync, and flush loops. It supports being
  called again to restart with a new config without discarding pending outbox
  items.
- `StopAsync` stops loops, closes the socket, reports offline, and leaves
  `outbox.json` intact on disk so a later `Start` resumes pending work.
  `DisposeAsync` stops and disposes sockets, timers, cancellation sources, and
  subscriptions.
- `Enqueue*` require `Start` to have configured a `BranchId`; otherwise throw
  `InvalidOperationException`.
- `Enqueue*` require the SKU to exist in the local cache; otherwise throw
  `KeyNotFoundException`.
- `EnqueueInventoryDelta` rejects `delta == 0` with `ArgumentException`.
- `EnqueueRename` rejects an empty/whitespace `newName` with `ArgumentException`.
- `timestamp` is Unix seconds UTC; `CreatedAt` is a UTC
  `DateTimeOffset`.
- `GetProducts` returns a thread-safe snapshot copy.
- Event callbacks are dispatched asynchronously on the thread pool in
  emission order and never block the socket reader or heartbeat loop. A
  throwing subscriber must not kill background loops.
- `MockMode` defaults to `false` and is read when `Start` begins; set it before
  starting. When `true`, `Start` uses no network sockets: it seeds `SKU-100`
  named `But bi` with qty `50` and version `1` only when the local store is
  empty, reports online, drains the outbox FIFO while simulating `ACK`, and
  increments product `Version` when a queued rename completes. Outbox files
  are still persisted before completion.

F3 integration rules:

- F3 subscribes to events, then calls `Start` or `StopAsync` only through this
  interface; UI click handlers validate input and delegate to `SyncEngine`.
- F3 must marshal control updates to the UI thread with `Control.InvokeAsync`
  (preferred) or `BeginInvoke`, and must not touch controls from thread-pool
  callbacks.
- Never call blocking network methods on the UI thread. Never compute stock
  arithmetic, sync, merge, receipt, or conflict rules in click handlers.
- F3 owns Vietnamese user-facing copy, including the conflict dialog text.
- F3 wiring examples live in `docs/CLIENT_INTEGRATION.md`.

### 6. Test strategy and acceptance mapping

Tests are written first: every behavior starts with a failing xUnit test, and
every bug fix starts with a regression test. Tests live in
`tests/ClientCore.Tests/` targeting `net10.0-windows` with a project reference
to the root WinForms project, and inject temporary directories for `LocalStore`
and config files.

Required coverage:

- Config and models: defaults (`port 9000`), load/save round-trip, validation
  failures, wire envelope serialization with `snake_case` fields for all nine
  message types, and no hardcoded loopback in production paths.
- `LocalStore`: missing files mean empty state; atomic write and reload in a
  new instance; corrupt JSON throws `InvalidDataException`; thread-safe
  concurrent access; `.tmp` replacement with `overwrite: true`.
- `TcpSyncClient`: line framing across fragmented and coalesced reads; strict
  2000 ms connect timeout; `PONG` resets heartbeat; `OFFLINE` fires strictly
  within 5 seconds on a silent/dropped connection; reconnect every 2000 ms;
  malformed and oversized (`> 1 MiB`) frames close the session.
- `SyncEngine` outbox: strict FIFO, one item in flight; waiter registered
  before send; removal only on matching `ACK tx_id`; mid-sync cut keeps the
  head and retries with the same `TxId`; no duplicate effects across repeated
  cuts; `CONFLICT_NAME` removal.
- D1: `TX_INVENTORY` delta `-5` and `BROADCAST_UPDATE` upsert plus
  `OnProductsUpdated` propagation to connected clients.
- D2: offline detection within 5 seconds and offline enqueue still succeeds.
- D3: concurrent deltas merge to `45 - 5 - 3 = 37`; no absolute qty on wire.
- D4: stale `base_version` yields `CONFLICT_NAME`; outbox removal; local
  product reset to server truth; `OnNameConflict` payload fields; audit log;
  re-enqueue uses `server_version`; no silent resolution.
- D5: 20 single-unit issue receipts with repeated mid-sync cuts produce
  exactly 20 unique `tx_id` transactions in the database, no missing and no
  duplicates, and matching client/database counts.
- D6: empty client sends `SYNC_ALL_REQ` on connect, applies `SYNC_ALL_RES`,
  persists `products.json`, and raises `OnProductsUpdated` without blocking
  peers.
- D7: persisted outbox with 5 pending items reloads in a fresh process/store
  instance and flushes all 5 after reconnect.
- `MockMode`: no sockets created, seed only when store is empty, online status
  reported, FIFO drain with simulated ACK, rename version increment.

Integration and manual verification follow `TARGET.md` and `GOAL.md`: separate
LAN machines, at least two concurrent clients, and recorded command output and
evidence for D1-D7. No assertion is weakened to make a test pass.

## Alternatives considered

- In-memory-only outbox: rejected; violates D7 and crashes lose receipts.
- Non-atomic file writes: rejected; process kill during write can corrupt
  `outbox.json` and lose pending receipts.
- Absolute stock overwrite or last-write-wins: rejected; D3 must produce 37
  from concurrent deltas.
- Silent server-wins or client-wins rename: rejected; D4 forbids silent
  conflict resolution without notice or audit trace.
- Batch or parallel outbox flush: rejected; FIFO with one item in flight keeps
  ordering and ACK matching simple across mid-sync cuts.
- SignalR, gRPC, WebSockets, or RPC codegen: rejected; the brief requires raw
  TCP sockets.

## Consequences

- F3 gets one deep seam, `SyncEngine`, hiding sockets, framing, retries,
  atomic persistence, and conflict bookkeeping behind a small interface.
- D3 and D4 have explicit, documented, testable rules that can be explained
  during the demo.
- Single-item FIFO flushing trades throughput for predictable ordering and
  idempotent retry; the server must enforce `Transactions.tx_id` uniqueness.
- Optimistic local state can briefly differ from server state until
  `SYNC_ALL_RES` and `BROADCAST_UPDATE` converge; authoritative broadcasts
  reconcile all clients and the database.
- F1 must honor the contract: bind `0.0.0.0:9000`, persist with `tx_id`
  primary key, apply deltas transactionally, return `CONFLICT_NAME` on stale
  `base_version`, broadcast updates, and serve `SYNC_ALL_RES`.
- F2 must not touch `Form1.cs` or `Program.cs`; F3 must provide the explicit
  conflict dialog, UI-thread marshaling, Vietnamese copy, and audit choice
  logging. This ADR records the contract with this single new file.
