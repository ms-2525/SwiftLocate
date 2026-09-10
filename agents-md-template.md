# AGENTS.md template — vibe-coding projects

> Copy this file to a new project root as `AGENTS.md` and fill the `[brackets]`.
> Keep under ~150 lines. Self-contained by design: restates skill essentials so any
> tool reading only this file still behaves correctly with zero other context.
> Skill (`clean-maintainable-code`) is the source of truth; this file is the derived
> copy — when the skill changes, re-sync this file (see Maintenance).

# [Project Name]

[1-2 sentences: what it does, who it is for.]
Stack: [language + version, framework, UI, DB — e.g. C# / .NET 8 + WPF, or React + Vite + TS].

Skill (mandatory): follow `clean-maintainable-code` — sequential flow
`0 Parse intent → 1 Read & map → 2 Reuse first → 3 Risk + checkpoint → 4 Before Checklist → 5 Implement cleanly → 6 Test & verify → 7 Ledger + report`.
Skill source of truth: `[path/to/SKILL.md or skill name]`; omit if not applicable.

Ledger (mandatory): read `[path/to/AI_LEDGER.md]` before changing code.
Snapshot, not a log — rewrite lines in place, fixed 7-heading schema, cap ~100 lines.
Root stays high-level; nested `AI_LEDGER.md` owns its folder — never duplicate; omit if not applicable.

## Working with the owner

- Owner is a non-technical vibe coder: may use crude/symptom language, spelling errors, accounting terms.
- Translate intent to technical requirement; restate in one line before acting.
- Ambiguity: small gap = one direct question; Medium/High-risk or multi-file = grill
  (❓ Q1..Q5 max, each with ➡️ recommended) and wait. Never build on unconfirmed assumptions.
- Report in plain English always: what changed + what to try next; no jargon-only reports.

## Context engine

- `code-review-graph` (product — free/open-source Tree-sitter-based codebase graph tool,
  github.com/tirth8205/code-review-graph, installed globally via `pip install code-review-graph`
  — never the generic phrase "code review graph") is the sole approved codebase-context engine.
- Do not use/install/init Graft or any other alternative engine alongside it.
- Tool is installed ONCE globally, but its graph is built PER PROJECT via
  `code-review-graph build`. Before analysis check both: (a) tool installed globally,
  (b) THIS project's graph built and current. If files changed since the last build,
  re-run `code-review-graph build` (or confirm watch mode is active) before relying on output.
- After any create/edit/delete/rename, re-run `code-review-graph build` in the project
  root before verification; if it cannot run here, declare it + the exact user command.
- If tool/graph is missing or stale and cannot be built here, use grep/manual file
  reading and declare that as lower-confidence in the Before Checklist;
  never fake code-review-graph analysis.
- Record engine status (tool installed? + project graph fresh/stale/missing + what was
  queried + rebuild after edits run? yes/no) in the Before Checklist.

## Commands

```bash
# Install
[install cmd, e.g. npm install / dotnet restore — omit if not applicable]
# Run
[dev/run cmd]
# Test (targeted + full)
[single-test cmd]
[full-test cmd]
# Lint / typecheck / build
[lint cmd]
[typecheck cmd]
[build cmd]
```

Slow/flaky/credential-gated commands: [note here; omit if not applicable].

## Environment gotchas

- [Anything that silently breaks builds/tests — AV false-positives, required
  local exceptions, git-ignored files that must be restored first, etc.]
- [omit if not applicable]

## Project structure

```text
[src/ or implementation folder]/  — [purpose]
[tests/]                           — [purpose]
[scripts/]                         — [purpose; omit if not applicable]
[docs/BRD.md, TDD.md]              — [product contracts; omit if not applicable]
[Frozen snapshots/]                — never edit; [omit if not applicable]
```

Nested `AGENTS.md` in `[subfolder/]`: owns that folder's rules; closest file wins.
Omit if not applicable.

## Code style (pointers, not essays)

- Reuse gold-standard sibling first: behavior + chrome (spacing/title/footer),
  one validator/service per concern, logic≠UI, shared theme tokens only.
- SOLID / DRY / KISS / YAGNI / SoC / Fail Fast per skill. No God files,
  no `*New/*V2` duplicates, no `// rest of code...` placeholders.
- One real example beats paragraphs — e.g. reuse pattern:
  `[import { X } from 'path/to/shared' — use when ...; omit if not applicable]`

## Boundaries

- ✅ Always: read ledger + skill flow; Before Checklist before implementing;
  run strongest checks; separate Checked vs NOT checked; literal click/tap steps
  when no harness exists.
- ⚠️ Ask first: destructive migrations, data deletion, auth/authz, compat breaks,
  new deps, heavy infra, 500+ line features (library search BLOCKING per skill),
  divergent UI (show reuse option + cost, wait for explicit OK).
- 🚫 Never: commit secrets/`.env`, swallow errors, weaken tests to look green,
  `reset --hard`/`clean -fd`/`push --force` without explicit OK, edit
  `[generated/vendor/node_modules/bin-obj/ — list per stack]`, invent local theme values.

## Definition of done

1. Intent restated + scope check (diff = intent, nothing silent).
2. Reused/followed: sibling + library (name + stars + why) or none needed.
3. Checks run with results; gaps listed as NOT checked + owner-verifiable steps.
   Graph rebuilt after edits (`code-review-graph build` run? yes/no + result).
4. Ledger updated only if architecture/shared/state/conventions changed;
   `Last verified` bumped only after checking code.
5. Self-check: every Non-Negotiable re-read 1-by-1, exceptions listed with why.
6. Plain-English summary included.

## Maintenance

- Skill changed → update this file in every active project before the next coding session, not after.
- Update this file + ledger in the same PR when commands/conventions change.
- Stale instructions are worse than missing ones: delete what no longer holds.
- Never store secrets, tokens, or PII here — env names only.
