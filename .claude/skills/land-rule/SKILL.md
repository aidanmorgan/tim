---
name: land-rule
description: Turn an owner decision into a rule every agent actually follows. Use whenever the owner states or changes a standing instruction ("always", "never", "from now on", "we don't need", a new limit or priority), and before telling the owner that a rule is in place.
---

# Land a rule

Agents follow what is on `origin/main` and in the launch checkout. A rule in a message, a memory or an unpushed worktree reaches only some of them.

1. **Quote it.** Keep the owner's exact words and the date. If the meaning is unclear, ask once with AskUserQuestion.
2. **Find what it contradicts.** On a fresh worktree of `origin/main`, search `AGENTS.md`, `_bmad/custom/`, `docs/delivery-workflow.md` and `docs/testing-guidance.md` for every sentence on the same subject.
3. **Write it once.** Put the rule in the one file that owns the subject. Change or delete every contradicting sentence in the same commit; do not leave both and say which wins. Record the decision in `docs/planning/elements/readiness/owner-decisions-2026-11-22.md` under the next number.
4. **Publish it** with the `publish-slice` skill. A rule change needs one review and the commit hook, not a test round. Do not let it wait behind a slice.
5. **Check it is live.** `git show origin/main:<file>` shows the new text, and `git diff --quiet origin/main -- AGENTS.md _bmad/custom .claude` succeeds in the launch checkout.
6. **Tell running agents.** Send each open lane the new text and the commit, and have it merge that commit ([Lanes stay current](../../../_bmad/custom/bmad-loop-protocol.md#lanes-stay-current)). They loaded the old rules when they started.
7. **Correct the memory.** Update or delete any memory that says otherwise.

Tell the owner the rule is in place only after step 5. Before that, say where it is: "written, not yet on main".
