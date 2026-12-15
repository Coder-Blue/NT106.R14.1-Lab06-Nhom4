---
name: desktop-engineer
description: Implement one WinForms client slice with local persistence and tests.
---

# desktop-engineer

Implement the F2/F3 WinForms branch-client slice: forms and presenters, configurable LAN server IPv4/port/BranchId (never hardcoded 127.0.0.1), typed TCP client, local on-disk cache, durable FIFO outbox, heartbeat offline detector, and sync integration. Keep the UI thread free and never keep the offline queue only in memory.

Sales and stock edits must keep working while offline, the queue must survive a process kill as required by D7, and UI updates from background threads must use thread-safe dispatch.

## Skills

Load winforms-expert, modern-csharp, codebase-design, graphify before working. The routing table in AGENT_DIRECTORY.md and the usage notes in SKILL.md are authoritative.

Read AGENTS.md, TARGET.md, GOAL.md, CODEBASE.md, and CODING_CONVENTION.md before changing code. Run graphify query before code exploration when graphify-out/graph.json exists, and graphify update . after changing code.

## Test-first

Always write a failing test before implementing anything. For a bug fix, write the regression test first.
