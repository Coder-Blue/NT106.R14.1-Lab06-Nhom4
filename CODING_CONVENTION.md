# CODING_CONVENTION.md

## Language and names

- Source, identifiers, comments, tests, commits, and documentation are English.
- Every user-facing string is Vietnamese, written where it is rendered.
- C# files use `PascalCase.cs` for types; methods and properties are
  `PascalCase`; locals and parameters are `camelCase`; async methods end in
  `Async`.
- Boolean names read as predicates: `isOnline`, `hasPendingReceipts`,
  `canSellOffline`.
- Name units in identifiers: `timeoutSeconds`, `retryCount`, `frameBytes`,
  `maxFrameBytes`, `heartbeatIntervalSeconds`.
- Protocol constants are `SCREAMING_SNAKE_CASE` only for module-level wire
  values.

## C# and WinForms

- Use file-scoped namespaces, nullable reference types, and implicit usings.
- Prefer `record` types for immutable DTOs, protocol messages, and value
  objects. Use `System.Text.Json` with source-generated contexts or an explicit
  stable wire encoder.
- Treat `InitializeComponent` and `*.Designer.cs` as a serialization format.
  Put behavior in the partial class, a presenter, or a service, not in designer
  files.
- `async void` is allowed only for event handlers. Everything else returns
  `Task` or `ValueTask` and accepts a `CancellationToken`.
- Never block the UI thread with `.Result`, `.Wait()`, or `Thread.Sleep`. Use
  thread-safe UI dispatch such as `Control.InvokeAsync` (preferred) or
  `Control.Invoke`, or `Progress<T>` for UI-thread continuations.
- Dispose controls, timers, sockets, cancellation sources, and subscriptions.
  WinForms does not garbage-collect native handles for you.
- Keep forms presentational. Stock arithmetic, receipt creation, sync, and
  conflict rules live in application services, presenters, or domain code.
- No static service locator. Prefer constructor injection and explicit
  composition in `Program.cs`.
- Keep methods short and focused. Do not add XML doc comments; use a short
  plain comment only for a non-obvious invariant.

## Networking and sync

### Transport

- Implement the protocol directly on TCP sockets. Never add SignalR, gRPC,
  built-in WebSocket, or RPC code-generation libraries.
- Follow the `GOAL.md` wire protocol: every message is a single-line UTF-8 JSON
  envelope `{"type":"...","payload":{...}}` terminated by `\n`. Read sockets
  into line-buffered frames and reject oversized or malformed frames.
- Message types are fixed by `GOAL.md`: `PING`/`PONG`, `SYNC_ALL_REQ`/
  `SYNC_ALL_RES`, `TX_INVENTORY`, `UPDATE_NAME`, `ACK`, `CONFLICT_NAME`, and
  `BROADCAST_UPDATE`.
- Use signed `delta` integers in `TX_INVENTORY`, never absolute stock values.
  `UPDATE_NAME` carries `base_version`; a mismatch returns `CONFLICT_NAME`.
- The server binds `0.0.0.0` on a configurable port (default 9000), never
  `127.0.0.1`. The client configures server LAN IPv4, port, and unique
  `BranchId` via `config.json` or the UI and never hardcodes localhost.
- Never trust client-supplied identity, stock totals, or membership without
  validating it on the server.
- All network and sync work runs asynchronously with cancellation and
  reconnect backoff. A dead connection must not freeze the UI.
- Detect network loss within 5 seconds using the `PING`/`PONG` heartbeat and
  timeouts. Reconnect automatically.

### Offline queue and idempotency

- Every sale, receipt, or stock edit gets a stable client-generated unique id
  and idempotency key before it is acknowledged to the user.
- Persist pending operations to disk before returning success to the UI. The
  queue must survive a process kill (Task Manager) and a mid-sync network cut.
- Track delivery state on disk. Flush the outbox in FIFO order and mark an
  item synced only after an `ACK` with matching `tx_id`.
- The server deduplicates by `tx_id` with a unique constraint or transaction
  (`Transactions.tx_id` primary key), so retries return `ACK` with the same
  result and never create duplicates.

### Conflict and merge rules

- Stock changes travel as signed delta operations, not absolute overwrite
  values, so concurrent offline decrements compose (45 - 5 - 3 = 37).
- Concurrent field edits that cannot merge mechanically (for example the D4
  rename conflict) must be detected. The server returns `CONFLICT_NAME` when
  `UPDATE_NAME` has a stale `base_version`. Either show a choice dialog to the
  user or apply a documented published rule and write an audit trace. Never
  silently pick one side with no record.
- The published conflict rules live in `CODING_CONVENTION.md`, `CODEBASE.md`,
  or an ADR and are explained during the demo.
- The server is the source of truth for committed state. Live updates reach
  connected peers within 2 seconds.
- A fresh client loads a consistent snapshot plus catch-up deltas without
  blocking other connected clients.
- Persist server state in a real database with transactions and constraints;
  never fake persistence with an in-memory collection.

### Testing

- Write a failing test before implementing behavior. A bug fix starts with a
  regression test.
- Use xUnit for domain, protocol, outbox, idempotency, conflict, and sync
  tests. Cover failure paths: duplicate delivery, mid-sync cut, process-kill
  persistence, concurrent stock deltas, rename conflicts, and empty-client
  bootstrap.
- Never weaken an assertion to make a test pass.

## Git and evidence

- Use Conventional Commits: `<type>(<scope>): <subject>`, imperative
  lower-case subject, 72 characters or fewer, no emojis.
- Suggested scopes: `client`, `server`, `protocol`, `sync`, `db`, `domain`,
  `tests`, `docs`, `agents`, `tooling`, `ci`.
- One atomic outcome per commit. Do not mix formatting with behavior.
- Every member commits their own work to satisfy the assignment requirement.
- No secrets, connection strings, or tokens in the repository.
- No emojis in code, comments, UI, docs, commits, or logs.
- A gate is not passed until the command output is visible and recorded.
