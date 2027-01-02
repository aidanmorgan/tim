---
title: 'Commits that wait for the commit check are checked in the order in which they came'
type: 'chore'
created: '2027-01-02'
status: 'in-progress'
baseline_commit: '1b39ec13'
review_tier: 'set by the coordinator'
---

# Contract

Follows [commit-check-4](spec-commit-check-4.md). One commit check runs at a time on a computer, and the turn had no order. On 2 January 2027 at 08:53 five lanes waited; one commit had been overtaken for 31 minutes and another for 18.

- **First come, first served.** A commit that arrives takes the next number: a file in `commit-check-line`, in the Git folder that all worktrees share. It waits for every place before its own, and then for `commit-check.lock`, as before.
- **Two that arrive together get two numbers.** One check joins the line at a time.
- **A place ends with its process.** The check keeps its file locked, and the system frees that lock when the process ends in any way. So a commit that was killed, or a restart, keeps nobody waiting, also when another process has the same process number by then. The one that gets the turn removes its own file and those before it.
- **A commit says its number,** which check runs now and which ones are ahead, and says it again only when that changes.
- **The lock is the same file.** So a lane with the old hook and one with the new hook never check at the same time. The old hook takes no number: it waits for the lock itself and can go before everybody in the line. Those in the line keep their order among themselves. This ends when every lane has merged this change.

**Documents keep the whole check.** The hook has no list of documents, and a commit of documents has no steps of its own, so it could only go without the turn if it left out the C# and typed steps. It would then prove less, and that the check can never be skipped is the owner's rule.

# Acceptance

All in `CommitHooksTests`:

| Row | Proof |
|---|---|
| Three that wait are checked in the order in which they came, and each says its number and who is ahead | `CommitsThatWaitAreCheckedInTheOrderInWhichTheyCame` |
| One that is killed in the middle of the line keeps nobody waiting, and the next one says its new number | The same test, second case |
| The line goes on when the check that runs is ended, also when it is killed outright | `ACommitGoesOnWhenTheCheckThatItWaitsForIsEnded` |
| A place that is left from before a restart keeps nobody waiting, also with a process number that is in use | `APlaceThatItsCommitLeftBehindKeepsNobodyWaiting` |
| Two that arrive at once get different numbers and go in that order, one at a time | `ACommitStartsNoToolBeforeTheCheckOfAnotherWorktreeHasEnded` |
| A check waits for a holder of the lock that is not in the line, as the old hook is | `ACommitThatWaitsSaysNothingUntilItsHolderHasWrittenItsNameAndThenNamesItOnce` |

# Checks

- **The new tests on the old check:** all three cases fail. The two of the order already fail at the words of the message, so they do not show by themselves that the old check had no order.
- **`CommitHooksTests` and `CheckCommandTests`:** 107 passed, 0 failed, 0 skipped.
- **`lint:check`:** no finding.
- **Live playtest:** not needed. Only the commit check, its tests and documents change.
