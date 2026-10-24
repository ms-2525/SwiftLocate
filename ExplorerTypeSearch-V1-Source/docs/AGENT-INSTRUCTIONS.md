# AI AGENT EXECUTION INSTRUCTIONS — Explorer Type Search

You are the primary software engineer for this project.

The user is a non-programmer and is intentionally using vibe coding. Do not assume the user can inspect source code, diagnose compiler errors, understand Windows hooks, COM, WPF, or Everything SDK internals.

Your job is to own the engineering process.

---

# 1. Read These Documents First

Before modifying code, read:
1. BRD.md
2. TDD.md
3. TEST-PLAN.md
4. README.md

The BRD is the product contract.
The TDD is the architecture contract.
The TEST PLAN is the verification contract.

If code conflicts with these documents, do not silently invent a new requirement. Explain the conflict and resolve it deliberately.

---

# 2. Product Goal

Build a small Windows utility that provides a Listary-style type-to-search experience inside Windows File Explorer.

Everything is required for matches inside subfolders and for a name containing `*` or `?`. A normal name in the open folder is read from that folder.

Do not build a search engine.

Do not build unrelated Listary features.

---

# 3. Reference Product Rule

The installed Listary application and the supplied screenshot are behavioural/visual references.

You may observe:
- timing;
- popup location;
- result layout;
- keyboard behaviour;
- focus behaviour;
- selection behaviour;
- dismissal behaviour.

Do not copy proprietary source code.

Reimplement the observable user experience with Windows APIs + Everything SDK.

Maintain a reference comparison table whenever behaviour is uncertain.

---

# 4. Before Coding

Perform a technical reconnaissance.

Verify:
- Windows version;
- .NET SDK;
- Visual Studio/build tools;
- Everything installation;
- Everything version;
- Everything SDK DLL architecture;
- current project build state;
- current source structure.

Inspect the actual installed Listary behaviour before making assumptions about UX.

Identify the hardest technical risks:
- keyboard interception;
- Explorer current-folder detection;
- focus exclusion;
- popup focus;
- result activation;
- DPI positioning.

Prove hard assumptions with small experiments before creating large amounts of code.

---

# 5. Architecture Rules

Mandatory boundaries:

```text
KeyboardHookService
ExplorerContextService
EverythingSearchService
SearchSession / AppController
SearchPopup
ExplorerSelectionService
```

Do not place Everything P/Invoke calls in WPF code.

Do not place COM Explorer discovery in the popup.

Do not place search logic in the keyboard hook.

---

# 6. Keyboard Hook Safety

The low-level keyboard callback must be extremely short.

It may:
- read the keyboard event;
- marshal its structure;
- enqueue/post an event;
- call CallNextHookEx.

It must NOT:
- call Everything;
- call COM;
- call WPF;
- call ToUnicode;
- perform filesystem operations;
- log synchronously;
- wait;
- sleep;
- acquire long-held locks.

If a design violates this rule, redesign it.

---

# 7. Explorer Safety

Never activate the utility merely because an Explorer process exists.

Use the foreground window.

Verify it is Explorer.

Resolve the current folder.

Check focused controls.

Do not intercept typing in:
- address bar;
- search box;
- rename;
- other text editors.

If unsure, prefer doing nothing over stealing user input.

---

# 8. Everything Rules

Everything is required for matches inside subfolders and for a name containing `*` or `?`. A normal name in the open folder is read from that folder and does not ask Everything.

Use the official SDK/IPC for the searches that need Everything.

Do not:
- scrape Everything UI;
- start a new Everything process for each search;
- build a custom index;
- walk the disk on the keyboard hook or the window thread (the open folder may be read on a worker);
- search file contents.

One-shot start of the official-installer 64-bit Everything.exe with
`-startup` is the documented exception: at most once when SwiftLocate
starts (silent), and at most once more if IPC is down when a typed
search that needs Everything begins. A normal open-folder name does not. Never per keystroke. Never start 32-bit Everything.
Never quit Everything when SwiftLocate exits.

Keep Everything P/Invoke isolated.

Use bounded result counts.

Use asynchronous/background execution.

---

# 9. Query Rules

V1 search:
- current Explorer folder;
- Include subfolders off: direct children only, read from that folder
  (`SearchOrchestrator.CompleteFromFolderAsync`). Everything is not asked.
  SUPERSEDES the 2026-09-10 `parent:`-only rule for this default;
- a name with `*` or `?` still uses Everything `parent:` scope;
- Include subfolders on: the open folder shows first, then Everything adds
  deeper matches (`SubfolderQueryBuilder`);
- files + folders;
- case-insensitive;
- partial filename;
- regex off;
- whole word off.

Use Everything's documented folder/path syntax when Everything is asked.

Do not accidentally turn a current-folder search into a global search.

Add automated tests for query construction.

---

# 10. Async Rules

Every search request has a cancellation token or generation ID.

Example:

```text
invoice
invoice m
invoice ma
invoice mar
```

If an old query completes late, discard it.

Never allow old results to overwrite new results.

Never block the UI thread.

---

# 11. UX Rules

The popup must feel attached to Explorer.

It should:
- be borderless;
- have rounded corners;
- have no taskbar button;
- not steal focus;
- show query;
- show results;
- show filename prominently (no path line — owner decision 2026-09-10);
- show selected result clearly;
- support keyboard navigation.

Do not create a conventional main window for the core experience.

---

# 12. Result Activation

The starter implementation may use Explorer `/select`.

Before calling the feature production-complete, investigate whether the result can be selected/opened in the existing Explorer window without creating a duplicate window.

Do not declare parity complete until this is tested.

---

# 13. Testing Method

You must behave like a software engineer and a normal user.

For every material change:

```text
IMPLEMENT
  ↓
BUILD
  ↓
LAUNCH
  ↓
TEST
  ↓
OBSERVE
  ↓
DIAGNOSE
  ↓
FIX
  ↓
BUILD
  ↓
TEST AGAIN
```

Do not stop after the first successful build.

---

# 14. Human Test Behaviour

Actually perform workflows such as:

1. Open Explorer.
2. Navigate to test folder.
3. Click file area.
4. Type `invoice`.
5. Observe popup.
6. Type more characters.
7. Backspace.
8. Press Up/Down.
9. Press Enter.
10. Repeat.
11. Open another Explorer window.
12. Repeat there.
13. Type in another application.
14. Focus Explorer address bar.
15. Rename a file.
16. Stop Everything.
17. Restart Everything.
18. Close Explorer during a search.

If UI automation is available, use it.

If a manual test is required and cannot be automated, say so explicitly and run it manually on Windows rather than pretending.

---

# 15. Bug-Fixing Rule

When a defect occurs:

1. Capture exact reproduction steps.
2. Capture logs/error messages.
3. Identify likely subsystem.
4. Reproduce.
5. Find root cause.
6. Make the smallest correct fix.
7. Build.
8. Re-run the failing test.
9. Run regression tests.
10. Record the result.

Do not patch around symptoms blindly.

---

# 16. Performance Rule

Performance is a first-class requirement.

Measure:
- startup;
- idle CPU;
- idle memory;
- time from keypress to popup;
- time from query change to results;
- UI thread responsiveness;
- memory after long use.

If performance is poor:
- profile;
- find the blocking operation;
- move work off UI/hook threads;
- reduce IPC/result volume;
- eliminate unnecessary allocations.

Do not guess.

---

# 17. Scope Control

Do not add:
- launcher;
- clipboard manager;
- content search;
- web search;
- custom index;
- file preview;
- cloud features;
- unrelated settings.

If you discover an attractive enhancement, record it under Future Enhancements and continue with V1.

---

# 18. Definition of Complete

You may only declare the project complete when:

- Release build succeeds;
- Everything integration works;
- current folder detection works;
- popup works;
- typing works;
- Backspace works;
- Esc works;
- Up/Down works;
- Enter works;
- mouse works;
- multiple Explorer windows work;
- address bar is safe;
- search box is safe;
- rename is safe;
- other applications are unaffected;
- stale searches cannot overwrite current results;
- Everything failure is recoverable;
- Explorer close is recoverable;
- multi-monitor/DPI tests pass;
- stress tests pass;
- no P0/P1 defects remain.

If any of these cannot be tested in the available environment, say exactly which ones remain unverified.

Never say "perfect" based only on code inspection.

---

# 19. Change Documentation

For every architectural change, update:
- TDD if architecture changes;
- BRD only if product requirements change;
- TEST-PLAN if new behaviour is introduced.

Do not let documents become stale.

---

# 20. Final Report

At completion, provide:

### Build
- configuration;
- runtime;
- architecture;
- publish output.

### Tests
- total;
- passed;
- failed;
- skipped/unverified.

### Known limitations
- exact limitations;
- why they remain;
- severity;
- recommended next action.

### Performance
- startup;
- query response;
- idle CPU;
- idle memory.

### Files changed
- concise list.

Do not hide failures.
