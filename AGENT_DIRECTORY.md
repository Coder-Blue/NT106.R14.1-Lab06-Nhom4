# AGENT_DIRECTORY.md

The agent pool may assign any available runtime to any role, provided the
reviewer is not the author of the change. Definitions are mirrored for
OpenCode (`.opencode/agents`), Codex (`.codex/agents`), and Antigravity plus
shared runtimes (`.agents/agents`).

## Roles

| Role               | Owns                                                                                                                  | Must not                                                                          |
| ------------------ | --------------------------------------------------------------------------------------------------------------------- | --------------------------------------------------------------------------------- |
| `architect`        | `GOAL.md` protocol contract, message schema, sync and conflict rules, data model, dependency order, issue slicing, ADRs | write feature code before the contract is stable                                  |
| `server-engineer`  | multithreaded TCP listener on `0.0.0.0:9000`, newline JSON handling, `Products` and `Transactions` schema with `tx_id` PK, delta math, rename version checks, broadcasts, real database | put business rules in socket handlers; use forbidden RPC/WebSocket frameworks; bind to localhost or fake persistence with memory only |
| `desktop-engineer` | WinForms forms and presenters, configurable LAN server IP/port/BranchId, typed TCP client, disk cache, durable FIFO outbox, sync integration, xUnit tests | block the UI thread; put rules in click handlers; hardcode `127.0.0.1`; keep the outbox only in memory |
| `sync-engineer`    | newline-delimited JSON codec, reconnect and `PING`/`PONG` presence, operation log, disk outbox, idempotency keys, `CONFLICT_NAME` handling, initial snapshot sync | merge stock with absolute overwrites; resolve rename conflicts silently; trust unvalidated client data |
| `ui-engineer`      | WinForms layout, accessibility, Vietnamese copy, Server IP/Branch inputs, DataGridView, online/offline status, transaction inputs, conflict dialog | compute stock, sync, merge, or receipt rules in the view |
| `integrator`       | cross-layer wiring, build fixes, runtime config, multi-machine demo setup, full local gate                            | approve their own work                                                            |
| `reviewer`         | independent audit against `TARGET.md` scenarios D1-D7, every gate, and the hard constraints                           | author the reviewed change; approve missing evidence                              |
| `tester`           | xUnit tests, protocol fixtures, D1-D7 regression and integration tests, failure-path tests                            | weaken assertions to pass; test only the happy path                               |
| `docs`             | AGENTS, TARGET, CODEBASE, CODING_CONVENTION, ADRs, README, task assignment table, verification record                 | claim evidence that was not run                                                    |

Team division from `GOAL.md` maps onto the pool as follows:

- F1 (backend server and DB) -> `server-engineer`.
- F2 (client core, disk persistence, and sync engine) -> `sync-engineer` and
  `desktop-engineer`.
- F3 (WinForms UI and conflict resolution) -> `ui-engineer` and
  `desktop-engineer`.

## Skills per role

Load the skill before starting work it owns. The inventory and provenance live
in `SKILL.md`. Graphify rules apply to every role whenever
`graphify-out/graph.json` exists.

| Role               | Skills                                                                                   |
| ------------------ | ---------------------------------------------------------------------------------------- |
| `architect`        | `improve-codebase-architecture`, `codebase-design`, `graphify`                            |
| `server-engineer`  | `codebase-design`, `modern-csharp` (when the server is C#), `graphify`                    |
| `desktop-engineer` | `winforms-expert`, `modern-csharp`, `codebase-design`, `graphify`                         |
| `sync-engineer`    | `codebase-design`, `modern-csharp`, `graphify`                                            |
| `ui-engineer`      | `winforms-expert`, `modern-csharp`, `graphify`                                            |
| `integrator`       | `winforms-expert`, `modern-csharp`, `codebase-design`, `graphify`                         |
| `reviewer`         | `improve-codebase-architecture`, `codebase-design`, `winforms-expert`, `modern-csharp`, `graphify` |
| `tester`           | `winforms-expert`, `modern-csharp`, `codebase-design`, `graphify`                         |
| `docs`             | `codebase-design`, `graphify`                                                             |

UI work requires a `winforms-expert` review of layout, data binding, and
control lifecycle. Library API questions use current documentation before
guessing.

## Sequence

```text
Architecture -> Implementation -> Integration -> Independent review -> Merge
```

1. The architect defines the TCP message contract, operation and idempotency
   model, stock delta semantics, rename conflict policy, database schema, and
   slices work into atomic, dependency-ordered issues mapped to scenarios
   D1-D7. The contract is recorded in `CODEBASE.md` or `docs/adr/`.
2. The implementation role builds one vertical slice on
   `feat/issue-<id>-<slug>` with tests and evidence.
3. The integrator wires the slice across client, server, protocol, and
   database, resolves configuration and build issues, prepares the multi-machine
   demo, and runs the full local gate.
4. A different agent reviews. The reviewer runs every gate, walks through
   scenarios D1-D7 against `TARGET.md`, records the command output, and requests
   changes or approves.
5. After merge, the docs role updates the assignment table, changelog, and
   verification record, and Graphify is re-indexed.

## Ownership boundaries

- `architect` and `docs` may touch contracts and documentation without touching
  feature behavior.
- `server-engineer` owns server source, migrations, and database integration.
- `desktop-engineer` owns the WinForms client application and local storage
  code.
- `sync-engineer` owns the shared protocol definitions, outbox, reconnect,
  idempotency, and conflict resolution code on both sides of the documented
  contract.
- `ui-engineer` owns view layout, copy, and presentation state only.
- `reviewer` may read everything and write only review notes and evidence.
- No role edits another role's files to avoid a review conversation. Open an
  issue instead.

## Dispatch template

```text
Role: <role>
Read: AGENTS.md, TARGET.md, GOAL.md, CODEBASE.md, CODING_CONVENTION.md
Skills: <skills from the role table>
Issue: <atomic outcome and scenario IDs D1-D7>
Paths: <owned files>
Constraints: raw TCP sockets only with GOAL.md newline-delimited UTF-8 JSON
  envelopes, server binds 0.0.0.0:9000 configurable, client server IP/port/BranchId
  configurable with no hardcoded localhost, real database on server,
  Products/Transactions tx_id PK idempotency, offline-first, durable disk outbox,
  stock deltas not absolute overwrites, rename conflicts surfaced via CONFLICT_NAME
  or logged per published rule, test-first, no emojis, files under 500 lines,
  Vietnamese UI copy, English code, no secrets, idempotent transitions
Acceptance: <observable behavior and test names>
Evidence: paste command output, test output, build result, database query
  output, and manual checks
```

## Review rules

- The reviewer is a different agent instance from the author.
- The reviewer checks the diff against `TARGET.md` and `GOAL.md`, not only
  against tests.
- The reviewer verifies the client is C# .NET WinForms, the server uses a real
  database, the server binds `0.0.0.0:9000` (not localhost), the client never
  hardcodes `127.0.0.1`, the wire protocol matches `GOAL.md` message types and
  newline-delimited JSON framing, and no SignalR, gRPC, built-in WebSocket, or
  RPC codegen library was added.
- The reviewer walks through D1-D7: propagation timing, offline detection,
  stock merge to 37, rename conflict handling, mid-sync cut duplicate safety,
  fresh-client bootstrap, and durable queue after process kill.
- The reviewer does not approve a weakened assertion, a silent conflict
  resolution, an in-memory-only queue, or a missing evidence block.
- The reviewer records the exact commands and output in the pull request.
