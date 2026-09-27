# 04 — Favourites

**What to build:** A pink "Favourites" section between Open and History. Clicking the ★ in its header
opens a small inline row in the panel asking for a path; typing or pasting a path and pressing Enter
adds it (trims, accepts forward slashes, accepts only existing folders, ignores duplicates with a plain
message, shows a plain message and stays open on a bad path); Esc cancels. Each favourite row has ▲/▼
to reorder (disabled at the ends) and × to remove. Favourites are searchable with the other sections
("N of M" while filtering) and are remembered between restarts.

**Contract:** `docs/Folder-Panel-Spec.md` · **Gates:** `.scratch/folder-panel/IMPLEMENT-PROMPT.md`

**Blocked by:** 02 — Panel search bar and keyboard. (03 runs first by the work order; this ticket adds
the third section to the same panel.)

**Status:** ready-for-agent

- [ ] The ★ in the Favourites header opens the inline path prompt; Esc cancels without adding; Enter validates and adds.
- [ ] Validation: existing folders only (`/` normalised to `\`, trimmed); a wrong or empty path shows a plain message and keeps the prompt open; a duplicate adds nothing and says so.
- [ ] Added favourites append at the end; ▲/▼ move one position (disabled at the ends); × removes; every change persists immediately and fail-soft.
- [ ] Favourites render with the pink folder icon and full paths, below Open and above History; the section hides when empty or nothing matches; counts follow the agreed "N" / "N of M" rule.
- [ ] Old settings files load unchanged; a corrupt/unreadable favourites list falls back to empty without breaking any existing preference; the saved file still carries every existing key.
- [ ] Tests: pure store tests (add/remove/reorder/validate/dedupe/normalise), settings read-merge round-trip and backward-compatibility tests, controller flow tests with fakes, render tests for the editor row and the ▲/▼/× buttons.
- [ ] With the feature OFF everything above is unreachable and the existing suite is untouched.

## Definition of done

- [ ] All acceptance criteria above are true.
- [ ] `dotnet build -p:Platform=x64 -warnaserror` → 0 warnings; `dotnet test -p:Platform=x64` → full suite green; no existing test deleted, weakened, or skipped.
- [ ] Devil's advocate review written to `.scratch/folder-panel/reviews/04.md`; every blocker fixed; review re-run; verdict is **Clear**.
