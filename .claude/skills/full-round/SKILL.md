---
name: full-round
description: Run the full local test round for a tim worktree and return its totals. Use whenever a slice needs a full local round, a merge is about to publish, or someone asks for the whole test suite. Do not write a new round script.
---

# Full round

First check that a full round is needed. The Proportionate testing table in `AGENTS.md` asks for one only when shared engine code changes, or when a merge combines such changes. For anything else run the narrower tests the table names, with `tools/TestRound` and their class names ([how](../../../docs/delivery-workflow.md#test-round)).

1. Commit the candidate. The script refuses a worktree with uncommitted changes, because its result would belong to no commit.
2. From the worktree, start this with `run_in_background` and act on its completion notice. Do not poll it.

   ```sh
   sh .claude/skills/full-round/full-round.sh
   ```

3. Report the commit, the totals per project with what ran and what was reused, each `taken from run` line, the number of deferred browser tests, the duration and the log folder it prints.

The script builds everything, then `tools/TestRound` runs the five test programs in four processes at a time. It prints PASSED only when every test it found ran exactly once and passed, or belongs to a class that passed in an earlier full round on the same code ([the rules](../../../docs/delivery-workflow.md#reused-passes)). Otherwise it prints FAILED and one line for each fault with the name of the test; the whole list is in `tests/faults.txt` in the log folder, beside the output of each process. A process that hangs is stopped and the test it was running is named.

A commit that already passed a full round is not built or run again, in any worktree: the script names the earlier run and its logs, and ends within seconds. When only slice records changed since then, it builds and lints, and takes the passes of the tests from that round. Use `--again "<reason>"` to run every test anyway, when something changed that the tool does not compare, such as the operating system. From that call on the earlier passes no longer count: when it fails in lint or a build, or is broken off, the next call builds and runs everything. The script asks the tool before it builds; when the tool cannot say whether the commit passed, it ends as FAILED.

Several rounds may run at once. Each is slower that way, but together they finish sooner than in turn. Do not start one when the Mac is already short of memory.
