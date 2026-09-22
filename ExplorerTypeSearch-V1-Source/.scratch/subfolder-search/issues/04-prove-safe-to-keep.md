# 04 — Prove it is safe to keep

**What to build:** The owner can trust the switch. A real Everything search on a known folder shows the deeper file only when the switch is on. Turning the switch on does not make any timed step more than 50 milliseconds slower. The new pieces can be removed and the app still builds and passes the old tests; then the pieces are put back, because this ticket ships the feature, it does not delete it. The project notes match what the app actually does.

**Blocked by:** 03 — The switch and the list you can see.

**Status:** ready-for-agent

**Spec:** `docs/Subfolder-Search-Spec.md` the gate at the top, section 5 (speed), section 6 (live, perf, removal), section 8 (acceptance).

**Out of scope:** Open/Save search. New behaviour beyond the spec. Raising the 50 ms limit.

- [ ] Live check, Everything running: fixture folder `pdfs` with `a.pdf` directly inside and `recent\new\finder.pdf` underneath. Off does not show `finder.pdf`. On shows direct hits, the divider, then `finder.pdf` with path `recent\new\`. If Everything is not running, say so and stop this ticket. Do not fake the live result.
- [ ] On-versus-off timing on the same machine and the same fixture: p50 and p95 for query dispatch, fetch, render, and keystroke-to-paint. Every delta is 50 ms or less. Publish the numbers in the review. If any delta is over 50 ms, stop. Leave the switch defaulting to off. Do not change the limit. Report the numbers to the owner in plain language.
- [ ] Removal drill on a throwaway copy only: delete the new subfolder pieces and the marked integration regions, then `dotnet build -p:Platform=x64 -warnaserror` and `dotnet test -p:Platform=x64` pass, and a search shows no `Subfolder` references outside those pieces. Put the feature back afterwards. The app the owner runs still has the switch.
- [ ] Soak note: 1,000 rapid keystrokes do not grow handles or threads without bound. If that run cannot be done in this session, say NOT checked. Do not claim it.
- [ ] Update the project notes so a later agent is not told that search is direct-children only with no exception. Off remains direct-children only. On is the spec. Do not describe Open/Save search as done.
- [ ] Full x64 build and full test suite pass. Track 2 steps from ticket 03 are repeated against the build the owner will actually launch, and the report names that exe path. Follow the one-exe rule in `AGENTS.md`: stop every running SwiftLocate before rebuilding, and start only `src\ExplorerTypeSearch\bin\x64\Debug\net10.0-windows\win-x64\SwiftLocate.exe`.
- [ ] `/devils-advocate` review is written to `.scratch/subfolder-search/reviews/04.md` and the verdict is Clear. A speed-gate failure is a Stop, not a Clear.
