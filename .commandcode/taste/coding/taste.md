# Coding Preferences

- The dev exe should have diagnostics locked ON (Debug-level logging at startup) — not merely defaulted, the toggle/env must not be able to quiet it. Confidence: 0.9
- Prefers user-facing keyword/filter matching (e.g. `folder:`/`file:` search keywords) to be case-insensitive; the typed value's case may be preserved, but the keyword itself must match any case. Confidence: 0.7
- Never delete or weaken an existing test — tests pin approved behavior and must be preserved as-is. Confidence: 0.9
- Keep the build warning-free (the build gate runs with `-warnaserror`). Confidence: 0.8
- Prefers bug fixes to be surgical: minimal, targeted changes that fix the root cause without broad refactoring or collateral edits elsewhere. Confidence: 0.6
