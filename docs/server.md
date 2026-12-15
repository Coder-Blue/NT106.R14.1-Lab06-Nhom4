# Server (F1)

C# console server in `Server/`, SQLite database, protocol code shared with the
client through `Shared/`.

## Run

```powershell
dotnet run --project Server -- 9000 inventory.db
```

Both arguments are optional (defaults: port `9000`, `inventory.db` in the
current folder). On start the server prints the database path and the LAN
addresses clients should use. It binds `0.0.0.0`.

Firewall (run once as Administrator on the server machine):

```powershell
New-NetFirewallRule -DisplayName "Lab06 Server" -Direction Inbound -Protocol TCP -LocalPort 9000 -Action Allow
```

A fresh database is seeded with `SKU-100 "But bi" 50`, `SKU-200 "Vo o li" 100`,
`SKU-300 "Thuoc ke" 30`, all at version 1. Delete `inventory.db*` to reset.

## Database

| Table          | Purpose                                                                                  |
| -------------- | ---------------------------------------------------------------------------------------- |
| `Products`     | `sku` PK, `name`, `qty`, `version` (version counts renames only).                        |
| `Transactions` | `tx_id` PK; every `TX_INVENTORY` and `UPDATE_NAME`, with `status` `APPLIED` or `CONFLICT`. |
| `ConflictLog`  | Audit trail for every rejected rename (D4).                                               |

D5 count query:

```sql
SELECT COUNT(*) FROM Transactions WHERE type = 'TX_INVENTORY' AND branch_id = 'BRANCH_A';
```

## Behaviour the client must rely on

These fill gaps in `GOAL.md`.

- `ACK.status` is one of:
  - `OK`: applied now.
  - `DUPLICATE`: this `tx_id` was applied before; nothing changed.
  - `REJECTED`: invalid (unknown sku, delta 0, missing field); `reason` explains.
  The client removes the item from the outbox on all three.
- `CONFLICT_NAME` is also a final answer: remove the item from the outbox. The
  conflicting `tx_id` is stored, so a resend returns the same `CONFLICT_NAME`
  and never applies late.
- Conflict rule: a rename applies only when `base_version` equals the server
  `version`; then `version` increases by 1. Renaming to the current name is
  `OK` with no change. On mismatch the server changes nothing, writes
  `ConflictLog`, and answers `CONFLICT_NAME`. To keep its own name, the client
  sends a new `UPDATE_NAME` with a new `tx_id` and `base_version =
  server_version`.
- Order per connection: `ACK` always arrives before the `BROADCAST_UPDATE` it
  caused. `BROADCAST_UPDATE` goes to every client, including the sender.
  Displayed stock = `qty` from the server + sum of `delta` still waiting in the
  outbox.
- `SYNC_ALL_RES` is built under the same lock as writes, so a later broadcast
  is always newer than the snapshot.
- Heartbeat: the server closes a connection after 10 s without any frame. The
  client must send `PING` about every 1 s.
- Stock may go negative (sales made offline cannot be blocked).
