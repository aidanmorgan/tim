---
name: full-round
description: Run the full local test round for a tim worktree and return its totals. Use whenever a slice needs a full local round, a merge is about to publish, or someone asks for the whole test suite. Do not write a new round script.
---

# Full round

First check that a full round is needed. The Proportionate testing table in `AGENTS.md` asks for one only when shared engine code changes, or when a merge combines such changes. For anything else run the narrower tests the table names.

1. Commit the candidate. The script refuses a worktree with uncommitted changes, because its result would belong to no commit.
2. From the worktree, start this with `run_in_background` and act on its completion notice. Do not poll it.

   ```sh
   sh .claude/skills/full-round/full-round.sh
   ```

3. Report the commit, the totals per project, the duration and the log folder it prints. Any failure or skipped test means the round failed.

A commit that already passed is not run again, in any worktree: the script prints the recorded result. Use `--again "<reason>"` only when something outside the commit changed, such as the toolchain.

Several rounds may run at once. Each is slower that way, but together they finish sooner than in turn. Do not start one when the Mac is already short of memory.
