# AGENTS.md

`NT106.R14.1-Lab06-Nhom4` implements Lab 06, De A - Offline inventory: a
multi-branch retail desktop app that keeps selling while disconnected and
reconciles stock with a central server over raw TCP sockets.

The repository is the source of truth for the implementation. `TARGET.md`
records the assignment brief extracted from `DeA - LTMCB.pdf`. `GOAL.md`
records the group's binding technical specification: LAN deployment, the
newline-delimited JSON TCP protocol, message types, team division F1-F3, and
D1-D7 acceptance criteria. `CODEBASE.md` describes what exists today. When they
disagree, fix the code or write an ADR; do not quietly rewrite the brief or
specification.

## Current state

- Root .NET 10 WinForms project now runs `FormLogin` -> `FormMain` via
  `Program.cs`, `Forms/`, `Models/`, and `Services/`; the real adapter
  `SyncEngineInventoryClientService` wires the UI to the F2 sync engine.
- F2 client backend exists in `Client/` (`Models.cs`, `LocalStore.cs`,
  `TcpSyncClient.cs`, `SyncEngine.cs` plus partial files) behind namespace
  `NT106.R14._1_Lab06_Nhom4.Client`, with 55 xUnit tests in
  `tests/ClientCore.Tests/`. Contract and wiring guide live in
  `docs/adr/0001-client-sync-engine.md` and `docs/CLIENT_INTEGRATION.md`.
- F1 server exists in `Server/` with SQLite persistence and shared protocol in
  `Shared/`, binding `0.0.0.0:9000`; `docs/server.md` records run steps.
- F3 WinForms tests live in `tests/NT106.R14.1-Lab06-Nhom4.Tests/` (16 tests);
  server/integration tests live in `tests/Server.Tests/` (3 tests).
- Physical multi-machine LAN demo remains a manual acceptance step; see
  `docs/VERIFICATION.md` for recorded real-server/two-client evidence and gaps.
- `GOAL.md` defines the binding protocol and LAN deployment spec: newline
  delimited UTF-8 JSON frames, server binding `0.0.0.0:9000`, configurable
  client server IP/port/BranchId, message types, and team division F1-F3.
- Managed skills live in `.agents/skills/` and are pinned in `skills-lock.json`.
- Multi-agent definitions, runtime configs, and Graphify wiring are installed.

## Stack and constraints

- Client: .NET 10, C# 14, Windows Forms. This is mandatory.
- Server: language is open per the brief, but it MUST use a real database and
  is decided with the architect in an ADR.
- Transport: custom protocol over raw TCP sockets only. Every message is a
  single-line UTF-8 JSON envelope (`{"type":"...","payload":{...}}`) terminated
  by `\n` per `GOAL.md`. Never add SignalR, gRPC, built-in WebSocket, or RPC
  code-generation libraries.
- LAN deployment: the server binds `0.0.0.0` on a configurable port (default
  9000), never `127.0.0.1`. The client never hardcodes `127.0.0.1`; it accepts
  server LAN IPv4, port, and unique `BranchId` via `config.json` or the UI.
- Client storage: durable on-disk local state and outbox. The pending queue
  must survive a process kill (scenario D7).
- Server storage: a real database with transactions and uniqueness
  constraints for idempotency. No in-memory-only fake.
- Tests: xUnit for the client and any .NET server code, plus integration tests
  covering scenarios D1-D7. No test project exists yet.
- Agent context: Graphify and shared skills in `.agents/skills/`.

## Commands

Run repository tooling from the root:

| Task                    | Command                                                        |
| ----------------------- | -------------------------------------------------------------- |
| Build client            | `dotnet build NT106.R14.1-Lab06-Nhom4.csproj`                  |
| Run client              | `dotnet run --project NT106.R14.1-Lab06-Nhom4.csproj`          |
| Format solution         | `dotnet format NT106.R14.1-Lab06-Nhom4.slnx`                   |
| Verify formatting       | `dotnet format NT106.R14.1-Lab06-Nhom4.slnx --verify-no-changes` |
| Test                    | `dotnet test NT106.R14.1-Lab06-Nhom4.slnx`                     |
| Refresh Graphify graph  | `graphify update .`                                            |
| Query Graphify graph    | `graphify query "<question>"`                                  |

## Target architecture

The exact layout and server language are decided by the architect and recorded
in `CODEBASE.md` or `docs/adr/`. Keep these boundaries:

- Domain rules (stock arithmetic, receipt state, conflict policies) stay pure
  and free of sockets, UI controls, and database handles.
- The WinForms client renders state and delegates rules to application or
  presenter layers.
- The sync layer owns the newline-delimited JSON codec (`PING`/`PONG`,
  `SYNC_ALL_REQ`/`SYNC_ALL_RES`, `TX_INVENTORY`, `UPDATE_NAME`, `ACK`,
  `CONFLICT_NAME`, `BROADCAST_UPDATE`), reconnection, presence, the durable
  outbox, idempotency keys, and conflict resolution.
- The server owns authoritative state, validates every inbound frame, and
  persists committed effects to the real database (`Products`, `Transactions`
  with `tx_id` primary key for idempotency, delta math `qty = qty + delta`,
  version check for renames, and broadcasts).
- Dependency direction stays one-way: UI -> application -> domain, and
  infrastructure adapters depend inward.

## Non-negotiable rules

- **Offline-first selling.** Sales, stock edits, and receipts must work while
  disconnected. The UI must not block on the network.
- **No lost or duplicated receipts.** Every receipt has a stable unique id and
  idempotency key persisted before the UI acknowledges it. Delivery is
  at-least-once; the server deduplicates so the effect is exactly-once.
- **Stock merges as deltas.** Concurrent offline stock changes merge as signed
  operations, not absolute overwrites, so D3 lands on 37. Absolute
  last-write-wins is only allowed for fields where the architect documents the
  rule, and never silently for conflicting renames.
- **Rename conflicts are visible.** Scenario D4 must either prompt the user or
  apply a published documented rule with an audit trace. Never silently pick a
  side.
- **Durable outbox.** Pending operations are stored on disk before being
  reported as saved and survive Task Manager kill or mid-sync disconnects.
- **Fresh client bootstrap.** A brand-new client downloads a full snapshot and
  catches up without blocking other connected clients (D6).
- **Presence and propagation.** Offline detection appears within 5 seconds of
  a network cut; online edits propagate to peers within 2 seconds; reconnects
  happen automatically with backoff.
- **Raw TCP only.** No SignalR, gRPC, WebSocket libraries, or RPC codegen.
  Follow the `GOAL.md` wire contract: single-line UTF-8 JSON per `\n` frame,
  signed `delta` in `TX_INVENTORY`, `base_version` in `UPDATE_NAME`, and
  `CONFLICT_NAME` on version mismatch.
- **Real LAN deployment.** Server binds `0.0.0.0` on port 9000 by default;
  client server address, port, and BranchId are configurable and never
  hardcoded to localhost.
- **Real database on the server.** The server never fakes persistence with
  memory alone. `Transactions.tx_id` is the idempotency key and primary key.
- **Team division F1-F3.** Follow the ownership split in `GOAL.md`: F1 backend
  server and DB, F2 client core, disk persistence, and sync engine, F3 WinForms
  UI and conflict resolution.
- **Tests before implementation.** Always write a failing test before
  implementing anything. A bug fix starts with a regression test.
- **Vietnamese user copy.** Every user-facing string is Vietnamese. Code,
  identifiers, comments, tests, docs, and commits are English.
- **No emojis.** Not in code, comments, UI, docs, commits, or logs.
- **No secrets in the repository.** Connection strings, credentials, and keys
  live in environment variables or local config that is gitignored.
- **File budget.** No owned `.cs`, `.md`, or `.json` file over 500 lines.
- **Minimal comments.** Use a short plain comment only for a non-obvious
  invariant or protocol constraint. Do not add XML doc comments.
- **Evidence.** A gate is not passed until the command output is visible.
  Record the exact commands and output in the pull request or verification
  document.

## Multi-agent workflow

The canonical roster, ownership map, and dispatch template live in
`AGENT_DIRECTORY.md`. Every agent reads `AGENTS.md`, `TARGET.md`, `GOAL.md`,
`CODEBASE.md`, and `CODING_CONVENTION.md` before changing code. The sequence is:

```text
architecture -> implementation -> integration -> independent review -> merge
```

The reviewer must be a different agent instance from the author. The reviewer
checks every scenario in `TARGET.md` and records the commands and output in the
pull request. Do not self-approve.

Runtime definitions are mirrored:

- OpenCode: `.opencode/agents/`
- Codex: `.codex/agents/`
- Antigravity and shared runtimes: `.agents/agents/`

## Skills

Load the skill before starting work it owns. The routing table in
`AGENT_DIRECTORY.md` and the inventory in `SKILL.md` are authoritative.

Non-negotiable routing:

1. Run `graphify query "<question>"` before the first grep or source read for a
   codebase question when `graphify-out/graph.json` exists.
2. Load `winforms-expert` and `modern-csharp` before editing the Windows client.
3. Load `codebase-design` before designing module boundaries or interfaces, and
   `improve-codebase-architecture` before architecture refactors or audits.
4. Use `graphify update .` after modifying code files.
5. Do not install, update, or vendor a skill inside a feature branch. Skill
   changes travel in their own change with provenance in `skills-lock.json`.

## graphify

This project has a Graphify knowledge graph at `graphify-out/`. The directory
is generated locally and ignored by Git. Rebuild it after code changes; do not
commit the cache or generated HTML.

When the user types `/graphify` in OpenCode or `$graphify` in Codex, use the
installed Graphify skill or instructions before doing anything else.

Rules:

- When `graphify-out/graph.json` exists, run `graphify query "<question>"`
  before the first grep, search, or source-file read for a codebase question.
- Use `graphify path "<A>" "<B>"` for relationships and
  `graphify explain "<concept>"` for focused concepts.
- If `graphify-out/wiki/index.md` exists, navigate it instead of reading raw
  files.
- Read `graphify-out/GRAPH_REPORT.md` only for broad architecture review or
  when query, path, and explain do not surface enough context.
- After modifying code files, run `graphify update .` (AST-only, no API cost).

Runtime wiring:

- OpenCode reads `.opencode/plugins/graphify.js`,
  `.opencode/skills/graphify/`, and the graphify MCP entry in
  `.opencode/opencode.json`.
- Codex reads `.codex/hooks.json`, `.codex/skills/graphify/`, and this
  `AGENTS.md` section. Use `$graphify .`, not `/graphify .`.
- Antigravity reads `.agents/rules/graphify.md`,
  `.agents/workflows/graphify.md`, and `.agents/mcp_config.json`.
