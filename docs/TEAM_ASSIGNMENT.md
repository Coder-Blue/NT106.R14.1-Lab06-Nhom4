# Team assignment table

Lab 06 - De A - Offline inventory (NT106.R14.1 - Nhom 4).

| Member | Repository identity | Role | Owned implementation |
| --- | --- | --- | --- |
| Member 1 | Nguyen Quang Thang (`mewkn18`) | F1 - Backend server and DB | `Server/`, `Shared/`, SQLite schema, delta math, idempotency, rename version checks, broadcasts (`docs/server.md`) |
| Member 2 | Noah Tran (`Coder-Blue`) | F2 - Client core, persistence, sync engine, integration | `Client/`, durable outbox, raw TCP client/heartbeat/reconnect, FIFO ACK retry, conflict event, integration/refactor, tests setup |
| Member 3 | `huynhnamen` | F3 - WinForms UI and conflict resolution | `Forms/`, `Models/`, UI service seam, Vietnamese copy, DataGridView, conflict dialog, UI tests |

Supporting evidence:

- Commit history contains commits from all three repository identities:
  `mewkn18` / Nguyen Quang Thang (`c3a5d6e`, `75bb02b`, `562d4e4`),
  `huynhnamen` (`c6f45ae`), and `Coder-Blue` / Noah Tran.
- PRs #3 (F1), #4 (F3), #5 (F2) were reviewed, integrated, and merged into `main`.
- Shared integration/adapter (`Services/SyncEngineInventoryClientService.cs`),
  server tests (`tests/Server.Tests/`), and final review fixes were completed
  during integration by F2 with admin merge.
