---
name: graphify
description: Index this repository into a knowledge graph and query it.
---

# Workflow: graphify

1. Install the CLI with `uv tool install graphifyy` if `graphify` is missing.
2. Build or refresh the graph with `graphify update .` after scaffolding and
   after each merge.
3. Read `graphify-out/GRAPH_REPORT.md` for the first architecture pass.
4. Use `graphify query`, `graphify path`, and `graphify explain` for focused
   questions instead of grepping the whole tree.
5. Runtime wiring:
   - OpenCode reads `.opencode/plugins/graphify.js`,
     `.opencode/skills/graphify`, and the graphify MCP entry in
     `.opencode/opencode.json`.
   - Codex reads `.codex/hooks.json`, `.codex/skills/graphify`, and the
     graphify section in `AGENTS.md`. Use `$graphify .`, not `/graphify .`.
   - Antigravity reads `.agents/rules/graphify.md`,
     `.agents/workflows/graphify.md`, and the hosted MCP entry in
     `.agents/mcp_config.json`.
6. Re-index after merges and before the final quality gate.
