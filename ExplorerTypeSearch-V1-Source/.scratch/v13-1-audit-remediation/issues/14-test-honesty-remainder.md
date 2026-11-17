# 14 — Every important rule has a test that can fail (M1, M2, M6, M8, audit E8, I7, I10, I12, F5, new N2 to N10)

**What to build:** A green run proves the rules. Each remaining mutation survivor gets a test that goes red, and each weak or vacuous test is made honest:

- **M1 / M2:** exclusions are honoured at the open-folder paint and the popup pre-paint.
- **M6:** exclusions are honoured on the Everything list answer, through the engine seam.
- **M8:** the own-process window wiring.
- **E8:** the file-commit path has a test.
- **I7:** any remaining wall-clock 200 ms budget becomes an ordering assertion, with the speed pinned clock-free. One was already converted in phased-loading step 1.
- **N2–N10:**
  - FileTypeGroup live tests reach the engine;
  - negative timing tests are not vacuous;
  - conditional guards do not silently skip;
  - keyboard tests never read the physical Shift state;
  - `> 0` asserts become literal values;
  - the CreateDefault test asserts its wiring;
  - buffer names match their assertions;
  - OpenCommand covers a drive root.
- **I10, I12:** as in the audit register.

**Blocked by:** 11

**Status:** ready-for-agent

- [ ] Each mutation (M1, M2, M6, M8) is run, goes red with the new test, is restored, and goes green. Record the results in the verification file's mutation table.
- [ ] No test is deleted or skipped. Each changed test keeps or strengthens what it proves, and the commit says how.
- [ ] `AI_LEDGER.md` stops claiming coverage that does not exist (F5).
- [ ] The full gate is green, and the totals are recorded.
