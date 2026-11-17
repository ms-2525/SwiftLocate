# 09 — Lists keep every saved row on load; `@recent` inside a query is a word (new C#4, C#5, audit C4)

**What to build:**

- A list saved with more than 200 items (hand-edited, or from an older build) loads intact, and the next save keeps every row. The 200 cap applies only when adding.
- `@docs @recent x` treats the second `@recent` as a match word, not a scope.
- The load side of list aliases (the folder flag and empty-key handling) gets tests.

**Blocked by:** 08

**Status:** ready-for-agent

- [ ] A settings load/save test against a temp folder: 250 saved items load as 250, and saving writes 250. Adding a 251st is refused with the existing "list full" sentence.
- [ ] A load test: `isFolder` is parsed, and an empty alias key is dropped without losing other lists.
- [ ] A filter test: `@docs @recent x` searches the docs list with the words `@recent` and `x`.
- [ ] Mutation proof for the load cap, recorded.
- [ ] The full gate is green.
