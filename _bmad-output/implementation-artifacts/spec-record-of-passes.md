---
title: 'A test class that already passed is not run again on code that gives the same result'
type: 'chore'
created: '2026-12-31'
status: 'in-progress'
baseline_commit: 'f60779ccc7e3e12769c8b6f94139c1ae6f6ac92c'
review_tier: 'to be set by the coordinator (tools and tests only)'
---

# Contract

Owner, 31 December 2026: "Is there something we can do to make the testing go faster so we can ship features faster?", "Without sacrificing quality", "Let's work out how to partition the tests into different groups to speed things up and prevent them being run repeatedly".

**Behaviour.** `tools/TestRound` keeps one record of runs for all worktrees and does not run a class again when an earlier pass still proves the same. The rules are in [Classes that already passed](../../docs/delivery-workflow.md#reused-passes). The `<commit>.passed` files of `full-round.sh` and their code are gone; the six old files in `tim-rounds` are not read.

**Decisions**
- **The unread list is narrower than the brief.** The brief allowed all of `_bmad-output/implementation-artifacts/`. The proof fails for that: a `.cs` or `.csproj` file there changes what `CSharpStaticGateTests` finds. The rule is now: `.md` files directly in that folder or in its `run-logs/`. `sprint-status.yaml` and evidence folders make every class run.
- **No logs, no reuse.** A pass whose log folder is gone is not reused, so `taken from run …` always leads to logs. macOS clears old temporary folders, so passes age out by themselves.
- **An exact repeat of a full round costs seconds.** The script asks the tool before it builds. A yes skips builds, lint and listing too, as the old script did for the same commit.
- **A repeat after only slice records changed** still costs `npm ci`, lint and the five builds; only the tests are spared.
- **A failed run blames** each class with a case that has no complete pass. When a process fails and none of its tests explains it, or it reports an error or a test nobody asked for, every class of that process is blamed. A class too many only runs once more.
- **A failed build or lint is not a test result.** It records nothing by itself. A repeat with `--again` has already voided the earlier passes by then.
- **Uncommitted slice records count for passes only.** They leave the code that of the commit, so a failure or a repeat is still recorded against it. A pass stays strict: its worktree must be exactly the commit.
- **A repeat is one more entry in the record.** It is written before any build and voids as a failure does, so there is one rule for both. The full-round script makes it with the question it asks anyway; it builds only on the answer no, and ends as FAILED when the tool gives no answer.
- **Decision 24av** (owner, 31 December 2026, "Yes, reuse them") lets a full round count passes of earlier full rounds. It is written into `AGENTS.md` with this slice.

**Not here.** Reuse by dependency between projects; sparing builds or lint after a record-only change; a guard that finds a new test which reads slice records.

# Proof of the unread list

Claim: no build, test or harness result depends on an `.md` file directly in `_bmad-output/implementation-artifacts/` or `_bmad-output/implementation-artifacts/run-logs/`. Searched: every use of `Enumerate*`, `GetFiles`, `GetDirectories`, `readdir`, `git ls-files`, `CallerFilePath`, `AppContext.BaseDirectory`, the globs of all project, props and targets files, and the Node harnesses.

| Reader of the whole tree | Why these files cannot change its result |
|---|---|
| `CSharpStaticGateTests` | Every use of its file list selects C# sources, project, props and targets files, `.rsp`, `.editorconfig`, `.globalconfig`, `.ruleset`, exact configuration names, the vendored folder, or paths with a `bin`, `obj` or `.godot` part. The exception is `EveryPathInALintRuleMatchesAFile`, which matches the paths in the lint rules with every file: the only such path that covers slice records is `_bmad-output/**`, and it matches `sprint-status.yaml` too, a file whose change makes every class run |
| `SelectionTests` (every tracked path has one rule) | `_bmad-output/**` matches one rule, whatever the name |
| `WireSchemaGuards`, `HalfPrecisionGuardTests` | They leave out `_bmad-output/` |
| `GameFloatGuardTests`, `ElementIsolationTests`, `ContactRowIndexTests`, `SensorVolumeTests`, `SpatialQueryTests`, `EventRingProducerTests`, `BrowserDeferralTests`, `EnumMirrorTests` | They list named source folders, or only `.cs` or `.ts` files |
| `tools/Coverage` | Reads `docs/planning/**`, `docs/*research.md` and element declarations named by the project files |
| All other listings and the Node harnesses | A fixed folder: engine, ui, elements, schemas, tools, content, build output or a temporary folder |
| The builds | No project compiles, embeds or copies `.md` files; `_bmad-output/.gdignore` hides the folder from the Godot import. Lint is never spared |

# What else can change a result on the same commit

The configuration is always Debug: the tool passes `-c Debug`, which is stronger than an environment variable. Compared, where none equals only none: the .NET SDK version, the Node version, and these variables, which project files or tests read.

- Build: `PlaytestDiagnostics`, `CSharpStaticGate`, `DefineConstants`, `TwoDogAutoImport`, `WasmBuildOnlyAfterPublish`, `ArtifactsPath`, `BaseIntermediateOutputPath`, `IntermediateOutputPath`, `OutputPath`, `NuGetPackageRoot`, `NUGET_PACKAGES`.
- Tests: `CURIOUS_NATIVE_TEST_CA_BUNDLE`, `DOTNET_PROCESSOR_COUNT`, `CSHARP_STATIC_GATE_BINLOGS`.

`CSHARP_STATIC_GATE_BINLOGS` is not compared when either run is a full round: that round builds its logs from its own commit, by the tracked script, in a new folder. Two scoped runs must name the same folder. `TMPDIR`, `DOTNET_ROOT` and `DOTNET_HOST_PATH` are set by the tool for each process. The build checks `node_modules` against the lock file.

**Not covered.** MSBuild takes any environment variable as a property, so the list cannot be complete. Files that Git ignores, the operating system and its programs are not compared. Logs that are rebuilt in the same folder look the same to two scoped runs. `--again` is for these.

# Acceptance and tests

All in `tools/E2eRunner.Tests`; `RecordOfPassesTests` where no class is named.

| Case | Test |
|---|---|
| Record-only change reused; any other path runs; totals and the source line | `APassIsReusedOnlyWhenNothingButSliceRecordsChanged` (7 rows) |
| Rename across the edge runs | `ARenameAcrossTheEdgeOfTheSliceRecordsRunsTheClassAgain` (2) |
| Only classes without a pass run; the source stays the run that ran them | `OnlyTheClassesWithoutAPassRunAndTheSourceStaysTheRunThatRanThem` |
| Unreachable commit | `APassOfACommitThatGitNoLongerHasIsNamedAndNotUsed` |
| Other versions or settings | `APassMadeWithAnotherSetupIsNamedAndNotUsed` (4), `TheSettingsAreTheVariablesThatTheBuildOrATestReads` |
| Uncommitted or untracked file, or moved HEAD: no pass is recorded, and a failure only when nothing but slice records differed at the start; untracked file prevents reuse | `APassIsRecordedOnlyFromACleanWorktreeAndAFailureOnlyFromTheCodeOfItsCommit` (12), `AnUntrackedFileKeepsAnEarlierPassFromBeingUsed`, `ABuildThatChangesTheWorktreeRecordsNothing` (2) |
| Failure after a pass; `--again` | `AFailureVoidsTheEarlierPassUntilTheClassPassesAgain` |
| A repeat that fails to build or breaks off voids the earlier passes, also on an equivalent commit and with an uncommitted slice record | `ARepeatThatFailsBeforeItsTestsVoidsTheEarlierPassesOfItsClasses` (3), `ARepeatedFullRoundThatBreaksOffVoidsTheEarlierPassesOnTheSameCode`, `TestRoundTests.ARepeatedFullRoundTellsTheToolBeforeItBuilds` |
| A failure that another run records meanwhile, or an entry damaged meanwhile | `AFailureThatAnotherRunRecordsMeanwhileFailsTheRunThatReusesThePass`, `AnEntryThatIsDamagedMeanwhileFailsTheRunThatReusesAPassAndIsNamed` |
| Scoped passes stay in their worktree; failures and full rounds count in all | `AScopedPassCountsInItsOwnWorktreeAndAFailureOrAFullRoundInAll` |
| Which classes a failed run blames | `AFailedRunVoidsThePassesOfTheClassesThatMayBeToBlame` (5) |
| Scoped pass not used by a full round; a scoped run uses full rounds and scoped runs of its own worktree | `AFullRoundUsesOnlyPassesOfFullRoundsAndAScopedRunUsesBoth` |
| Exact repeat of a full round | `ACommitHasAlreadyPassedUntilTheSetupTheCommitOrAResultChanges`, `AFullRoundOfAnotherCommitThanItsBuildIsRefused`, `TheAnswerThatACommitHasNotPassedIsNotAFault`, `TestRoundTests.AFullRoundBuildsOnlyWhenTheToolSaysThatTheCommitHasNotPassed` (3) |
| Two runs that overlap keep both entries | `TwoRunsThatOverlapInDifferentWorktreesBothStayInTheRecord` |
| Damaged entry | `ADamagedEntryIsNamedAndNothingBeforeItIsUsed` |
| Changed number of cases | `AClassWithAnotherNumberOfCasesRunsAgain` |
| Logs gone; bounded growth | `APassWhoseLogsAreGoneIsNamedAndNotUsed`, `TheRecordKeepsTheNewestRuns` |
| Script and command line | `TestRoundTests.AFullRoundWithAFailingGitCommandDoesNotPass` (7), `TestRoundTests.AWrongRequestIsRefusedWithItsReason` (three new rows) |

# Run log

- **First check** (39 classes: the registration check, the runner's own tests and source scans; five fresh compiler logs; 2 processes): Passed 2850, Failed 0, Skipped 0, Not run 0; 4:35.
- **The maintainability gate then failed**: `TestRound` used four internal types of `E2eRunner` through `InternalsVisibleTo`. They are public now (`Processes`, `ProcessResult`, `RunnerException`, `RunnerError`), as `BrowserDeferral` already was for the same reader, and the `InternalsVisibleTo` is gone. The gate passes with 0 violations.
- **After that change** (20 classes: every class of `E2eRunner.Tests` that uses those types, the static gate and `ElementIsolationTests`; the two compiler logs that hold `E2eRunner` made anew): Passed 613, Failed 0, Skipped 0, Not run 0; 2:05. `npm run lint:check` passed. No test wrote into the real record.
- **Commit** 8b1b34c4, through the hook.
- **Demonstration, first run**, on 8b1b34c4 with `RecordOfPassesTests` and `TestRoundTests`: Passed 104, Failed 0, Skipped 0 (36 cases in 2 classes); recorded as run `20261231T153159.1322760Z-4497b6fa`; 29 s. This entry is the only change of the next commit, on which the same command runs again; the slice's final report has that output.
- **First review**, of 8c035d2e: Fail, with four confirmed findings: a repeat that broke off left the earlier pass in force; a failure was lost when the code changed during the run; a scoped pass reached other worktrees; a failure that another run recorded meanwhile was ignored. All four are repaired.
- **The changed tests against the old code**: Failed 9, Passed 106, Skipped 0, each failure for the reason its test names. **After the repair**: Passed 115, Failed 0, Skipped 0. One build in between was refused by CA1820 (`Class == ""`), and `Class.Length == 0` replaced it.
- **The two entries of the demonstration above** have the form of the first version, which the tool no longer reads. They were moved out of the real record, which is empty.
- **Last checks of the repair** (the two compiler logs that hold `TestRound` made anew; 2 processes): 14 classes of the runner, the static gates and the source scans, Passed 605, Failed 0, Skipped 0, Not run 0; 3:00. One of them, `AnEntryThatIsDamagedMeanwhileFailsTheRunThatReusesAPassAndIsNamed`, was added after the fix it holds (the line about the damaged file was not printed at the end of a run), so it was never seen to fail. All of `Coverage.Tests`, which reads the changed `docs/planning`: Passed 140, Failed 0, Skipped 0. The maintainability gate passes with 0 violations, and `npm run lint:check` passes.
- **Second review**, of 7e0a6272: the four repairs hold; one more confirmed finding. With only a slice record uncommitted, a failure was not recorded and a repeat voided nothing. Repaired. The changed `RecordOfPassesTests` against the old code: Failed 3, Passed 50, Skipped 0, the three rows of the finding. After the repair, the five classes of the runner: Passed 208, Failed 0, Skipped 0. Lint passes, and the maintainability gate has 0 violations.
