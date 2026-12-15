# SKILL.md

The binding protocol, LAN deployment, and team-division rules live in
`GOAL.md`. The assignment brief is in `TARGET.md`.

The managed skill set is installed in `.agents/skills/`, which is the shared
project path for OpenCode, Codex, and Antigravity. `skills-lock.json` pins
every managed package. Use `npx skills list` to inspect the live set,
`npx skills update` to update, and `npx skills add` to add a new skill.

## Installed skills

| Skill                          | Source                            | Use                                                       |
| ------------------------------ | --------------------------------- | --------------------------------------------------------- |
| `caveman`                      | `juliusbrussee/caveman`           | terse replies that keep technical facts                   |
| `codebase-design`              | `mattpocock/skills`               | deep-module vocabulary and interface design               |
| `improve-codebase-architecture` | `mattpocock/skills`              | find deepening opportunities and refactor seams           |
| `modern-csharp`                | `codewithmukesh/dotnet-agent-kit` | .NET 10 and C# 14 language features                       |
| `ponytail`                     | `dietrichgebert/ponytail`         | smallest complete change; busy-human readability          |
| `winforms-expert`              | `dotnet/skills`                   | WinForms designer, layout, data binding, controls         |

Graphify is installed separately in each runtime:

- `.opencode/skills/graphify`
- `.codex/skills/graphify`
- `.agents/skills/graphify` is not duplicated; the shared rules live in
  `.agents/rules/graphify.md` and `.agents/workflows/graphify.md`.

## Skill routing

The role table in `AGENT_DIRECTORY.md` is authoritative. These rules are not
optional:

1. Run `graphify query "<question>"` before the first grep or source read for a
   codebase question when `graphify-out/graph.json` exists. Use
   `graphify path` for relationships and `graphify explain` for a concept.
   Re-index after code changes with `graphify update .`.
2. Use `winforms-expert` and `modern-csharp` before changing the Windows
   client.
3. Use `codebase-design` before designing module interfaces or boundaries, and
   `improve-codebase-architecture` before architecture refactors or audits.
4. Do not install, update, or vendor a skill inside a feature branch. Skill
   changes travel in their own change with provenance in `skills-lock.json`.

## Graphify

Graphify is a project knowledge graph at `graphify-out/` with god nodes,
community structure, and cross-file relationships. It is generated locally and
ignored by Git. Rebuild it after code changes; do not commit the cache or
generated HTML.

Runtime wiring:

- OpenCode: `.opencode/plugins/graphify.js`, `.opencode/skills/graphify`, and
  the graphify MCP entry in `.opencode/opencode.json`.
- Codex: `.codex/hooks.json`, `.codex/skills/graphify`, and the graphify
  section in `AGENTS.md`. Use `$graphify .`, not `/graphify .`.
- Antigravity: `.agents/rules/graphify.md`,
  `.agents/workflows/graphify.md`, and `.agents/mcp_config.json`.

Rules:

- When `graphify-out/graph.json` exists, run `graphify query "<question>"`
  before the first grep, search, or source-file read for a codebase question.
  Put this rule in every subagent prompt that explores code.
- Use `graphify path "<A>" "<B>"` for relationships and
  `graphify explain "<concept>"` for focused concepts.
- If `graphify-out/wiki/index.md` exists, navigate it instead of reading raw
  files.
- Read `graphify-out/GRAPH_REPORT.md` only for broad architecture review or
  when query, path, and explain do not surface enough context.
- After modifying code, run `graphify update .` (AST-only, no API cost).

## Evidence

Every change must leave reproducible evidence: build output, test output,
database query output, protocol trace, or a screenshot. Do not claim a gate
passed without the command output that proves it. Record durable evidence in
the pull request or `docs/VERIFICATION.md` when it matters beyond one pull
request.
