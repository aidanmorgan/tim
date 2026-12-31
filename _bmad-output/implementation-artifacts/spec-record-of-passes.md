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
- **A failed build or lint is not a test result.** It records nothing and voids nothing, also after `--again`.

**Not here.** Reuse by dependency between projects; sparing builds or lint after a record-only change; a guard that finds a new test which reads slice records.

# Proof of the unread list

Claim: no build, test or harness result depends on an `.md` file directly in `_bmad-output/implementation-artifacts/` or `_bmad-output/implementation-artifacts/run-logs/`. Searched: every use of `Enumerate*`, `GetFiles`, `GetDirectories`, `readdir`, `git ls-files`, `CallerFilePath`, `AppContext.BaseDirectory`, the globs of all project, props and targets files, and the Node harnesses.

| Reader of the whole tree | Why these files cannot change its result |
|---|---|
| `CSharpStaticGateTests` | Every use of its file list selects C# sources, project, props and targets files, `.rsp`, `.editorconfig`, `.globalconfig`, `.ruleset`, exact configuration names, the vendored folder, or paths with a `bin`, `obj` or `.godot` part |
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
| Untracked file or moved HEAD records nothing; untracked file prevents reuse | `ARunOnCodeThatIsNotOneCommitRecordsNothing` (3), `AnUntrackedFileKeepsAnEarlierPassFromBeingUsed`, `ABuildThatChangesTheWorktreeRecordsNothing` (2) |
| Failure after a pass; `--again` | `AFailureVoidsTheEarlierPassUntilTheClassPassesAgain` |
| Which classes a failed run blames | `AFailedRunVoidsThePassesOfTheClassesThatMayBeToBlame` (5) |
| Scoped pass not used by a full round; both used by a scoped run | `AFullRoundUsesOnlyPassesOfFullRoundsAndAScopedRunUsesBoth` |
| Exact repeat of a full round | `ACommitHasAlreadyPassedUntilTheSetupTheCommitOrAResultChanges`, `AFullRoundOfAnotherCommitThanItsBuildIsRefused`, `TestRoundTests.AFullRoundBuildsOnlyWhenTheCommitHasNotPassedOrIsAskedForAgain` |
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
