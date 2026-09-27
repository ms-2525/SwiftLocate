# 02 — Panel search bar and keyboard

**What to build:** The panel's search bar (34 px, top of the panel) is usable: clicking it with the
mouse gives the panel the keyboard, and typing appears in the panel only — the dialog (file-name box,
address bar, file list) receives nothing. Up/Down move the panel's highlight, Enter acts on it (no rows
yet — safe no-op), and Esc clears the typed text first, then hands the keyboard back to the dialog.
Clicking anywhere outside the panel or the dialog losing the foreground releases the keyboard too.
Everything the app did with the keyboard before this ticket is unchanged when the panel does not own it
or the feature is off.

**Contract:** `docs/Folder-Panel-Spec.md` · **Gates:** `.scratch/folder-panel/IMPLEMENT-PROMPT.md`

**Blocked by:** 01 — Toggle and empty panel shell.

**Status:** ready-for-agent

- [ ] Clicking the panel's search bar makes the panel own the keyboard: typed characters show in the bar and reach nothing else.
- [ ] While the panel owns the keyboard, Up/Down move its highlight and Enter is a safe no-op (no rows yet); Esc clears typed text first, and a second Esc (or Esc on empty text) hands the keyboard back.
- [ ] A click outside the panel, a foreground change, or switching the feature off releases the keyboard immediately.
- [ ] When the panel does not own the keyboard, every key routes exactly as today (Explorer typing, picker file-list typing, arrows, Esc) — proven by pure policy tests plus controller tests with fakes.
- [ ] With the feature OFF, the keyboard pipeline makes zero panel calls and existing key-policy tests pass untouched.
- [ ] The panel footer shows the agreed hint keycaps (move / jump / back) and the product pill, using the existing tokens; render test pins bar geometry and token types.
- [ ] No blocking work on the hook thread or the UI thread: the hook only enqueues, as today.

## Definition of done

- [ ] All acceptance criteria above are true.
- [ ] `dotnet build -p:Platform=x64 -warnaserror` → 0 warnings; `dotnet test -p:Platform=x64` → full suite green; no existing test deleted, weakened, or skipped.
- [ ] Devil's advocate review written to `.scratch/folder-panel/reviews/02.md`; every blocker fixed; review re-run; verdict is **Clear**.
