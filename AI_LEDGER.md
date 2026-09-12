# AI_LEDGER — Search Windows Explorer (root)

> AI must read this before changing code. Snapshot of current truth — not a change log. Implementation lives in `ExplorerTypeSearch-V1-Source/`; its nested `AI_LEDGER.md` owns all code detail. This root file stays high-level only — never duplicate nested facts here.

## Stack
- C#, .NET 10 LTS, WPF, Win32 + Shell COM, Everything SDK (`Everything64.dll`, mandatory search engine); xUnit + FlaUI UIA3 (tests)
- Product: Listary-style type-to-search inside Windows File Explorer; current-folder recursive filename search only
- Standing constraints: Everything is mandatory, no custom index/launcher/content search (owner decision per BRD/TDD v2.0); Augment-only agent setup, no MCP wiring (owner decision 2026-09-10)

## Architecture (1 line per module)
- Implementation: `ExplorerTypeSearch-V1-Source/` is the only folder agents edit; `ExplorerTypeSearch-V1-Source.zip` is a frozen snapshot — never edit
- Product contracts: `BRD.md` / `TDD.md` / `TEST-STRATEGY.md` (v2.0 supersede all earlier docs)
- Lifecycle owner + flow: `AppController` coordinates KeyboardHook → ExplorerContext → SearchOrchestrator → EverythingSearch → SearchPopup → ExplorerSelection (detail: nested ledger §3)
- Detailed code map: `ExplorerTypeSearch-V1-Source/AI_LEDGER.md` (read before touching that folder)

## Shared/Reusable modules (name — purpose — location)
- All shared modules owned by nested ledger §§4–5 — read it; nothing shared at root

## State ownership (what lives where)
- Session/search ownership: `SearchOrchestrator` in subfolder (HWND+folder+query binding, request tracker, CTS); shareable vs ephemeral per nested ledger §3

## Known conventions (naming, styling, folder structure)
- Smallest valid change; reuse gold-standard sibling; never delete/weaken a test; never swallow errors (detail: nested ledger §7 + subfolder `AGENTS.md`)
- Build/test bar: `dotnet build -warnaserror` + `dotnet test` must pass (x64; output under `bin\x64\`)
- Safety: rollback before Medium/High-risk work; no destructive commands without explicit approval; no git repo at this root — back up before structural changes

## Active tech debt (numbered, max 10)
1. E2E classifier cases E/F/I outstanding — rerun `Verify-Classifier -Include E,F,I` in a quiet idle window (nested ledger §9)
2. Soak/stress (4h+, 10k-file, Everything-restart) not completed — blocks production release per `TEST-STRATEGY.md`/`TEST-PLAN.md` §8

## Last verified: 2026-09-12 (audit fixes F-001/002/003/006/007/008 + plan doc; build 0 warnings, 457/460 tests — 3 live-index env-gated)
