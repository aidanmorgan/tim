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

Before the repair the first two tests failed with `Unknown report line error`.
