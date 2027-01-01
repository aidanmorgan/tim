---
title: 'The commit check is quicker and lighter, and checks the same'
type: 'chore'
created: '2027-01-01'
status: 'in-progress'
baseline_commit: 'fb5a8f9c'
review_tier: 'set by the coordinator'
---

# Contract

Several lanes commit at once. Each commit check builds the whole solution twice, and its build processes stay. On 1 January 2027 the load reached 72, and one check took 4 to 10 minutes.

- **No process stays.** The C# steps run with `MSBUILDDISABLENODEREUSE=1`, so their MSBuild processes end with them. Limit: a check ended with `kill -9` cannot end its tools or its compiler server. Files that stay: `commit-check.lock` in the Git folder, on purpose, and for each check two small ones of its compiler server in `$TMPDIR/.dotnet` (16 KB seen), until the system clears that folder.
- **No shared compiler.** On 1 January 2027 a compiler server that several lanes shared wrote broken programs from sound sources, and five checks failed. `Directory.Build.props` now gives no build of this repository the shared server. The commit check has a server with a name of its own, ends it by that name and removes its socket, also after a failure or an interruption. `tools/TestRound` also hands `UseSharedCompilation=false` to the tests, which build projects outside the repository's folders.
- **A failure can be read.** A failed check keeps its full logs and names them. A program that the compiler broke is reported as that fault, not as a list of missing types.
- **One at a time.** The check of a commit holds a lock in the Git folder that all worktrees share, for as long as its own process lives. The next one names whom it waits for, the process that is safe to end, and since when. A check ends when its commit has ended, also while it waits. Without `lockf` a commit is refused. GitHub runs no check of a commit, so it needs no lock. A check that waited 5 s used 0.00 s of processor time. It waits by the name of the lock file: given an open file, `lockf` calls `flock` without a pause and used 3.64 s in the same 5 s.
- **The name of the holder is certain or not given.** A check empties the lock file when it ends, and a name counts only while its process runs.
- **What is checked is what is committed, except in a merge without conflicts:** `pre-merge-commit` has [the same gap still](deferred-work.md#merge-hook-staged-files). Git reads the index again after the hook: in a scratch repository a file that was staged during a plain `git commit` went into it unchecked. The hook compares `git write-tree` from before its copy and from after Anvil, and refuses the commit when they differ. With `-a` or a path Git itself refuses a `git add` meanwhile.
- **Accepted:** `kill -9` of the check leaves its running step without the lock; the protocol forbids it. A commit that has ended but is not collected yet, or whose process number is used again, lets a check run to its end for nobody, which harms nothing.
- **Tests keep to their own repositories.** A hook gets Git's variables, which name the real repository. `OutsideGitHooks` removes them in each test program that starts Git, before its first test. `VerifyPolicy` and `source-files.ts` already removed them for their own repositories.
- **Nothing is compiled twice without a reason.** The second build compiles only the projects that `PlaytestDiagnostics` changes in Debug (`CuriousContraptions.Playtest.slnf`), against the outputs of the solution build. GitHub, the full round and the documented commands do the same.

**Left out:** reusing a recorded pass for the same tree. The check can never be skipped, and a record would be a way to skip it.

# Acceptance

| Row | Proof |
|---|---|
| Each C# step gets the settings, and each check a server name of its own | `CheckCommandTests.NoCSharpStepSharesItsBuildProcessesWithAnotherCheck` |
| The compiler server ends with its check: passed, failed or interrupted | `CheckCommandTests.TheCompilerServerOfACheckEndsWithIt` |
| A test round gives its build and its tests both settings, whatever its shell has | `RoundBuildSettingsTests` |
| A full round gives its builds both settings | The full-round test in `TestRoundTests`: its stand-in refuses to build without them |
| A broken program is reported as that fault, with the log | `CheckCommandTests.AProgramThatTheCompilerBrokeIsAFaultAndNoListOfMissingTypes` |
| The output of a test host that breaks down stays | `CheckCommandTests.ATestHostThatBreaksDownIsAFaultAndItsOutputStays` |
| A commit says for whom it waits, and starts no tool before the other check has ended | `CommitHooksTests.ACommitStartsNoToolBeforeTheCheckOfAnotherWorktreeHasEnded` |
| It goes on when the named process or the other commit is ended, and their tools have ended then | `CommitHooksTests.ACommitGoesOnWhenTheCheckThatItWaitsForIsEnded` |
| A commit that is ended while it waits is never checked | `CommitHooksTests.ACommitThatIsEndedWhileItWaitsIsNeverChecked` |
| A commit whose staged files change during its check is refused; `-a` and a path still work | `CommitHooksTests.ACommitWhoseStagedFilesChangeDuringItsCheckIsRefused`, `.ACommitThatStagesItsFilesItselfIsMade` |
| A holder that has not written its name is not named | `CommitHooksTests.ACommitNamesNoProcessWhenTheHolderHasNotWrittenItsName` |
| No project uses the shared compiler server | `RoundBuildSettingsTests.NoProjectUsesTheCompilerServerThatAllBuildsShare` |
| Tests that run in a hook leave its repository alone | `OutsideGitHooksTests.TestsThatRunInAHookLeaveItsRepositoryAlone` |
| Without `lockf` the commit is refused with that reason | By reading `takeTurn`: no test can take the program away from the system |
| Every project that the property changes is in the second build | `CSharpStaticGateTests.ThePlaytestBuildHoldsEveryProjectThatItsPropertyChanges` |
| No project that is left out could fail against those of the second build | `CSharpStaticGateTests.AProjectOfThePlaytestBuildGivesTheProjectsThatReferToItOneFormOnly` |
| Each dropped compiler call is identical to one that stays | Measured, below |

# Incident, 1 January 2027

In the first commit of this slice a gate test ran `git init` with the hook's `GIT_DIR`. From 23:07:14 until the repair at 23:43:57 the shared `.git/config` said `core.bare = true`, and the primary checkout refused every command that needs its files; nothing else changed.
The same variable made the test's own commit check wait for the lock of the commit that it was a part of. That commit was ended by hand and refused.

# Measurements, 1 January 2027

Other lanes were working, so the load is part of each row. Every build is from scratch, with `DOTNET_PROCESSOR_COUNT=4`.

**The second build.** One tree, `4e553d76` with this change, no compiler server. Every word of every compiler call was compared, with a hash of every file that it names.

| Build | Compiler calls | Time | Load |
|---|---|---|---|
| Solution | 110 | 348 s | 76 |
| Whole solution with `PlaytestDiagnostics`, as before | 110 | 313 s | 48 |
| `CuriousContraptions.Playtest.slnf`, as now | 2 | 22 s | 84 |

108 calls are identical in the first two builds. The two that differ are the game and the Animation worker, and only in the `PLAYTEST` define. Those two are the calls of the new build, identical to the ones of the second row. So 313 s became 22 s, both without a server; with the check's own server it is 5 s, below.

**The compiler server.** The new check, one run after the other.

| Step | Own server | No server |
|---|---|---|
| Solution | 158 s | 218 s |
| Playtest | 5 s | 19 s |
| Web host | 72 s | 153 s |
| Both `tools/anvil` apps | 5 s | 18 s |
| Together | 240 s | 408 s |
| Processor time of these steps | 641 s | 1,136 s |
| Load | 36 to 44 | 28 to 49 |

The server took up to 2.9 GB (2,893 MB after the Playtest step). The processor time is user time: 253 s of the steps and 388 s of the server, against 1,136 s of the steps alone. Source: the printed lines of both runs, `bench-pair.txt`, and the logs in `bench-pair-own-logs` and `bench-pair-none-logs`, in the scratch folder `quick-hook` of 1 January; they are not in the repository. Both runs stopped at a gate test that still held the old words of the hook; the test is corrected.

**An ordinary incremental build** of `CuriousContraptions.tests` after one file was touched, two turns, load 28 to 53. No lane's build has a server now, so this is what the rule in `Directory.Build.props` costs each of them. That is more than the few seconds that the review had expected. The coordinator decided to keep the rule: correct programs are worth this time while the cause of the fault is unknown, and it is one place instead of five.

| Touched | Own warm server | No server | Longer by |
|---|---|---|---|
| A test file | 106 s, 74 s | 116 s, 110 s | 10 s, 36 s |
| An engine file | 59 s, 45 s | 66 s, 66 s | 7 s, 21 s |
| Nothing | not measured | 49 s, 42 s | |

**GitHub** builds without a server from this slice on. Its last four finished build jobs took 1,030 to 1,291 s (17 to 22 min; `fb5a8f9c`: 1,133 s). With about 3 min more, which is an estimate, that is 25 min at most, and the limit is 50 min.

**Not measured:** the GitHub job without a server; the check as it was with the shared server, which no build may use any more; a check on a quiet computer.

**The fault of the compiler:** not repeated on purpose; see [deferred work](deferred-work.md#shared-compiler-wrote-broken-programs). The check's search for it was tried on a broken program that was kept and the real binary log of a build that started it.
