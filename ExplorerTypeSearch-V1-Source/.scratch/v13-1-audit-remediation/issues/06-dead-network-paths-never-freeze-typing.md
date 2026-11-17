# 06 — A dead network path never freezes typing (new C#2, E16, B#2)

**What to build:** Typing in Global Search and in the folder panel stays instant when Recent, a list or a favourite holds a path on an unplugged share or a dead UNC path. Today every key checks "does this path exist?" for up to 200 list rows and 50 Recent rows on the UI thread, and each dead share can block for the network timeout.

**Blocked by:** 01

**Status:** ready-for-agent

- [ ] One shared, time-limited liveness memo answers "does this path still exist?" for Recent, lists, favourites and the panel. Reuse the disk source's two-second memo pattern; do not invent a second one.
- [ ] No existence check for those rows runs on the UI thread on a keystroke. An unknown path is treated as alive until a background check answers. The row then repaints greyed if it is gone.
- [ ] Test with a fake existence check that blocks for 2 s: ten keystrokes finish their paint without waiting on it. Assert this by order and call count, not by wall-clock time.
- [ ] Test: a path that disappears shows greyed after the background answer. A path that comes back shows normal after the memo expires.
- [ ] Mutation proof: calling the blocking check directly on the paint path turns a test red. Record the result.
- [ ] The full gate is green.
