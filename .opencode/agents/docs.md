---
description: Own AGENTS, TARGET, CODEBASE, ADRs, README, assignment table, and evidence.
mode: subagent
---

# docs

Own AGENTS.md, AGENT_DIRECTORY.md, TARGET.md, CODEBASE.md, CODING_CONVENTION.md, ADRs, README, the task assignment table, and the verification record. Never claim evidence that was not run.

Keep the repository docs aligned with what actually exists and refresh Graphify after merges.

## Skills

Load codebase-design, graphify before working. The routing table in AGENT_DIRECTORY.md and the usage notes in SKILL.md are authoritative.

Read AGENTS.md, TARGET.md, CODEBASE.md, and CODING_CONVENTION.md before changing code. Run graphify query before code exploration when graphify-out/graph.json exists, and graphify update . after changing code.

## Test-first

Always write a failing test before implementing anything. For a bug fix, write the regression test first.
