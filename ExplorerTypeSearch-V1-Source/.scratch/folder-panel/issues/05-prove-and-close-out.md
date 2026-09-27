# 05 — Prove it and close out

**What to build:** The whole feature proven on real windows and documented: a real Open and a real
Save window run (panel appears, click-to-search, filter, Up/Down, Enter jumps and the dialog shows the
folder, ★ add, ▲▼/×, Esc handback, typed file-name box still search-free, right-hand file search still
works, Quick Switch still works), the off-mode guarantee re-proven live and in the suite, the Windows
11 tab behaviour recorded honestly, the spec/ledger updated, and plain click steps written for the
owner.

**Contract:** `docs/Folder-Panel-Spec.md` · **Gates:** `.scratch/folder-panel/IMPLEMENT-PROMPT.md`

**Blocked by:** 03 — Open and History sections with jump; 04 — Favourites.

**Status:** ready-for-agent

- [ ] Live run on a real Open window and a real Save window covering: panel appearance/placement, click-to-search filtering, Up/Down + Enter jump (address shows the chosen folder), click jump, ★ add with a bad path then a good path, ▲▼ reorder, × remove, Esc clear-then-release, panel stays after a jump, keyboard returns to the dialog.
- [ ] Live regression on the current product with the feature ON and OFF: Explorer typing search, Include subfolders, Quick Switch, right-hand picker search, file-name box typing starts no search, file-type box behaviour unchanged.
- [ ] Off-mode proof: with the feature off, the full suite passes and no panel code runs (test evidence cited in the review).
- [ ] Windows 11 tab behaviour checked and recorded honestly (what Explorer reports vs. what the panel shows); the known-issue doc gains a note if needed.
- [ ] Render/layout tests pin the agreed 448×315 / 34 px geometry and the three folder colours, including the mistyped-token guard.
- [ ] `docs/Folder-Panel-Spec.md`, `AI_LEDGER.md` (root + nested) updated truthfully — panel toggle default OFF, module ownership, state ownership, conventions; the prototype stays in `.scratch` as reference.
- [ ] The devil's advocate review for this ticket lists what was and was not checked live; the owner's click steps are written in plain language and printed in the report.

## Definition of done

- [ ] All acceptance criteria above are true.
- [ ] `dotnet build -p:Platform=x64 -warnaserror` → 0 warnings; `dotnet test -p:Platform=x64` → full suite green; no existing test deleted, weakened, or skipped.
- [ ] Devil's advocate review written to `.scratch/folder-panel/reviews/05.md`; every blocker fixed; review re-run; verdict is **Clear**.
