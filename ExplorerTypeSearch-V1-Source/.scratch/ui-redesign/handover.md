# UI redesign — hand-over (mid-run)

**Date:** 2026-11-18
**Undo point:** `27a5c14` (the whole pre-redesign working tree, plan and tickets included)
**Plan:** `docs/UI-Redesign-Plan.md` · **Contracts:** `docs/DESIGN-SYSTEM.md` · **Tickets:** `.scratch/ui-redesign/issues/`

## Commits already landed (each built with `-warnaserror`, non-live suite green)

| Commit | Ticket | What |
|---|---|---|
| `6a1cf90` | 01 | Design values moved to `UI/Design/{Tokens,Base,Controls,Surfaces}.xaml`; `App.xaml` is a merge list; generated token contract + `DesignSystemDocTests`; `UiDesignConventionTests` guard |
| `f6d4195` | 02 | Inter bundled (OFL); flat graphite surface; 4/6/9/12 radii; six badge pairs; upright paths; query 19px |
| `91b0ee7` | 03+04 | `Motion.cs`, `PanelDepth.cs`, `RowChrome.cs`, `SkeletonRow.cs` + tests; five button variants, tooltip, key chip, empty state, focus ring; fixed a real `TestApplication` startup race |
| `72254c6` | 05 | Popup: shared motion, real-shaped skeleton, 2px bar, depth |
| `da1108c` | 06/07/08 | Global Search, folder panel, Snippets, Features: intro, stagger, pop menus, row chrome, depth, card-free empty states |

Last verified before ticket 09: build 0 warnings, **3123 non-live passed, twice**.

## In flight when this was written

A subagent is doing **ticket 09** (literal sweep):
- `UiDesignConventionTests.ScanRoot` is already widened to `src/ExplorerTypeSearch/UI` (uncommitted test change).
- Its work is entirely in the working tree, uncommitted, over files under `src/ExplorerTypeSearch/UI/**` plus possibly `Tokens.xaml`, `docs/DESIGN-SYSTEM.md` (regenerated table) and `AI_LEDGER.md` (already edited by me, uncommitted).
- It was told: no allow-list, no guard weakening, behaviour unchanged, build + guard + full suite twice green before reporting.

**First action after resuming:** `git status` / `git diff`, then run:
```
dotnet build -p:Platform=x64 -warnaserror
dotnet test  -p:Platform=x64 --filter "Category!=Live"
```
If green, review the diff for behaviour changes and commit as ticket 09.

## Still to do

1. **Ticket 10** — finish `docs/DESIGN-SYSTEM.md` §3+ (four radii, three lines, six type sizes, five buttons, motion rules, triage rule, "add a control" / "add a surface" recipes, anti-patterns); update `CURRENT_STATE.md` (date, what changed, proof numbers, owner click-through, limits); keep the doc table regenerated with `scripts\Update-DesignSystemDoc.ps1`.
2. **Release decision** — publish under the current version unless the owner asks for 14.0.0 (`docs/UI-Redesign-Plan.md` §8/§10).

## Known limits to state honestly

- Global Search settings/management actions are still hand-built `Border`s. The five button styles exist and are tested but those actions were **not** rewired (riskiest refactor; deserves its own commit and a FlaUI pass).
- `TypeBadge.cs` was deliberately not created: the six pairs are owned by `Tokens.xaml` + the popup template triggers, so a C# mapping would be dead code. Record this in the ledger if it disagrees with `docs/UI-Redesign-Plan.md` §4.
- Ticket 01's "before/after screenshot identical" was replaced by structural proof (identical token values and keys, all render suites green). No pixel diff was captured.
- `SnippetWindow`/`FeaturesWindow` buttons are not yet on the five variants for the same reason as Global Search.
