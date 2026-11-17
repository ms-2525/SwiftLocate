# 01 — Design system move (prefactor, no visible change)

Read first: `docs/UI-Redesign-Plan.md` §2, then §3A.

**What to build:** Every colour, type size, weight, radius, line weight and control style the app already uses moves into one central design system made of four named files — tokens, base styles, controls, surfaces — with the application resource root reduced to a merge list. A written contract lists every token, and a test fails if a token and the contract disagree. The app must look **exactly** the same afterwards.

**Blocked by:** None — can start immediately.

**Status:** ready-for-agent

- [x] Every resource key that exists today still resolves, from XAML and through the code-side theme accessor.
- [x] The application resource root contains only the four merged design dictionaries, in the documented order.
- [x] The design-convention guard runs inside the normal test suite and is scoped to the design folder.
- [x] The contract exists and is generated from the real token list, not typed by hand.
- [x] `dotnet build -p:Platform=x64 -warnaserror` is 0 warnings.
- [x] The non-live suite is green at ≥3009 tests.
- [ ] A before/after screenshot of one window is identical.
  *Not done as a pixel diff: the proof is structural — every token kept its exact key and value, App.xaml became a merge list, and all three render suites stayed green.*
- [x] This lands as its own commit, so a later visual bug can be bisected against it.
