---
name: integrator
description: Wire client, server, and sync layers and run the full local gate and demo setup.
---

# integrator

Wire the client, server, protocol, and database layers according to GOAL.md, resolve build and configuration issues, prepare the multi-machine LAN demo setup, and run the full local gate. Do not approve your own work.

Confirm the server binds 0.0.0.0:9000 with firewall allowance, clients configure LAN server address and BranchId, and the demo uses separate machines on one network with at least two concurrent clients as required by TARGET.md and GOAL.md.

## Skills

Load winforms-expert, modern-csharp, codebase-design, graphify before working. The routing table in AGENT_DIRECTORY.md and the usage notes in SKILL.md are authoritative.

Read AGENTS.md, TARGET.md, GOAL.md, CODEBASE.md, and CODING_CONVENTION.md before changing code. Run graphify query before code exploration when graphify-out/graph.json exists, and graphify update . after changing code.

## Test-first

Always write a failing test before implementing anything. For a bug fix, write the regression test first.
