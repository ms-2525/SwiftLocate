# AI_LEDGER — Search Windows Explorer (root)

> AI must read this before changing code. Snapshot of current truth — not a change log. Implementation lives in `ExplorerTypeSearch-V1-Source/`; its nested `AI_LEDGER.md` owns all code detail. This root file stays high-level only — never duplicate nested facts here.

## Stack
- C#, .NET 10 LTS, WPF, Win32 + Shell COM, Everything SDK (`Everything64.dll`, mandatory search engine); xUnit (tests; UIA via inbox `System.Windows.Automation`, no FlaUI package)
- Product: Listary-style type-to-search inside Windows File Explorer; current-folder DIRECT CHILDREN ONLY (`parent:` scope — owner decision 2026-09-10)
- Standing constraints: Everything is mandatory, no custom index/launcher/content search (owner decision per BRD/TDD v2.0); Augment-only agent setup, no MCP wiring (owner decision 2026-09-10)

## Architecture (1 line per module)
- Implementation: `ExplorerTypeSearch-V1-Source/` is the only folder agents edit. The downloadable program is the GitHub release asset, not a zip in this repo
- Product contracts: `ExplorerTypeSearch-V1-Source/docs/BRD.md` (+ 2026-09-10 owner deltas) / `docs/TDD.md` / `docs/TEST-PLAN.md` (authority; root v2.0 docs are superseded context)
- Lifecycle owner + flow: `AppController` coordinates KeyboardHook → ExplorerContext → SearchOrchestrator → EverythingSearch → SearchPopup → ExplorerSelection; dialog folder-follow execution is `DialogFollowCoordinator`; the lens-menu Everything row quietly restarts the engine via EverythingHostService (detail: nested ledger)
- Open/Save Folder panel (default OFF): contract `ExplorerTypeSearch-V1-Source/docs/Folder-Panel-Spec.md`; implementation/state owned by the nested ledger (tickets 01–04 Clear; ticket 05 live proving outstanding). With the panel off the app creates nothing and writes nothing new.
- Detailed code map: `ExplorerTypeSearch-V1-Source/AI_LEDGER.md` (read before touching that folder)

## Shared/Reusable modules (name — purpose — location)
- All shared modules owned by nested ledger §§4–5 — read it; nothing shared at root

## State ownership (what lives where)
- Session/search ownership: `SearchOrchestrator` in subfolder (HWND+folder+query binding, request tracker, CTS); shareable vs ephemeral per nested ledger §3

## Known conventions (naming, styling, folder structure)
- Smallest valid change; reuse gold-standard sibling; never delete/weaken a test; never swallow errors (detail: nested ledger §7 + subfolder `AGENTS.md`)
- Build/test bar: `dotnet build -warnaserror` + `dotnet test` must pass (x64; output under `bin\x64\`)
- Safety: rollback before Medium/High-risk work; no destructive commands without explicit approval; git repo present at this root (verified 2026-09-12: `log`/`status`/`diff` all work) — commit or stash before structural changes

## Active tech debt (numbered, max 10)
1. E2E classifier cases E/F/I outstanding — rerun `Verify-Classifier -Include E,F,I` in a quiet idle window (nested ledger §9)
2. Soak/stress (4h+, 10k-file, Everything-restart) not completed — blocks production release per `TEST-STRATEGY.md`/`TEST-PLAN.md` §8

## Last verified: 2026-09-16 (nested layer: lens-menu Everything row = engine actions — Running click quietly restarts (hidden `-exit` + silent `-startup`), stopped click starts (explicit Menu trigger), missing = dead click; "Restarting Everything…"/"Starting Everything…" painted while the engine is down; build 0 warnings, 704/704 tests; checkpoint `29df8d3`)
