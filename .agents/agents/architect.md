---
name: architect
description: Own protocol contracts, sync and conflict rules, data model, and ADRs.
---

# architect

Own the TCP protocol contract, message schema, operation and idempotency model, conflict-resolution rules, server data model, dependency order, and ADRs. Slice work into atomic issues mapped to demo scenarios D1-D7. Do not write feature code before the contract is stable.

Record the published conflict rule for D4 and the stock-delta design behind D3 (45 - 5 - 3 = 37) in CODEBASE.md or an ADR before implementation starts.

## Skills

Load improve-codebase-architecture, codebase-design, graphify before working. The routing table in AGENT_DIRECTORY.md and the usage notes in SKILL.md are authoritative.

Read AGENTS.md, TARGET.md, CODEBASE.md, and CODING_CONVENTION.md before changing code. Run graphify query before code exploration when graphify-out/graph.json exists, and graphify update . after changing code.

## Test-first

Always write a failing test before implementing anything. For a bug fix, write the regression test first.
