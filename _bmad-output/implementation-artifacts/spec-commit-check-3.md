---
title: 'The commit check runs without Godot and scores the C# limits'
type: 'chore'
created: '2027-01-02'
status: 'in-progress'
baseline_commit: 'e86f6088'
review_tier: 'set by the coordinator'
---

# Contract

Follows [commit-check-2](spec-commit-check-2.md), which removed the export from the commit check but had to keep the import.

- **The code gate has a test project of its own**, `tools/CodeGate.Tests`. It holds the six classes that read compiler logs or sources and start no Workshop: `CSharpStaticGateTests`, `WireSchemaGuards`, `WireEnumMirrorTests`, `GameFloatGuardTests`, `WorkshopUiFailureTests` and `VendoredFlatBuffersIdentityTests`. They are moved, not copied.
- **The commit check runs no Godot.** Its solution build leaves the import out. The full round still imports, for the tests of the game.
- **The commit check scores the C# limits** from the compiler logs that it makes anyway: maintainability index 25, cyclomatic complexity 20, cognitive complexity 25, with the same shrinking list. `VerifyPolicy.cs --maintainability` and `--write-complexity-list` are deleted. Before, a commit could pass while a member was over a limit, and only the separate gate run showed it.
- **The commit check starts the gate's test program itself.** `dotnet test` put a host around it, and on 2 January that host [aborted](deferred-work.md#gate-test-host-abort) after every test had passed. The check now reads the program's own JSON report. It refuses an exit code other than 0, an end by a signal, a failed test, a report that broke off, no test, a skipped or not-run test, a missing class, and totals that differ from the reported tests. The raw file keeps both outputs whole, for every tool that a signal ends.
- **Coupling stays a recorded run**, `VerifyPolicy.cs --coupling`, because it needs builds of its own. A SnapshotApproval now asks for a commit that went through the normal hooks, and for that run.
- **A Clean keeps the published site.** Every build with `--no-incremental` cleans first, and the web project's Clean emptied `AppBundle`, which a lane had published for its browser check. The gate run and the full round did this, not the commit check, which builds in a folder of its own.
  A publish that fails therefore leaves the site of the publish before it in place. This is intended, because the failed publish itself ends with an error, and nothing may take the folder for its result.
- **An entry of the list names one member.** The gate refuses an entry whose name several members of the type share, as overloads do: one could rise to the score that was listed for another. One entry was of this kind, `PhysicsDeclarationValidation.Validate`. The validator of hinges behind it now meets the limit, and the entry is gone. It refuses the same declarations with the same message, before the same later checks. It runs when a scene is admitted, and not in a tick. The solver, the collision code and the wire format are not touched, and they receive the same declarations as before.
- **A commit proves the limits only when `pre-commit` checked it.** [The proof of the limits](../../_bmad/custom/bmad-loop-protocol.md#proof-of-the-limits) says what a merge without conflicts, a cherry-pick and a fast-forward need instead.
- **A waiting commit names the check it waits for** as soon as that is known, and says nothing before.
- **GitHub's build job has one compiler server** (below).
- **Two entries of the deferred work are closed:** a preview on a used port says so and ends with its own exit code; and Git never takes files staged during `pre-merge-commit` into the merge.

**What the limits' test does not do:** GitHub does not run it, as it runs none of the gate tests. Its job does not grow, and a commit made without the hook is not scored there.

# Acceptance

| Row | Proof |
|---|---|
| The commit check starts every tool and step, without the import, and tells the gate tests where the logs and the repository are | `CSharpStaticGateTests.TheCodeCheckOfACommitStartsEveryToolAndEveryStepOfTheCSharpGate` |
| No build of the coupling gate runs Godot | `CSharpStaticGateTests.TheBuildsThatWantOnlyTheCompilerRunNoGodot` |
| Every production member meets the limits or has its entry | `CSharpStaticGateTests.EveryMemberMeetsTheComplexityLimitsOrItsEntryOnTheShrinkingList` |
| A member is reported when it passes a limit and not before, for each metric | `.AMemberIsReportedWithItsScoreWhenItPassesALimitAndNotBefore`, `.TopLevelStatementsAreScoredForEveryMetricLikeAMember` |
| The list only shrinks | `.TheShrinkingListRefusesEverythingButTheSameOrABetterScore`, `.TheListThatIsOfferedOnlyRemovesEntriesAndLowersScores`, `.AListInAnotherFormIsRefused` |
| The maintainability limit reaches the analyser | `.AMemberIsReportedWhenItsMaintainabilityIndexIsUnderTheLimitAndNotBefore` |
| An entry whose name several members share is refused | `.AScoredMemberSaysWhetherAnotherMemberOfItsTypeHasItsName`, `.TheShrinkingListRefusesEverythingButTheSameOrABetterScore` |
| The validators of hinges and sliders refuse what they refused before | `RevoluteDriveTests.AHingeWithANegativeOrEndlessSpringDamperOrFrictionIsRefused`, `PrismaticConstraintTests.InvalidIdentityFramesParametersAndPairsReject` |
| A finding names file, member, score and limit | `.ARefusedMemberIsNamedWithItsFileScoreAndLimit`, `.AMemberIsNamedAfterTheTypesThatHoldIt` |
| The short report of the check gives each violation as a finding of its own, with its place | `CheckCommandTests.EachViolationOfAGateTestIsAFindingWithItsPlaceAndItsWholeReason` |
| A test program that breaks down after its last test is refused, by its exit code or its signal, and its whole output is kept | `CheckCommandTests.ATestProgramThatBreaksDownAfterItsLastTestIsAFaultThatNamesTheExceptionAndKeepsTheWholeOutput` |
| A run without a complete result is refused although it ends with 0 | `CheckCommandTests.ARunOfTheGateTestsWithoutACompleteResultIsAFaultAlthoughItEndsWithZero` |
| A file in no log is refused | `.EveryRepositoryCSharpFileIsCompiledByAProject` |
| A Clean keeps the published site | `PublishedSiteTests.ACleanKeepsThePublishedSiteAndRemovesTheBundleItWasMadeFrom` |
| The waiting message | `CommitHooksTests.ACommitThatWaitsSaysNothingUntilItsHolderHasWrittenItsNameAndThenNamesItOnce` |
| A preview on a used port | `IdentityTests.APreviewOnAUsedPortNamesThePortAndEndsWithItsOwnCode` |

# Measurements, 2 January 2027

**The split.** The names of all test cases were listed before and after. They are the same, except one rename from commit-check-2 and the new cases of the limits. In a fresh copy without Godot the moved project passed: 345 passed, 0 failed, 0 skipped, and no file was imported.

**The limits.** All 127 entries of the list got the same score from the new test as they hold. The test took 27 s at load 42.

**The whole commit check,** from its first C# step to its end, one run each on the same machine.

| | `e86f6088` | `e510288c`, the split and the limits | `736da3f8`, with the direct start | `0a90e0f7`, merged with main |
|---|---|---|---|---|
| Gate tests, with the typed steps after them | 36 s | 51 s | 72 s | 42 s |
| Everything | 204 s | 197 s | 265 s | 175 s |
| Load, lowest to highest | 21 to 31 | 16 to 28 | 25 to 30 | 9 to 21 |

**These runs show no gain in time.** The load moves the total by more than the change does: the slowest and the quickest run have the same steps. The limits add work to the gate tests, some 15 s in the second run. The direct start was made so that a sound commit is not refused, not for speed.

**The direct start.** On the same build and the same logs, `dotnet test` and the program itself gave the same totals: 237 tests, of which one failed in both, because those logs were older than three source files.

**The coupling,** on the merged commit `25809d38`: `dotnet run --file tools/anvil/VerifyPolicy.cs -- --coupling --project-root <lane>` ended with 0, its canary passed, and it found no violation: contract 6823, model 9, intrusive 0. Its raw output is `/private/tmp/claude-501/s/627390078414/scratchpad/quick-hook/merged-1/coupling.txt`. The run on `0a90e0f7`, before the repair and the merge, gave 6822, 9 and 0.

**The repair after the reviews,** each run with one process, 0 failed and 0 skipped in each. The new refusal cases first passed on the unchanged validator: `RevoluteDriveTests` and `PrismaticConstraintTests`, 128 passed.

| Checks on the repaired code | Passed |
|---|---|
| 15 classes of `CuriousContraptions.tests`: the two above, their callers and the classes this slice edits | 1823 |
| 10 classes of `tools/E2eRunner.Tests`, with the test round and the impact selection | 331 |
| `tools/anvil/VerifyPolicy.cs` without arguments | 78 |

**The merge of main `2390e466`** had no conflict. It was made with `git merge --no-commit` and ended with `git commit`, so the commit check scored it like any other commit. On the merged commit `25809d38`, with 0 failed and 0 skipped in each:

| Checks on `25809d38` | Passed |
|---|---|
| All six classes of `tools/CodeGate.Tests`, on new logs, run `20270101T224932.1622320Z-ceb45076` | 396 |
| `IdentityTests`, which both sides changed, run `20270101T225255.4385770Z-7e02fe1e` | 35 |
| `tools/LifecycleContract` | 474 |
| `tools/anvil/VerifyPolicy.cs` without arguments | 78 |

The commit after it, `534deb05`, changes only this record. On that commit 42 classes of five test projects passed, among them the registration and scan classes: 3081 passed, 0 failed, 0 skipped, run `20270101T231805.1634910Z-f54d8cd6`.

**The published commit** is `e3e7204f1271ada8bb5c98b564500f6ba79014f8`: this change, main `74edcf9e` and the film set-ups. Its builds gave no warning.

| Checks on `e3e7204f` | Result |
|---|---|
| 49 classes of six test projects, run `20270101T234709.0822210Z-739d566f` | 3545 passed, 0 failed, 0 skipped; 5 deferred browser tests left out |
| Coupling | contract 6823, model 9, intrusive 0; no violation |
| Exported pack | holds every file its catalogue names and nothing from outside the game's folders |

The raw output is in `~/.claude/plans/tim-evidence/commit-check-3-2027-01-02/`.

**Approval and push.** The blind and the informed review both gave a Pass, with the SnapshotApproval on exactly `e3e7204f`. It was pushed to main as a fast-forward on `74edcf9e`. GitHub built and deployed that commit to Pages in run 53221295531, build mark 639344467861828513.

**Live playtest** on that build mark: 28 of 28 checks passed, at about 61 frames a second. The films of Pool cue and Airlift show what they should. The six films with a Hold timer failed in the film tool and not in the game. They are repeated with the repaired tool, in the slice `e2e-typed-lint-2`.

**Planted faults,** in a scratch copy, each reported: a new member over a limit, a listed member that got worse, one that got better in two metrics, an entry whose file is gone, and a file in no log. The offered list lowered exactly the improved entries.

**GitHub's build job.** Since `49272c4d` no build uses a shared compiler server, so each compile there starts the compiler anew.

| Step | `e0e4c549`, run 53175727518 | `49272c4d`, run 53178830418 | `e3e7204f`, with this change, run 53221295531 |
|---|---|---|---|
| C# static gate | 462 s | 737 s | 386 s |
| Publish production browser bundle | 705 s | 865 s | 761 s |
| Other steps | 67 s | 86 s | 77 s |
| Whole job | 20 min 36 s | 28 min 12 s | 20 min 24 s |

One run each, so the missing server fits the numbers but is not proven as the cause. On the development machine the builds took 240 s with a server of their own and 408 s without. Nothing else runs on GitHub's machine, so one server for the job disturbs nobody. **The first run on GitHub was to decide:** the change would have failed if those two steps had not got shorter than in run 53178830418, or if the publish step had been killed. Both got shorter and neither was killed, so the change met its condition.
