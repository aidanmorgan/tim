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

- **First come, first served.** A commit arrives when it reaches the line, after its snapshot and its `npm ci`. It takes the next number: a file in `commit-check-line`, in the Git folder that all worktrees share. It waits for every place before its own, and then for `commit-check.lock`, as before.
- **Two that arrive together get two numbers.** One check joins the line at a time.
- **A place ends with its process.** The check keeps its file locked, and the system frees that lock when the process ends in any way. So a commit that was killed, or a restart, keeps nobody waiting, also when another process has the same process number by then. Whoever joins the line removes the places that nobody holds any more, and whoever gets the turn removes its own file and those before it.
- **A commit says its number,** which check runs now and which ones are ahead, and says it again only when that changes.
- **The lock is the same file.** So a lane with the old hook and one with the new hook never check at the same time. The old hook takes no number: it waits for the lock itself and can go before everybody in the line. Those in the line keep their order among themselves. This ends when every lane has merged this change.

Two limits stay:

- **A running check that is killed with `kill -9`** frees the turn while its tools run on. It is the one way in which two checks can work at once.
- **A commit that is suspended while it waits** (Ctrl-Z) keeps its place and holds up everybody behind it.

**Documents keep the whole check.** The hook has no list of documents, and a commit of documents has no steps of its own, so it could only go without the turn if it left out the C# and typed steps. It would then prove less, and that the check can never be skipped is the owner's rule.

# Acceptance

All in `CommitHooksTests`:

| Row | Proof |
|---|---|
| Three that wait are checked in the order in which they came, also when the first of them is suspended while the lock becomes free | `CommitsThatWaitAreCheckedInTheOrderInWhichTheyCame` |
| One that is killed in the middle of the line keeps nobody waiting | The same test, second case |
| Each says its number, which check runs and who is ahead, and says it again when that changes | `ACommitThatWaitsSaysItsNumberAndWhoIsAheadAndSaysItAgainWhenThatChanges` |
| The line goes on when the check that runs is ended, also when it is killed outright | `ACommitGoesOnWhenTheCheckThatItWaitsForIsEnded` |
| A place that is left from before a restart is not announced, keeps nobody waiting and goes away, also with a process number that is in use | `APlaceThatItsCommitLeftBehindKeepsNobodyWaiting` |
| Two that arrive at once get different numbers and go in that order, one at a time | `ACommitStartsNoToolBeforeTheCheckOfAnotherWorktreeHasEnded` |
| A check waits for a holder of the lock that is not in the line, as the old hook is | `ACommitThatWaitsSaysNothingUntilItsHolderHasWrittenItsNameAndThenNamesItOnce` |

# Checks

**Review of `d66e1aae`.** Both reviews found the line itself sound: one check at a time, the order, that it always goes on, and that no number is used twice at once. The blind review gave a Fail, because the tests proved the order only by chance: a check that says the right numbers but waits only for the lock can go in the right order. The informed review gave an Incomplete. The next commit repairs what they found:

- **The order test** suspends the first commit in the line before the lock becomes free, and asserts that those behind it then wait for a place and start no tool. It reads nothing from the message. The words have a test of their own.
- **A place whose check has ended** was announced as ahead when another program had its process number. Whoever joins the line now removes such places first.
- **The protocol** says when a commit arrives, and the two limits above.

**Second review, of `29a8dd3f`.** The blind review gave a Pass. The informed review found everything resolved and held its approval back for two things, which the next commit repairs: the order test waited two seconds by the clock, and the gate run had no usable logs of the two file-based tools, because the run passed them an option that `dotnet build` does not take for them. The order test now waits for one of two events: a check behind the suspended one sleeps on a place, or it starts a tool.

**The new tests on the old check** of `1b39ec13`: all four cases fail.

- **Both cases of the order** fail on the order: a commit behind the suspended one starts its tools.
- **The left-behind place** fails because its file is still there. The old check knows no line, so it neither announces nor removes a place.
- **The test of the words** fails because the old message has no number.
- **Two tests from before this slice,** which read the message as well, fail on its new words alone. The other 24 tests of `CommitHooksTests` pass on both checks.

In `d66e1aae` the two order cases failed on the old check only because of its words, which proved nothing about the order.

**Totals** on `bcda0d99bed54aceca93e920953676cf444d8c30`, which holds both repairs, all with 0 failed and 0 skipped:

- **The gate classes:** 396 passed, run `20270102T030439.1359350Z-b800c670`, with new compiler logs of all builds.
- **`CommitHooksTests` and `CheckCommandTests`:** 108 passed, run `20270102T030747.9298910Z-4e9dd691`.
- **Coupling:** contract 6881, model 9, intrusive 0, no violation; its canary passed.

**The merge of main `0a523e17`,** the typed lint rules for the browser suites, had a conflict only in the protocol, in two bullets that stand next to each other. Each side had changed one of them, and both changes stay. Main changed no C#, no hook and not `check-tools.ts`, so these totals are not repeated. The commit check of the merge runs every lint step, the C# builds and the two gate classes of the hook on the merged files.

**Third review, of `bcda0d99`.** Both reviews, informed and blind, gave a Pass without findings.

**The merge for the push** takes two sources in one commit: main `5adf51d4`, the random machines, and `f783cc4e`, the [removal of the ownership audit](spec-ownership-tool.md). Neither had a conflict. `complexity-list.json` and `deferred-work.md` were changed by both, in different places, and keep both changes. The merge also adds the results of `0a523e17` to [the record of the lint rules](spec-remaining-lint-rules.md). It is `5412e302`, pushed on 2 January 2027 at 13:02 with an informed SnapshotApproval. On it, all with 0 failed and 0 skipped:

- **The six gate classes:** 396 passed, run `20270102T042522.0109800Z-4eda27bc`, with new compiler logs.
- **All of `Coverage.Tests`,** with `CurrentOwnerMembershipTests`: 156 passed, run `20270102T050016.0309220Z-29bfed4e`.
- **Coupling:** contract 6881, model 9, intrusive 0, no violation.

The game tests are not repeated: the full round on `8341a526`, run `20270102T022831.3630460Z-4328832a`, passed with 13,876 tests, 0 failed and 0 skipped, and since then only a comment in the project file of the game's tests has changed. `CommitHooksTests` and `CheckCommandTests` are not repeated, because neither source changes the hook, the code of the check, TestRound or these tests. The one new lint rule has its own test, which the commit check runs.

**Live playtest:** not needed. Only the commit check, its tests and documents change.
