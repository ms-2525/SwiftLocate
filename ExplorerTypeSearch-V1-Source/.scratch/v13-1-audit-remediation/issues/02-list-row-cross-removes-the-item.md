# 02 — The × on an @list row removes that item (audit C2)

**What to build:** In Global Search, every row inside an @list section shows the same × button that Recent rows show. Clicking it removes only that item from that list, and the list repaints. A missing (greyed) item keeps a working ×. This follows `docs/List-Aliases-Logic.md` rule 14 and acceptance row 8.

**Blocked by:** 01

**Status:** ready-for-agent

- [ ] A render test shows a × on a list row, and on a greyed (missing) list row.
- [ ] A controller test shows that clicking × removes exactly that path from that alias's list. Other lists and other rows stay as they were.
- [ ] The existing "list item remove requested" event and its controller handler are reused. No new store method is added.
- [ ] Mutation proof: removing the new list branch in the row builder turns the render test red. Put it back and confirm green. Record both results.
- [ ] The full gate is green.
