# 04 — "Showing the top N" in the Explorer folder search (audit A3)

**What to build:** When an Explorer popup folder search has more matches than the popup limit, the footer says "Showing the top N". This must work with subfolder search OFF (the default) and ON, using the same sentence and rule the other search paths use. Today that footer can never appear on the folder path.

**Blocked by:** 01

**Status:** ready-for-agent

- [ ] An orchestrator test with OFF mode: more matches than the limit gives exactly the limit in rows and the footer "Showing the top <limit>".
- [ ] The same test with ON mode.
- [ ] At or below the limit, there is no footer.
- [ ] Mutation proof: removing the truncation report turns the test red. Record the result.
- [ ] The full gate is green.
