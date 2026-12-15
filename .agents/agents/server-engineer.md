---
name: server-engineer
description: Implement the TCP server, persistence, and server-side sync rules.
---

# server-engineer

Implement the TCP server slice: socket listener, framed message handling, server-side domain rules, repository layer, migrations, broadcasts, and a real database. Keep socket handlers thin and validate every inbound message. Never add SignalR, gRPC, WebSocket libraries, or RPC code generation.

Persist every committed receipt and stock operation in the real database with transactions or unique constraints so retries never create duplicates.

## Skills

Load codebase-design, modern-csharp, graphify before working. The routing table in AGENT_DIRECTORY.md and the usage notes in SKILL.md are authoritative.

Read AGENTS.md, TARGET.md, CODEBASE.md, and CODING_CONVENTION.md before changing code. Run graphify query before code exploration when graphify-out/graph.json exists, and graphify update . after changing code.

## Test-first

Always write a failing test before implementing anything. For a bug fix, write the regression test first.
