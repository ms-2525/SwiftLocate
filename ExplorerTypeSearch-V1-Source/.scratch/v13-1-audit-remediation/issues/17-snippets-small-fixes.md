# 17 — Snippet small fixes (audit D4, D9, D10, D11; new P2-4, P2-5, P2-6, P2-9)

**What to build:** These remaining confirmed snippet items, as described in the audit register (Appendix B, section B4) and the verification file:

- the low-severity edge cases (D4, D9);
- D11 (Medium);
- a logged-only failure gets a visible line on the Snippets page (D10);
- the hook repair does not reinstall a healthy hook every second (P2-4);
- Render refreshes the draft state (P2-5);
- a key typed in the settle window is not lost (P2-6);
- a trigger that can never fire is flagged on the Snippets page (P2-9).

Multi-line Enter (P2-7) is an owner rule, so leave it unchanged.

**Blocked by:** 05

**Status:** ready-for-agent

- [ ] One test per item at the snippet-expander or settings seam.
- [ ] `docs/Snippets-Logic.md` is updated wherever visible behaviour changes.
- [ ] The full gate is green.
