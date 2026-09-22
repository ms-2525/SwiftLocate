# 02 — A deeper file can be found and ordered

**What to build:** When the switch is on, a file inside a folder underneath the open folder can match, and it is always ordered after the files that sit directly in the open folder. The owner's example works: open folder `pdfs`, file `pdfs\recent\new\finder.pdf`, search `recent finder` matches because `recent` is in the extra path and `finder` is in the name. The same file does not appear twice. If the deeper search fails, the direct hits still come back.

**Blocked by:** 01 — Today's search stays the same.

**Status:** ready-for-agent

**Spec:** `docs/Subfolder-Search-Spec.md` sections 1, 3, and 6 (unit tests). Follow that file's module split and removal marks. Reuse the existing word-splitting and per-word escaping. Do not write a second tokenizer.

**Out of scope:** The menu, popup rows, divider painting, status text, live Everything fixture, the 50 ms measurement. Ticket 03 shows this. Ticket 04 proves it on a real disk.

- [ ] Off still means one direct-children search. Ticket 01's tests still pass.
- [ ] On runs the direct search and one deeper search. A file that is a direct child is not repeated in the deeper group. The extra path is the folders underneath the open folder only, empty for a direct child.
- [ ] Owner case: `pdfs\recent\new\finder.pdf` with `recent finder` in AND mode matches via path plus name. `recent` alone matches via the path. `zzz` does not match. A direct hit stays above a deeper hit even when the deeper name would have ranked higher.
- [ ] Split math matches the spec: default half-and-half (`20` → at most 10 and 10), odd limits, share `0` fills deeper rows only in leftover slots, share above the spec's maximum is clamped. Table-driven tests, not one function per number.
- [ ] Escaping covers spaces, quotes, wildcards, brackets, and a non-English name. AND and OR keep today's meaning. Empty text does not throw a new kind of error.
- [ ] When the deeper search throws, times out, or returns a shape the parser does not expect, the direct hits are returned and no "search error" replaces them. Everything's own index is out of scope; this ticket tests our query string and our failure mapping. Say that carve-out in the ticket report.
- [ ] A late deeper answer for an older keystroke cannot overwrite a newer keystroke.
- [ ] New tests fail before the behaviour exists and pass after. `dotnet build -p:Platform=x64 -warnaserror` and `dotnet test -p:Platform=x64` pass. No existing test is weakened.
- [ ] No menu row is added. Track 2 is skipped because the owner still cannot click the switch; say that.
- [ ] `/devils-advocate` review is written to `.scratch/subfolder-search/reviews/02.md` and the verdict is Clear.
