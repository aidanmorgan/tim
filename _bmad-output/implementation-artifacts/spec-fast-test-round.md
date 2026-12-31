---
title: 'The full test round runs in several processes and proves that no test was missed'
type: 'chore'
created: '2026-12-31'
status: 'in-progress'
baseline_commit: '09f38c81aefd000cc8fb0cb90aac1ea8131fbb54'
review_tier: 'one informed review of the slice and one blind reader of the completeness proof (coordinator, 31 December 2026)'
---

# Contract

Owner, 31 December 2026: "Is there something we can do to make the testing go faster so we can ship features faster?", "Without sacrificing quality".

**Behaviour.** One tool, `tools/TestRound`, runs the built C# test programs in several processes and reports PASSED only when every discovered test case ran exactly once and passed. The full round uses it for all five test projects. A narrower check uses the same tool with class names. There is no other way to run a full round.

**Required now**
1. A normal project in the solution (`tools/TestRound/TestRound.csproj`), so the existing gate builds and logs cover it. No sixth compiler log, no new package.
2. It takes the folders of the test projects, `--processes` (usual 4), `--logs`, `--times` and any number of `--class`. An unknown class, a class named twice, an unknown option or a missing project is refused with a reason. No tests found is a failure. It always builds those projects first (incremental, `-c Debug`); a failed build ends the round as failed before any test starts, and no option leaves the build out. It prints when each program was built. Documented calls use `dotnet run` without `--no-build`, so the tool is current too.
3. Discovery uses `-list full/json`. `-preEnumerateTheories` is not used: it runs static fields before the test fixture exists. The listing is not trusted alone: every public method with a test attribute in the built assembly, read without constructing the attribute, must be listed. A test method that is not public fails a test, because the maintainability gate forbids the tool to read those. Outside this check is a data or before/after attribute whose constructor throws; no test project has an own attribute of either kind now.
4. Work is spread by recorded time, heaviest first; a class heavier than half of one process's share is split by method. All programs share the same processes' worth of slots; no more than `--processes` test programs run at once. No recorded time still gives a complete round.
5. Completeness: every discovered case has a result, in one process only; every row of a case has a result (the case's own reported total equals the results seen); no test has two results; nothing ran that was not discovered; each outcome is passed; each process ended with 0 and, after its cleanup, reported its end exactly once, with as many results as arrived; an unreadable report line, an error message or a cleanup failure is a fault. Skipped and not-run are faults.
6. Browser deferral stays in its one list (`tools/E2eRunner/BrowserDeferral.cs`). The deferred methods are left out by exact name, the round prints how many, and a deferred name that is not discovered, or that is the name of two tests, is a fault. The old filter text and its command go.
7. Two limits end a hanging process and name the running test: 10 minutes without a finished test and under 1 % of a processor core used; or 60 minutes without a finished test.
8. The tool sets `DOTNET_HOST_PATH` for the test programs from the dotnet that runs it, and gives each process its own `TMPDIR`.
9. Times are saved only after a pass, whole file at once, so rounds in several lanes cannot damage it. They live beside the round records in the shared Git folder.
10. `full-round.sh` calls the tool in place of `dotnet test`, still refuses a dirty tree, still records a pass per commit, and prints totals per project and the wall time. Its record is written only on PASSED. A git command that fails ends it as failed.
11. `SKILL.md`, `docs/delivery-workflow.md` (local verification, new-package registration check, the affected-tests bullet), `docs/testing-guidance.md:9`, `tools/e2e/README.md:86` and every other current sentence that gives the old command say the one new way: role cards, loop protocol and the other files in `_bmad/custom`, the project's own skills, and the agent types under `.claude/agents`, so that no brief teaches the old way. Historical records stay.
12. The pre-commit hook keeps its own two-class `dotnet test` in the snapshot: it is not a round, and the static gate pins it. The hook differs because it tests a snapshot of the staged files, not the worktree, with only two classes: spreading them over processes would save nothing, and it must not depend on a tool that the same commit may be changing.

**Tests** (an existing tool test project, or a new one only if none fits): one test per fault in 5 and 7, using a small stand-in test program that is itself C# in the solution, each shown to end the round as failed and to name the case; a healthy round and a slow but busy one pass; the spread gives every case to exactly one process, with and without recorded times; refusals in 2 and 6. Short limits are passed in, not waited for. Rules: docs/testing-guidance.md, no hashes, no skips.

**Acceptance to tests.** All in `TestRoundTests` (`tools/E2eRunner.Tests`) unless another class is named. The control for every fault row is the healthy class `First`, which runs in the same round.

| Point | Shown by |
|---|---|
| 1 | The solution builds with `solution.binlog` and `playtest.binlog`; `SolutionMembershipTests`, `CSharpStaticGateTests` |
| 2 | `AWrongRequestIsRefusedWithItsReason` (11 rows), `ARoundWithoutTestsFails`; `AFailedBuildFailsTheRoundBeforeAnyTestStarts` (control: a build that succeeds); the build time in `AHealthyRoundWithASlowButBusyTestPassesAndAddsItsTimes` |
| 3 | `AListThatIsEmptyUnreadableOrAmbiguousIsAFault`; `ATestThatXunitCannotDiscoverFailsTheRound`, a small real xunit 3.2.2 program with a test attribute whose constructor throws (control: the same one that does not throw); `EveryTestMethodOfTheTestProjectsIsPublic`, `ATestMethodThatIsNotPublicIsFound` |
| 4 | `TheSpreadGivesEveryCaseToExactlyOneProcess` (with and without recorded times). That no more than `--processes` programs run at once is by construction (one loop per slot); no test measures it |
| 5 | `AFaultFailsTheRoundAndNamesTheTest`: `NeverRun`, `Killed`, `LeavesHalfway` (no result); `RunsAnotherClass` (two processes); `ResultTwice`; `UnfinishedTheory`, `RowLost` (rows lost); `Unlisted`; `Skipped`, `NotRun`, `Failed`, `FailedButEndsWithZero` (outcome); `EndsWithOne` (exit code); `NeverFinishes`, `FinishesTwice`, `FinishesWithAnotherTotal` (reported end); `BrokenLine`, `UnknownLine` (unreadable); `CleanupFailure`, `ErrorMessage` |
| 6 | `ADeferredTestIsLeftOutByItsExactNameAndCounted`, `ADeferredNameThatIsNotListedFailsTheRound`, `ADeferredNameOfTwoTestsIsAFault`, `BrowserDeferralTests.ARoundLeavesOutExactlyTheListedMethodsOfThisProgram` |
| 7 | `AFaultFailsTheRoundAndNamesTheTest`: `Hangs` (idle), `Loops` (too long); control `AHealthyRoundWithASlowButBusyTestPassesAndAddsItsTimes` |
| 8 | The healthy stand-in classes fail without a usable `DOTNET_HOST_PATH` or with a shared `TMPDIR`: `AHealthyRoundWithASlowButBusyTestPassesAndAddsItsTimes`. A test run started through dotnet may already inherit `DOTNET_HOST_PATH`, so no test shows by itself that the tool sets it; `TestProcess.RunAsync` always does |
| 9 | The same test (saved and merged after a pass); `AFaultFailsTheRoundAndNamesTheTest` (not saved after a failure). That the file is replaced whole is by construction (temporary file, then rename) |
| 10 | `TheFullRoundRunsEveryTestProjectOfTheSolution` (the script names every test project); `AFullRoundWithAFailingGitCommandRecordsNoPass` (each of its six git calls, and a control with none failing); the rest by the one full round after review |
| 11 | Search for the old command in current texts |
| 12 | `CSharpStaticGateTests` pins the unchanged hook text |

**Legacy deleted:** the `dotnet test` round in `full-round.sh`, the deferred filter text and its command, the documented old commands.

**Not here:** duplicate tests and TrampolineTests' order dependency, reuse of passes between commits, kinds of test, the lint slice.

**Before approval:** the 4-process and the single-process run of main `41eac175` have the same cases and outcomes; one full round by the new skill on the candidate, with totals for all five projects.

# Run log

- 31 December: prototype proven with a stand-in on 17 faults; clean 4-process run of `41eac175`: 11,490 results, 0 failed, 0 skipped, 34 minutes at load 37 to 57. First attempts failed for two runner faults, now contract points 3 and 8.
- 31 December: implemented. Lint, the maintainability gate and the five matching builds passed. Through the tool, all with 0 failed and 0 skipped: the registration check, 2,508 results of 948 cases in 32 classes, the same 948 cases the old filter text selected, in 3 min 24 s; all of `E2eRunner.Tests`, 415 results, 15 deferred methods left out; `WorkshopUiFailureTests`, 50 results. The old text also took `SignalBundleValidatorTests` and `FastSelectionTests`, because it matched parts of names; the new list names both. The full round has not run yet.
- 31 December: speed measured on main `41eac175`, main test project only, the same 11,490 rows and outcomes in both runs, 0 failed, 0 skipped. 4 processes: 2,048 s, load 37 to 57, 5.5 GB peak, sum of the tests 6,972 s. 1 process: 3,078 s, load 50 at the start, 19 around 18:25, 30 at the end, 3.5 GB peak, sum of the tests 3,035 s. That is 1.5 times as fast, not under equal load.
- 31 December, repair after review: the tool builds before it runs; a test that xunit cannot discover is a fault; each process must report its end once with the right total; a failing git command ends the round; a deferred name of two tests is a fault. With xunit 3.2.2 a test whose attribute's constructor throws disappears from the listing and from the run, and the program still ends with 0, so the listing is now compared with the built assembly.
- 31 December, cost of the tool's own build at load 44 to 60: 2:00 after the script's own builds, 51 s when nothing had changed. It compiled `TestRound`, `E2eRunner`, `E2eRunner.Tests`, `BundleElements.Tests`, `Coverage.Tests` and `CuriousContraptions.tests` again; why is not established. The static gate passed afterwards with the script's compiler logs. Coordinator's decision: kept, with no switch. On the final code, at load 31: 1:46 after the script's builds.
- 31 December, final checks of the repair: lint, the maintainability gate and the five logged builds passed; the static gate and solution membership tests passed with those logs (133 and 3 results). The four tool projects gave the same totals through the tool and through `dotnet test` with the filter text of main, both on this worktree: `BundleElements.Tests` 410, `Coverage.Tests` 140, `E2eRunner.Tests` 436, `WorkerAotGuard.Tests` 28, all with 0 failed and 0 skipped. Against main this slice adds `TestRoundTests` (59 results), removes the `deferred-filter` row of `CommandLineTests`, and replaces `BrowserDeferralTests.LocalFilterIsGeneratedFromTheListAndExcludesExactlyItsMethods` by `ARoundLeavesOutExactlyTheListedMethodsOfThisProgram`.
