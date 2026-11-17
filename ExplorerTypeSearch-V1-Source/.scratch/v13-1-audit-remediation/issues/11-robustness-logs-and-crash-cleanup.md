# 11 — Background faults are logged, shutdown is safe, logs stay small (new I-N9, I-N10, F#5, F#6, F#9, E-D5, audit D13)

**What to build:**

- Rare failures leave a trace and never leave the desktop in a bad state:
  - a fault in fire-and-forget background work is logged once under a category;
  - shutdown runs every cleanup step even if one throws;
  - a crash never leaves a file dialog stuck topmost.
- The log folder stops growing without limit (today `log-99` grows forever once the cap is reached).
- The log writer recovers after an IO error.

**Blocked by:** 10

**Status:** ready-for-agent

- [ ] An unobserved task exception hook logs through the existing logger with an error category, and never writes the exception message text (the same privacy rule the existing logger follows).
- [ ] Each Dispose step is guarded independently. A test where one step throws still runs the later steps.
- [ ] Log pruning keeps a fixed count, or a fixed age, of rolled logs. A test using a temp log folder proves the oldest files go and `log-99` is bounded.
- [ ] After a simulated IO error the writer reopens, and the next line is written. Test it.
- [ ] Any window the panel made topmost is released on unhandled-exception shutdown. Test through the panel/dialog placement seam.
- [ ] The full gate is green.
