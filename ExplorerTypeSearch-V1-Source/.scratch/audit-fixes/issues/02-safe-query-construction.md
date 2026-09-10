# 02 — Safe query construction for special characters

**What to build:** typing anything — quotes, wildcards, brackets, punctuation, spaces, Unicode, very long text — never breaks a search and never escapes the current Explorer folder scope. The folder restriction always holds and failures present a clean recoverable state.

**Blocked by:** None — can start immediately.

**Status:** ready-for-agent

- [ ] Query construction lives in exactly one builder (no raw concatenation anywhere else)
- [ ] Unit matrix passes: spaces, quotes, wildcards, brackets, punctuation, Unicode, empty, very long query
- [ ] Folder-scope leak test passes (a match outside the active folder is never shown)
- [ ] Live demo: type a quote and a wildcard in the real popup, results stay folder-scoped with no crash
- [ ] Full unit suite passes with zero new warnings
