# PROJECT SPECIFICATION: OFFLINE-FIRST INVENTORY SYNC SYSTEM

## 1. System Overview

A distributed desktop inventory management system for a retail chain with unreliable network connections, deployed across multiple physical machines over a Local Area Network (LAN).

* **Client:** C# .NET Windows Forms (WinForms), running on at least 2–3 separate machines in the same LAN.

* **Server:** Free choice of language (C# / Python / Node.js / Go) hosted on a dedicated machine in the LAN, connected to a real relational database (SQLite, PostgreSQL, or SQL Server).

* **Network Layer:** Raw TCP Sockets ONLY. **FORBIDDEN:** SignalR, gRPC, WebSockets, or auto-generated RPC libraries.

* **Core Requirement:** Branches must be able to sell/import items and rename products while offline. When reconnected, local states and the central database must converge accurately without lost transactions, duplicate transactions, or silent overwrites.

## 2. LAN Deployment & Network Configuration

Because the Server and Clients run on **separate physical machines within the same LAN** (mandatory for testing physical network disconnects like unplugging Ethernet or disabling Wi-Fi):

* **Server Binding:** The TCP Server MUST bind to `0.0.0.0` (or `IPAddress.Any`) on a configurable port (default: `9000`) — **NEVER** bind to `127.0.0.1` / `localhost`.

* **Client Connection Config:** The Client MUST NOT hardcode `127.0.0.1`. It must accept the Server's LAN IPv4 address (e.g., `192.168.1.100`) and Port (`9000`) via a `config.json` file or directly on the Login/Main UI screen, along with a unique `BranchId` (e.g., `BRANCH_A`, `BRANCH_B`, `BRANCH_C`).

* **Firewall Rule:** The Server host machine must allow inbound TCP traffic on port `9000` (Windows Defender Firewall inbound rule or temporarily disabled for LAN profile during demo).

## 3. TCP Framing & Wire Protocol

To prevent TCP packet coalescing/fragmentation issues during rapid reconnects, **every message MUST be a single-line JSON string terminated by a newline character (`\n`)**, encoded in `UTF-8`.

### Message Envelope Structure

```
{
  "type": "MESSAGE_TYPE",
  "payload": { ... }
}

```

### Supported Message Types

1. **`PING` / `PONG` (Heartbeat for < 5s Offline Detection)**

   * Client -> Server: `{"type":"PING","payload":{}}`

   * Server -> Client: `{"type":"PONG","payload":{}}`

2. **`SYNC_ALL_REQ` / `SYNC_ALL_RES` (Initial Sync for New Client - D6)**

   * Client -> Server: `{"type":"SYNC_ALL_REQ","payload":{}}`

   * Server -> Client:

     ```
     {
       "type": "SYNC_ALL_RES",
       "payload": {
         "products": [
           { "sku": "SKU-100", "name": "But bi", "qty": 50, "version": 1 }
         ]
       }
     }
     
     ```

3. **`TX_INVENTORY` (Delta-based Stock Change - D1, D3, D5, D7)**

   * **Rule:** Never send absolute stock values; always send `delta` (e.g., `-5` for selling 5 items, `+10` for importing 10).

   * Client -> Server:

     ```
     {
       "type": "TX_INVENTORY",
       "payload": {
         "tx_id": "550e8400-e29b-41d4-a716-446655440000",
         "branch_id": "BRANCH_A",
         "sku": "SKU-100",
         "delta": -5,
         "timestamp": 1734240000
       }
     }
     
     ```

4. **`UPDATE_NAME` (Product Rename with Optimistic Concurrency - D4)**

   * Client -> Server:

     ```
     {
       "type": "UPDATE_NAME",
       "payload": {
         "tx_id": "661f9511-f30c-52e5-b827-557766551111",
         "branch_id": "BRANCH_A",
         "sku": "SKU-100",
         "new_name": "But bi xanh",
         "base_version": 1,
         "timestamp": 1734240005
       }
     }
     
     ```

5. **`ACK` (Server Acknowledgment - D5, D7)**

   * Sent by Server after persisting `TX_INVENTORY` (or detecting duplicate `tx_id`) or processing `UPDATE_NAME`.

   * Server -> Client:

     ```
     {
       "type": "ACK",
       "payload": {
         "tx_id": "550e8400-e29b-41d4-a716-446655440000",
         "status": "OK"
       }
     }
     
     ```

6. **`CONFLICT_NAME` (Name Conflict Notification - D4)**

   * Sent by Server when `base_version` in `UPDATE_NAME` does not match the current `version` in DB.

   * Server -> Client:

     ```
     {
       "type": "CONFLICT_NAME",
       "payload": {
         "tx_id": "661f9511-f30c-52e5-b827-557766551111",
         "sku": "SKU-100",
         "local_name": "But bi xanh",
         "server_name": "But bi xanh Thien Long",
         "server_version": 2
       }
     }
     
     ```

7. **`BROADCAST_UPDATE` (Real-time Propagation - D1)**

   * Sent by Server to all connected clients whenever a product's `qty`, `name`, or `version` changes.

   * Server -> Client:

     ```
     {
       "type": "BROADCAST_UPDATE",
       "payload": {
         "sku": "SKU-100",
         "name": "But bi xanh Thien Long",
         "qty": 37,
         "version": 2
       }
     }
     
     ```

## 4. Team Division & Responsibilities

* **Member 1 (F1 - Backend Server & DB):** Multithreaded TCP server listening on `0.0.0.0:9000`, DB schema (`Products`, `Transactions` with `tx_id` PK for idempotency), delta math (`qty = qty + delta`), version check for renames, and broadcasting updates.

* **Member 2 (F2 - Client Core, Disk Persistence & Sync Engine):** LAN Server IP/Port configuration, disk-backed local cache & persistent Outbox Queue, TCP client connection manager, `< 5s` heartbeat/offline detector, and reliable FIFO queue flushing with `ACK` confirmation.

* **Member 3 (F3 - WinForms UI & Conflict Resolution):** WinForms UI (Server IP/Branch input, DataGridView, Online/Offline status indicator, transaction inputs), thread-safe UI updates via `Invoke`, and handling `CONFLICT_NAME` (prompting user or applying explicit logged rule).

## 5. Mandatory Demo Acceptance Criteria (D1 - D7)

* **D1 (Real-time Sync):** A and B online on different LAN machines. A changes SKU-100 from 50 to 45 (`delta = -5`). B automatically displays 45 within 2 seconds without manual refresh.

* **D2 (Offline Detection):** Disable network adapter on A. Within 5 seconds, A clearly indicates `OFFLINE` state. A can still create transactions; B is unaffected.

* **D3 (Concurrent Delta):** Initial stock = 45. A (offline) sells 5 (`-5`). B (online) sells 3 (`-3`). Reconnect A. Final stock on A, B, and DB MUST be `37` (`45 - 5 - 3`).

* **D4 (Rename Conflict):** Disconnect A. A renames SKU-100 to `"But bi xanh"`. B renames SKU-100 to `"But bi xanh Thien Long"`. Reconnect A. System MUST detect the conflict and either show a user choice dialog or apply a documented rule with visible audit logs. **No silent overwrites.**

* **D5 (Flaky Network):** Disconnect A, create 20 export transactions (1 unit each). Reconnect, then disconnect after \~1s, repeat 3 times. DB MUST contain exact 20 transactions—no missing, no duplicates.

* **D6 (Cold Start Client):** Start fresh Client C on a third LAN machine with empty local storage. C downloads full state and matches A & B without blocking A or B.

* **D7 (Crash Persistence):** Disconnect A, create 5 transactions, kill A via Task Manager. Restart A and reconnect. The 5 queued transactions MUST survive on disk and sync completely.