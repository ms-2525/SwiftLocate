# Workflow Preferences

- Prefers the Command Code Autonomous workflow for feature requests and bug fixes: invokes the `ca-autonomous-builder` and `ca-logic-freeze` skills (e.g. `/ca-logic`) so the logic is frozen in a spec/sheet before building. Confidence: 0.7
- For low-severity issues ("not a big issue", "good to fix"), only fixes them when the cost of the fix is low. Confidence: 0.7
- Once business decisions/logic are approved and frozen, implement them as specified without re-litigating them. Confidence: 0.7
- For design/rule decisions with trade-offs, prefers to be told all the possibilities and a recommendation first (deep brainstorming) before implementation, rather than having the assistant pick and build a solution directly. Confidence: 0.7
- Prefers preventing conflicting or invalid states with a hard block (refuse the input at the point of entry) rather than soft warnings, naming conventions, or allow-with-warning approaches. Confidence: 0.6
- Does not want the assistant to run tests/harnesses that inject synthetic mouse clicks or keystrokes into the live desktop, because they can steal focus or close the user's open windows (e.g. terminal, editor). Confidence: 0.9
- Prefers requested additions/scope to be gated on effort — "add it if easy to do" means do the cheap version, and skip or flag anything that would be heavy rather than over-building it. Confidence: 0.6
