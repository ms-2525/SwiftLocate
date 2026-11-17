# 08 — One path normaliser; a drive root stays a drive root (new C#3, G10)

**What to build:** Every saved path (exclusions, aliases, lists, Recent, favourites, dialog folder sync) is normalised the same way:

- `C:\\` or `C:\` stays `C:\`, never the drive-relative `C:` (which today can exclude a whole drive);
- `C:\a\..\b` and `C:\b` are the same entry;
- doubled separators collapse.

The four divergent normalisers delegate to one owner. Callers that cannot take an exception use a non-throwing variant; one current caller throws despite its comment saying it does not.

**Blocked by:** 01

**Status:** ready-for-agent

- [ ] Literal table tests on the one owner:
  - `C:\\` → `C:\`
  - `C:\` → `C:\`
  - `C:\a\..\b` → `C:\b`
  - `C:\x\\y\` → `C:\x\y`
  - `\\server\share\` → `\\server\share`
  - blank → null
  - an invalid path is handled without throwing
- [ ] An exclusions test: an exclusion saved as `C:\\` behaves exactly like one saved as `C:\`. A sibling-prefix folder is never excluded by a non-root exclusion.
- [ ] The existing byte-identity settings tests still pass; saved files do not change for already-clean paths.
- [ ] The full gate is green.
