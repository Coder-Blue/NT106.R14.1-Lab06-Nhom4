# CODEBASE.md

This document maps the repository as it exists and the boundaries future
slices must preserve. `TARGET.md` records the assignment brief; `GOAL.md`
records the binding protocol, LAN deployment, and team-division specification;
this file records the implementation.

## Current state

- Root project `NT106.R14.1-Lab06-Nhom4.csproj` targets `net10.0-windows`:
  - `Program.cs` configures WinForms and runs `Form1`.
  - `Form1.cs`, `Form1.Designer.cs`, and `Form1.resx` remain the default empty
    form; F3 has not wired the UI yet.
  - `NT106.R14.1-Lab06-Nhom4.slnx` references the root project and
    `tests/ClientCore.Tests/ClientCore.Tests.csproj`.
- F2 client backend exists in `Client/` under namespace
  `NT106.R14._1_Lab06_Nhom4.Client`:
  - `Models.cs`: `ClientConfig`, `Product`, `OutboxItem`, `TcpEnvelope`,
    `NameConflict`, protocol constants and wire payloads.
  - `LocalStore.cs`: atomic `products.json` and FIFO `outbox.json` persistence
    with locked state and `AppDomain.CurrentDomain.BaseDirectory` default.
  - `TcpSyncClient.cs`: raw TCP `TcpClient`, line-delimited UTF-8 without BOM,
    2 s connect timeout, 1.5 s PING heartbeat, 3 s PONG timeout, 2 s reconnect,
    malformed/oversized frame rejection.
  - `SyncEngine.cs` plus `SyncEngine.Messages.cs` and `SyncEngine.Events.cs`:
    optimistic local updates, durable enqueue, FIFO ACK flush with retry of the
    same `TxId`, snapshot/bootstrap, broadcast handling, `CONFLICT_NAME` event,
    ordered event dispatch, and `MockMode`.
- `tests/ClientCore.Tests/` is an xUnit project (55 tests) covering config,
  local store, TCP framing/timing/reconnect/malformed frames, FIFO ACK,
  mid-sync cuts, D1/D3 delta merge to 37, D4 conflict, D6 bootstrap, D7 disk
  reload, MockMode, and non-blocking event handlers.
- `docs/adr/0001-client-sync-engine.md` records the F2 contract and published
  D3/D4 rules; `docs/CLIENT_INTEGRATION.md` is the F3 wiring guide;
  `docs/VERIFICATION.md` records commands and output.
- Server, real database, and end-to-end LAN demo do not exist yet.
- `.editorconfig` sets UTF-8, CRLF line endings, C# formatting, and 2-space
  indentation for project and solution files.
- `.gitignore` excludes PDFs, Visual Studio build output, and local Graphify
  graph data.
- `.agents/skills/` holds the shared managed skill set pinned in
  `skills-lock.json`.
- Agent guidance is installed: `AGENTS.md`, `AGENT_DIRECTORY.md`, `TARGET.md`,
  `GOAL.md`, `CODING_CONVENTION.md`, `SKILL.md`, mirrored role definitions
  under `.agents/agents`, `.codex/agents`, and `.opencode/agents`, plus
  Graphify runtime wiring in `.codex`, `.opencode`, and `.agents`.

## Planned boundaries

Exact project names and the server language are decided by the architect in an
ADR before feature implementation begins. Keep these boundaries regardless of
folder names:

- Client presentation: WinForms forms, controls, and presenters. No business or
  sync rules in click handlers.
- Client application/domain: use cases, stock delta rules, receipt state, and
  conflict policies. Pure and testable without a UI or socket.
- Client infrastructure: local on-disk store, durable outbox, TCP transport
  adapter, and background sync service.
- Server transport: raw TCP listener, framing, connection lifecycle, presence,
  and broadcast.
- Server domain and repositories: validation, idempotency, authorization of
  operations, real database persistence, migrations, and conflict handling.
- Shared protocol: message definitions, versioning, and codec used by both
  sides.

Dependency direction is one-way:

```text
UI -> application -> domain
infrastructure -> application -> domain
server transport -> server domain <- server repositories -> real database
```

Domain code stays pure: no sockets, no UI controls, no database handles, and
no hidden static clock or random source.

## Invariants to preserve

- The WinForms client remains a C# .NET desktop app.
- The server persists to a real database and enforces idempotency
  (`Transactions.tx_id` primary key).
- All networking uses a custom protocol over raw TCP sockets with
  newline-delimited UTF-8 JSON frames from `GOAL.md`.
- The server binds `0.0.0.0` on a configurable port; clients configure server
  LAN address, port, and BranchId without hardcoded localhost.
- The client outbox is durable on disk before the UI reports success.
- Stock operations merge as deltas; rename conflicts are surfaced or logged
  per the published rule.
- Offline mode never blocks selling, and reconnect sync converges all clients
  to the server state.
