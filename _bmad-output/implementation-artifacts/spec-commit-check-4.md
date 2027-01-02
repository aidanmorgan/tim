---
title: 'The test round reads the error event, and a merge is proven to hold only what was checked'
type: 'chore'
created: '2027-01-02'
status: 'in-progress'
baseline_commit: '534deb05'
review_tier: 'set by the coordinator'
---

# Contract

Follows [commit-check-3](spec-commit-check-3.md). Only tools, tests and the comment of a hook change.

- **The test round reads `error`,** the event that xunit writes for an error outside every test. The round and its stand-in both expected `error-message`, which xunit never writes. A real one failed the round all the same, but as an unreadable line of JSON. Now the answer is `ErrorReported`, with the text of the error. The old name is gone.
- **The names come from the library.** One test reads the line that xunit itself writes for an error, and one gives the round every event name of the library. An update of xunit that brings a new name fails the second.
- **A merge without conflicts holds only what was checked,** so `pre-merge-commit` needs no second look at the index. Git writes the merge's files down before it runs that hook. A file that is staged meanwhile stays staged, and the next commit checks it. This was tried with Git 2.98.0 in scratch repositories: with the strategies `ort`, `recursive`, `resolve` and `ours`, with two branches at once, with `--no-ff` and with `--autostash`. A test now keeps it for an ordinary merge.
- **Two closed entries have left the deferred work:** this one, and the preview on a used port, which commit-check-3 repaired.

# Acceptance

| Row | Proof |
|---|---|
| An error outside every test is reported with its text | `TestRoundTests.AnErrorOutsideEveryTestIsReportedWithItsText`, and the case `ErrorMessage` of `TestRoundTests.AFaultFailsTheRoundAndNamesTheTest` |
| The round knows every event of the library | `TestRoundTests.TheRoundKnowsEveryEventThatTheLibraryCanWrite` |
| A file staged while a merge is checked is not in the merge | `CommitHooksTests.AFileStagedWhileAMergeIsCheckedIsNotInTheMerge` |

Before the repair the first two tests failed with `Unknown report line error`. The case `ErrorMessage` passed before and after, because the stand-in had the same wrong name as the round.

# Checks, 2 January 2027

The merge of commit-check-3, `e3e7204f`, had no conflict. It was ended with `git commit`, so the commit check scored it. On the merged commit `b2363172d74a9a00da633c012b59481be1fb4cbc`, with 0 failed and 0 skipped in each:

| Checks on `b2363172` | Passed |
|---|---|
| All six classes of `tools/CodeGate.Tests`, on new logs, run `20270101T235444.2349200Z-c8a6bbdf` | 396 |
| `TestRoundTests`, `CommitHooksTests`, `RecordOfPassesTests`, `SelectionTests` and `FastSelectionTests`, run `20270101T235706.4697280Z-d1a866b9` | 239 |
| `PalettePlacementTests`, run `20270102T000138.6083100Z-c47b1346` | 1212 |

The coupling run on the same commit ended with 0 and its canary passed: contract 6823, model 9, intrusive 0, no violation. Its raw output is `/private/tmp/claude-501/s/627390078414/scratchpad/quick-hook/four-1/coupling.txt`.

The commit after it changes only this record and the one of commit-check-3.

**The merge of main `539f6b3a`,** the rope in its groove, had no conflict either and was also ended with `git commit`. That commit check scored all C# and ran the gate tests. These results are not repeated:

- **The five classes of `tools/E2eRunner.Tests`:** main changed no C# tool, no test of one and no hook.
- **`PalettePlacementTests`:** this slice changes no file of the game, so the merged game is exactly the one of main.
