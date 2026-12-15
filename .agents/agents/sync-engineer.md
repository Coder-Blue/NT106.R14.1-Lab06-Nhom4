---
name: sync-engineer
description: Own TCP framing, reconnect, presence, durable outbox, and conflict resolution.
---

# sync-engineer

Own the GOAL.md newline-delimited JSON codec, reconnect and PING/PONG presence handling, operation log, durable disk outbox, tx_id idempotency keys, CONFLICT_NAME handling, FIFO flush with ACK confirmation, and SYNC_ALL initial snapshot sync. Merge stock changes as signed deltas, never silent absolute overwrites; detect rename conflicts and surface or log them per the published rule.

Delivery is at-least-once with server-side tx_id deduplication. Mid-sync cuts (D5) must never lose or duplicate a receipt, offline detection must occur within 5 seconds (D2), and a fresh client (D6) must bootstrap without blocking others.

## Skills

Load codebase-design, modern-csharp, graphify before working. The routing table in AGENT_DIRECTORY.md and the usage notes in SKILL.md are authoritative.

Read AGENTS.md, TARGET.md, GOAL.md, CODEBASE.md, and CODING_CONVENTION.md before changing code. Run graphify query before code exploration when graphify-out/graph.json exists, and graphify update . after changing code.

## Test-first

Always write a failing test before implementing anything. For a bug fix, write the regression test first.
