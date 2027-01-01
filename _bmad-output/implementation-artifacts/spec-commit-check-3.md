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
- **Coupling stays a recorded run**, `VerifyPolicy.cs --coupling`, because it needs builds of its own. A SnapshotApproval now asks for a commit that went through the normal hooks, and for that run.
- **A Clean keeps the published site.** Every build with `--no-incremental` cleans first, and the web project's Clean emptied `AppBundle`, which a lane had published for its browser check. The gate run and the full round did this, not the commit check, which builds in a folder of its own.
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
| A finding names file, member, score and limit | `.ARefusedMemberIsNamedWithItsFileScoreAndLimit`, `.AMemberIsNamedAfterTheTypesThatHoldIt` |
| The short report of the check gives each violation as a finding of its own, with its place | `CheckCommandTests.EachViolationOfAGateTestIsAFindingWithItsPlaceAndItsWholeReason` |
| A file in no log is refused | `.EveryRepositoryCSharpFileIsCompiledByAProject` |
| A Clean keeps the published site | `PublishedSiteTests.ACleanKeepsThePublishedSiteAndRemovesTheBundleItWasMadeFrom` |
| The waiting message | `CommitHooksTests.ACommitThatWaitsSaysNothingUntilItsHolderHasWrittenItsNameAndThenNamesItOnce` |
| A preview on a used port | `IdentityTests.APreviewOnAUsedPortNamesThePortAndEndsWithItsOwnCode` |

# Measurements, 2 January 2027

**The split.** The names of all test cases were listed before and after. They are the same, except one rename from commit-check-2 and the new cases of the limits. In a fresh copy without Godot the moved project passed: 345 passed, 0 failed, 0 skipped, and no file was imported.

**The limits.** All 127 entries of the list got the same score from the new test as they hold. The test took 27 s at load 42.

**Planted faults,** in a scratch copy, each reported: a new member over a limit, a listed member that got worse, one that got better in two metrics, an entry whose file is gone, and a file in no log. The offered list lowered exactly the improved entries.

**GitHub's build job.** Since `49272c4d` no build uses a shared compiler server, so each compile there starts the compiler anew.

| Step | `e0e4c549`, run 53175727518 | `49272c4d`, run 53178830418 |
|---|---|---|
| C# static gate | 462 s | 737 s |
| Publish production browser bundle | 705 s | 865 s |
| Other steps | 67 s | 86 s |
| Whole job | 20 min 36 s | 28 min 12 s |

One run each, so the missing server fits the numbers but is not proven as the cause. On the development machine the builds took 240 s with a server of their own and 408 s without. Nothing else runs on GitHub's machine, so one server for the job disturbs nobody. **The first run on GitHub decides:** the change has failed if those two steps do not get shorter, or if the publish step is killed.
