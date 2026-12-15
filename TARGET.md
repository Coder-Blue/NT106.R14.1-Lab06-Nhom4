# TARGET.md

This file records the assignment brief extracted from `DeA - LTMCB.pdf`
(NT106.R14.1, Lab 06, De A - Offline inventory). `GOAL.md` records the group's
binding technical specification derived from this brief: protocol, LAN
deployment, message types, and team division. It is not a description of what
is implemented. `CODEBASE.md` records the code that exists.

Source extraction used:

```powershell
uv run --with pypdf python -c "from pypdf import PdfReader; ..."
```

## Assignment

- Course: NT106.R14.1 - Basic Network Programming, Lab 06.
- Duration: 120 minutes.
- Format: team up to 5 people, one shared program, submit the Git link with all
  source plus a live demo and code explanation.
- Title: De A - Offline inventory ("Kho hang ngoai tuyen"). When the network
  drops, the program must still sell, and when the network returns, the numbers
  must be right.

## Hard constraints

| Area       | Requirement                                                                                                                             |
| ---------- | --------------------------------------------------------------------------------------------------------------------------------------- |
| Client     | Desktop C# app on .NET using Windows Forms (mandatory).                                                                                 |
| Server     | Any language, GUI optional, MUST connect to a real database.                                                                            |
| Network    | Self-written on TCP sockets. No SignalR, gRPC, built-in WebSocket, or RPC code-generation libraries.                                    |
| Demo       | Server and clients run on different machines on the same network. At least 2 clients run concurrently.                                  |
| AI tools   | Allowed freely, no declaration required.                                                                                                |
| Source     | Managed by Git, with commits from all members.                                                                                          |
| Submission | Git repository with full commit history from all members: source code plus live demo.                                                  |
| Assignment | Task assignment table (who does which part), submitted after the demo, cannot be edited after the practical session ends.               |

## Problem

A retail chain has multiple branches. Each branch uses a desktop application to
receive stock, sell, and view inventory. The source data lives on a server at
the central office. The network from branch to center is unreliable: it drops
for a few minutes, sometimes for half an hour.

The owner's requirements:

- When disconnected, staff must still be able to sell.
- When the network reconnects, inventory on the server and at every branch must
  match.
- Never lose a receipt.
- Never duplicate a receipt.
- Never silently overwrite another branch's work.
- The hard part: two branches edit the same item while one is offline, and on
  reconnect the design must decide who wins and why.

## Demo scenarios

| ID  | Name                        | What the student does                                                                                                                                                                 | Required result                                                                                                                                                                                                                     |
| --- | --------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| D1  | Basic propagation           | Open clients A and B, both online. On A, edit stock of SKU-100 from 50 to 45.                                                                                                         | Within 2 seconds B automatically shows 45 without refresh. Both show online status.                                                                                                                                                 |
| D2  | Network cut                 | Disable the network card of the machine running A (or unplug the cable). Do nothing in the program.                                                                                    | Within 5 seconds A clearly switches to offline state. A still allows data edits. B is unaffected.                                                                                                                                  |
| D3  | Both sides decrement stock  | A is offline: sell 5 units of SKU-100. On B (still online): sell 3 units of SKU-100. Re-enable A's network card and wait for sync.                                                     | Final SKU-100 stock is 37 on A, B, and in the database. Not 40, not 42. A member (F3) explains on the spot why the group design produces 37.                                                                                         |
| D4  | Both sides rename           | Disconnect A. On A rename SKU-100 to "But bi xanh". On B rename the same item to "But bi xanh Thien Long". Reconnect A.                                                                 | The program detects a conflict and handles it per the group's published rule: show a dialog for the user to choose, or apply a documented rule and record a trace. Never silently pick one side with no notice.                       |
| D5  | Cut mid-sync                | Disconnect A. Create 20 issue receipts of 1 unit each on A. Reconnect, cut again after roughly 1 second, reconnect. Repeat this cut-reconnect cycle 3 times.                           | Exactly 20 receipts reach the server, no missing and no duplicates. The lecturer counts receipts directly in the database. UI numbers on A match the database query.                                                                 |
| D6  | Third client never synced   | Open client C on another machine that has never run, with empty local data. Sign in.                                                                                                  | C automatically loads all data and shows exactly the numbers A and B show. While C is loading, A and B remain usable normally.                                                                                                        |
| D7  | Kill app with pending queue | Disconnect A, create 5 receipts, then kill A via Task Manager. Reopen A and connect the network.                                                                                      | The 5 receipts are still in the queue after restart and are sent completely. The queue must live on disk, not only in memory.                                                                                                        |

For D3, the expected 37 assumes the count starts from the 45 established in D1:
45 - 5 - 3 = 37. The design must merge stock changes as deltas rather than
overwrite with a stale absolute value.

## Important notes from the brief

- The server and clients must be on separate machines on the same network.
  Running everything on one machine makes a network cut impossible and removes
  the meaning of all seven scenarios.
- The repository must contain commits from every member; a single-author
  history is graded as one-person work.
- The assignment table is fixed after the session and cannot be edited later.
