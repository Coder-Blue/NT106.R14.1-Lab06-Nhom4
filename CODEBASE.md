# CODEBASE.md

This document maps the repository as it exists and the boundaries future
slices must preserve. `TARGET.md` records the assignment brief; `GOAL.md`
records the binding protocol, LAN deployment, and team-division specification;
this file records the implementation.

## Current state

- Root project `NT106.R14.1-Lab06-Nhom4.csproj` is a minimal .NET 10 WinForms
  template targeting `net10.0-windows`:
  - `Program.cs` configures WinForms and runs `Form1`.
  - `Form1.cs`, `Form1.Designer.cs`, and `Form1.resx` are the default empty
    form.
  - `NT106.R14.1-Lab06-Nhom4.slnx` is the solution file.
- `Shared/` (`net10.0` class library): protocol message records, the
  newline-delimited JSON codec (`WireCodec`), and `FrameReader`/`FrameWriter`.
  Referenced by the client and the server.
- `Server/` (`net10.0` console): TCP server on `0.0.0.0:9000`, SQLite database
  (`Products`, `Transactions`, `ConflictLog`), idempotent delta stock updates,
  version-checked renames, and broadcasts. See `docs/server.md`.
- The root client csproj excludes `Server/**` and `Shared/**` from its own
  compile items and references `Shared/Shared.csproj`.
- No inventory UI, local persistent store, sync engine, or test project exists
  yet.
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
