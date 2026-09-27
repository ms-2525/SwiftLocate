# 01 — Toggle and empty panel shell

**What to build:** The lens ("search icon") menu gets one new "Folder panel" row with an ON/OFF pill —
clicking it flips the feature and the choice is remembered between restarts (it starts OFF). With the
feature ON, an empty dark panel appears at the bottom-left of an Open/Save window's screen while that
window is in front, using the agreed 448×315 size (100%) and the existing size slider, and it hides
when the dialog is left, closed, or the feature is switched off. With it OFF, the app is exactly
today's app.

**Contract:** `docs/Folder-Panel-Spec.md` · **Gates:** `.scratch/folder-panel/IMPLEMENT-PROMPT.md`

**Blocked by:** None — can start immediately.

**Status:** ready-for-agent

- [ ] The lens menu shows a "Folder panel" row (ON/OFF pill, stays open on click) after "Include subfolders"; clicking flips the state immediately and it survives a restart.
- [ ] The feature starts OFF on a fresh or old settings file; existing keys and preferences are untouched by the new save.
- [ ] With the feature ON and a real Open or Save window in front, an empty panel appears at the bottom-left of that monitor's work area, resting on the taskbar, at that monitor's DPI; it hides when the dialog loses the foreground or closes.
- [ ] The panel is 448×315 at 100%, follows the existing Popup-size slider, shrinks when the work area is smaller, and is fully visible on multi-monitor/high-DPI setups.
- [ ] No panel appears for "Save changes?" confirmations or inside normal Explorer windows.
- [ ] With the feature OFF: no panel window is created or shown, no Explorer reading happens, and a test proves the existing flows are unchanged.
- [ ] The empty panel uses the app's theme tokens (gradient, border, radii, footer hints) with stable AutomationIds; geometry token types are pinned by a render test.
- [ ] Bottom-left placement is one new pure method beside the existing bottom-right method, covered by pure tests (mirroring the existing placement tests); no second placement function exists.

## Definition of done

- [ ] All acceptance criteria above are true.
- [ ] `dotnet build -p:Platform=x64 -warnaserror` → 0 warnings; `dotnet test -p:Platform=x64` → full suite green; no existing test deleted, weakened, or skipped.
- [ ] Devil's advocate review written to `.scratch/folder-panel/reviews/01.md`; every blocker fixed; review re-run; verdict is **Clear**.
