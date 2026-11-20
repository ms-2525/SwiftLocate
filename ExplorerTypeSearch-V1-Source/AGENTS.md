# AGENTS.md — ExplorerTypeSearch (vibe-coding, non-coder owner)

> Owner is a non-programmer. Never ask the owner to run setup, SDK, or
> command-line steps. The agent owns all build/test/diagnose/fix loops.

## 1. Must-read before changing code

1. `AI_LEDGER.md` (architecture source of truth)
2. `docs/BRD.md`, `docs/TDD.md`, `docs/TEST-PLAN.md` (product contracts)
3. `docs/Listary-Behaviour-Matrix.md` (OBSERVED vs UNVERIFIED behaviour)

## 2. Current library docs (no configured MCP)

No docs MCP is configured (Augment-only setup since 2026-09-10).

When you are unsure about a library API — do not guess. Verify against the
installed SDK, local sources, and tests:

- .NET 10 LTS, WPF, Win32/Shell COM, XAML, MSBuild
- FlaUI UIA3, xUnit, PowerShell
- Anything where the training data may be stale

Do NOT consult external docs for:

- Everything SDK/IPC — use `scripts/Get-EverythingSdk.ps1` + official
  voidtools SDK + `THIRD-PARTY-NOTES.md` (local source of truth).
- Listary behaviour — use live observation + behaviour matrix, never invent.

Never block the whole run on docs lookup when local sources suffice.

## 3. C# dead-code check (no new package, agent-owned)

- `dotnet build -p:Platform=x64 -warnaserror` + `dotnet test -p:Platform=x64` must pass; treat warnings as dead-code signals, fix root cause, never suppress to green.
- Search before creating (Grep): reuse or generalize existing service/component; if replacing, delete old + update callers in the same change.
- Never leave `*New`, `*V2`, `*Legacy` duplicates; one concept = one owner file listed in `AI_LEDGER.md` §4.

## 4. ONE EXE RULE (build/run — never ask owner to run commands)

1. Always build with: `dotnet build -p:Platform=x64 -warnaserror`. Always test with: `dotnet test -p:Platform=x64`. Never omit `Platform=x64`. Never use AnyCPU / default platform. Never `dotnet publish -p:PublishSingleFile=true` (deterministic WPF startup crash).
2. The program the owner runs, and the Startup shortcut, is the **Release** exe `src\ExplorerTypeSearch\bin\Release\net10.0-windows10.0.19041.0\win-x64\publish\SwiftLocate_Release.exe`. The **dev** diagnostics exe (Debug build — logs Debug; the Release exe logs Information unless its lens-menu Diagnostics row is ON for the session) is `src\ExplorerTypeSearch\bin\Debug\net10.0-windows10.0.19041.0\win-x64\publish\SwiftLocate_Dev.exe`. Do not copy either to Desktop, Downloads, another bin folder, or the repo root. Both builds share the single-instance lock and the one `log.md` home, so exit the running copy before starting the other. `scripts\Rebuild-SwiftLocate.ps1` stops every copy (the old `SwiftLocate.exe` name included), then runs the non-live test gate, publishes BOTH through `scripts\Build-Release.ps1` and `scripts\Build-Dev.ps1`, retargets the shortcut to the Release exe, deletes every other exe copy, writes both versioned zips, and finally starts the Release exe (owner request 2026-11-20, replacing the 2026-10-11 publish-only rule).
3. Before rebuild/publish: stop EVERY running SwiftLocate copy (`SwiftLocate_Release.exe` / `SwiftLocate_Dev.exe` / the old `SwiftLocate.exe`; tray icon → Exit, then `Get-Process` confirm). A locked exe leaves the owner on the OLD binary. The rebuild script starts the Release exe itself once it has published (owner request 2026-11-20) — tell the owner the full path it started. `scripts\Rebuild-SwiftLocate.ps1` does the stop/publish/cleanup lifecycle itself.
4. These are NOT the owner app — never tell the owner to run them: `tests\...\bin\...\SwiftLocate*.exe` (test host copy); any stale `bin\...` copy that is not one of the two publish paths in rule 2. Do not launch them. Never create new copies. When the owner asks to rebuild and remove the others, run `scripts\Rebuild-SwiftLocate.ps1` (double-click `scripts\Rebuild-SwiftLocate.cmd`). It stops every running copy, runs the non-live test gate, publishes Release + Dev through their scripts, retargets the Start-on-login shortcut to the Release exe when one exists, starts the Release exe at the end, and deletes every other `.exe` under the project folder — a stale `SwiftLocate*.exe` plus the folder it sits in, and the build-only `apphost.exe` / `createdump.exe` / `testhost.exe` files. The two publish folders are exempt, so the shipped runtime stays complete. It then writes both versioned zips (rule 5).
5. Release/ship: ONLY `scripts\Build-Release.ps1` (self-contained FOLDER). The dev diagnostics copy uses `scripts\Build-Dev.ps1` (Debug FOLDER); `Rebuild-SwiftLocate.ps1` calls both. Do not invent a third publish directory. `scripts\Rebuild-SwiftLocate.ps1` also writes the two repo-root zips itself — `SwiftLocate-Release-v<version>-win-x64.zip` and `SwiftLocate-Dev-v<version>-win-x64.zip`, where `<version>` is read from `<Version>` in `src\ExplorerTypeSearch\ExplorerTypeSearch.csproj` (one owner, so a release cannot be named from a stale number). Each is a flat zip of its publish folder's contents, overwritten in place, entries named with `/` separators. `*.pdb` and any stray `log.md` / `settings.json` are left out of the zips (the publish folders keep their symbols). The zips are git-ignored — ~80 MB per rebuild is far past GitHub's 50 MB warning and would hit the 100 MB hard limit, so a zip belongs in a GitHub Release, never in a commit.

<!-- code-review-graph MCP tools -->
## MCP Tools: code-review-graph

**This project has a knowledge graph. Start with the code-review-graph
MCP tools to narrow scope, then read the source.** The graph is cheaper than scanning files and
gives you structural context (callers, dependents, test coverage) that file search cannot.

### When to use graph tools FIRST

- **Exploring code**: `semantic_search_nodes_tool` or `query_graph_tool` instead of Grep
- **Understanding impact**: `get_impact_radius_tool` instead of manually tracing imports
- **Code review**: `detect_changes_tool` + `get_review_context_tool` instead of reading entire files
- **Finding relationships**: `query_graph_tool` with callers_of/callees_of/imports_of/tests_for
- **Architecture questions**: `get_architecture_overview_tool` + `list_communities_tool`

### Verify in the source

- Narrow scope with the graph, then read the source. Do not change code from graph output alone.
- For any non-trivial change, read the implementation and the relevant tests before concluding.
- Verify the exact source when touching behavior, database logic, migrations, retries, fallbacks,
  recovery, or compatibility code.
- When the graph and the source disagree, the source wins. The graph may be stale or may not
  model that relationship.
- An empty graph result can mean "not indexed" or "not statically visible", not "does not exist".

### Key Tools

| Tool | Use when |
| ------ | ---------- |
| `detect_changes_tool` | Reviewing code changes — gives risk-scored analysis |
| `get_review_context_tool` | Need source snippets for review — token-efficient |
| `get_impact_radius_tool` | Understanding blast radius of a change |
| `get_affected_flows_tool` | Finding which execution paths are impacted |
| `query_graph_tool` | Tracing callers, callees, imports, tests, dependencies |
| `semantic_search_nodes_tool` | Finding functions/classes by name or keyword |
| `get_architecture_overview_tool` | Understanding high-level codebase structure |
| `refactor_tool` | Planning renames, finding dead code |

### Workflow

1. The graph auto-updates on file changes (via hooks).
2. Use `detect_changes_tool` for code review.
3. Use `get_affected_flows_tool` to understand impact.
4. Use `query_graph_tool` pattern="tests_for" to check coverage.
<!-- /code-review-graph MCP tools -->
