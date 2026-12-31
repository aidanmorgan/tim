---
title: 'Tests that prove the same thing twice are removed, and two wasteful tests are cheaper'
type: 'chore'
created: '2026-12-31'
status: 'in-progress'
baseline_commit: 'e018a413fe75711a967e68fa789f552fcadf4c61'
review_tier: 'to be set by the coordinator (tests only)'
---

# Contract

Owner, 31 December 2026: "Let's work out how to partition the tests ... to speed things up and prevent them being run repeatedly - also check that we do[n't] have duplicate tests that are testing the same thing", "Without sacrificing quality".

**Behaviour.** No assertion and no distinct input is lost. A test goes only when a named test that stays holds everything it proved.

**Required now**
1. The distance search of `WorkshopPhysicsLawHollowTests.SurfaceGap` costs less, stays within its own bound `OracleError`, and takes nothing more from production code than before.
2. Compiled sources are shared between the three source guards only if that saves at least 15 s in a real round at an acceptable memory cost.
3. The duplicates named in the table are removed or merged.
4. No test class reads the bundle, the registry or a law body when it is initialised, because the test fixture may not exist yet.

**Not here.** Production code; tolerances and bounds; `ElementIsolationTests.cs`; `WorkshopPhysicsLawTests.cs`; the logic gate and pipe bend rows; the 600 ticks of `RowKernelDiagnosticsTests`; the lesson solve rows and the 120 Hz replay, which are controls beside their positives.

# What changed

Seconds are the sum over a test's rows, from two scoped rounds with 2 processes: the first on the unchanged baseline, the second on the merge with element batch 3. The Mac was shared with other lanes in both, so a difference of a few seconds, or of a factor of two in a test that starts builds, is not evidence.

| Test removed or changed | What holds each assertion now | Before (s) | After (s) |
|---|---|---|---|
| `WorkshopPhysicsLawHollowTests.TwoMovingHollowPartnersExchangeMomentumWithoutCreatingEnergy`: cheaper `SurfaceGap` | The same test, same 12 rows, same assertions and bounds | 153.9 | 30.3 |
| `EventRingProducerTests.FormerProducerLimitAdmitsWithoutAllocatingHypotheticalEvents`: row 8738 removed | The same test with 8739, one more than the former limit. The engine has no limit at either number now, so 8738 takes the same path | 22.0 | 6.8 |
| `WorkshopWireBuildTests.AnUnchangedSchemaAndCompilerSelectionDoNotRegenerate`: three rows are one test, 5 builds instead of 9 | The same test: one unchanged rebuild, then each of the three inputs touched alone after a build that left everything current; the message names the input | 16.1 | 7.9 |
| `WorkshopWireBuildTests.StandaloneGeneratorsPreserveSdkArtifactLayoutsWithoutNode`: row (false, false) removed | The rows on pipe-and-space paths, mixed and not. Plain paths: `ANonIncrementalBuildRegeneratesAndCompiles` (ExternalArtifacts, MixedArtifacts). The build targets have no branch on the path | 14.8 | 12.0 |
| `WorkshopWireBuildTests.ACheckoutPathWithASpaceBuildsACompleteModuleSet`: removed | Its assertion moved to `RuntimePathsAndAdmissionIgnoreGlobalAndInheritedRedirections`, whose checkout path has spaces | 2.3 | 0 |
| `WorkshopWireBuildTests.ACleanCopyGeneratesEverySchemaTypeAndCompiles`: removed | Its five assertions moved to `AssertSdkAccessorRebuild`, so `ANonIncrementalBuildRegeneratesAndCompiles` makes them on a clean copy in all three layouts | 2.7 | 0 |
| `WorkshopWireBuildTests.ANonIncrementalBuildRegeneratesAndCompiles`: takes those assertions | Itself | 15.4 | 23.7 under load, 14.0 alone |
| `PutDownTests.NoPartStandsInTheMaterialOfAnother`: an identical position and rotation is examined once | The same test and rows; the examination depends on nothing else that varies | 10.2 | 16.3 under load, 8.2 alone; no saving shown |
| `F32BehaviourIdentityTests.EveryCurrentLessonHasAnExecutedScenario`: removed | `LaunchLessonSolveTests.EveryPlayableLessonHasAnExplicitExecutedScenario`, the same comparison of the same lists | 0.002 | 0 |
| `F32SaveBoundaryTests.EightKnotsAreAMissingFieldAtTheSaveBoundary` and `AnEmptyKnotVectorWithoutTheDeprecatedSlotIsToldItsCount`: merged | `F32SaveBoundaryTests.FewerThanNineKnotsAreAMissingFieldToldTheirCountAtTheSaveBoundary`, rows 8 and 0, each with its literal message | 0.001 | 0.001 |
| Static values that needed the fixture are computed properties: `TrampolineTests.DominoToppling`, `WorkshopPhysicsLawPrismaticTests.TileHalf`, `WorkshopPhysicsLawHollowTests.Rb`, `BenchEdgeTests.Radius` and `OnDeck`, `PositionEdgeTests.Plain`, `ActivationTestTicks.EmptyScene` (the shared `CompiledSceneFixture.EmptyWorkshop`, compiled once on first use), `BundlePortsTests.Instances`, `HollowElementTests.RollingBoreAllowance`, `PalettePlacementTests.KeptLevel.Level`, `WorkshopTraceTests.Construction`, `SpiralPipeTests.Placed` (came with element batch 3) | The same tests | not a saving | not a saving |

# Run log

- **Before** (unchanged e018a413, 15 classes): Passed 1382, Failed 0, Skipped 0, Not run 0; 8:28; load 14 at the start, 57 at the end.
- **The distance search.** A cell is now dropped when it cannot improve the best value by more than `OracleError`, and a cell's radius is half its diagonal instead of half the sum of its sides. The best value is always a sampled surface point, so it is never below the exact value, and the dropped gain never exceeds `OracleError`. Compared once with the old search on all 1,446 poses of the 12 rows: largest difference 0.024 mm against the bound of 0.15 mm; cells 1,884 million to 452 million; 262.8 s to 69.3 s in one process. The old search and the comparison are not kept. The measure `HollowSolid.Distance` is production code, as it was before this slice.
- **The three source guards: not shared.** In a round of 4 processes only `WireEnumMirrorTests` and `GameFloatGuardTests` run in the same process. Sharing their compiled sources saved about 9 s of processor time (96.8 to 88.0) and raised peak memory from 1.4 GB to 5.7 GB. The trial was taken out again.
- **Initialisers.** A temporary probe ran the class initialisers of all five test programs without the fixture. On the merge it ran 673 of 679. The other six are in `CuriousContraptions.tests`: five are caches that the compiler makes for lambdas in generic methods, which cannot run without a type argument and hold only an empty instance, and `PalettePlacementTests.PackedRootObservation` crashes without the engine because it makes Godot `StringName` values; it reads no bundle. An earlier count, 364 of 591, was wrong: it left out the initialisers that ran before that crash. Before: 10 classes failed on the bundle, the declared bodies or the puzzle catalogue, and `SpiralPipeTests` made it 11 after the merge. After: none.
- **First check** (25 classes, before the merge): Passed 2807, Failed 0, Skipped 0, Not run 0. Then `EmptyScene` was changed to the shared scene, and its six classes, the source guards and the static gate ran again: Passed 588, Failed 0, Skipped 0.
- **On the merge with 021f595e** (26 classes: those changed, those that use a changed helper, the source guards and the static gate, with five fresh compiler logs): Passed 2825, Failed 0, Skipped 0, Not run 0 (881 cases); 9:08; load 29 at the start, 21 at the end. This is not comparable with the total before, which ran 15 classes.
- **On the merge with the lint rules, 3aeda275** (commit 64ad1ecf; 30 classes: the same, the other source scans and `BundlePortLocatorTests`; five fresh compiler logs): Passed 2953, Failed 0, Skipped 0, Not run 0 (914 cases); 10:15; load 68 at the start, 33 at the end. The new lint rules report nothing in the changed files. The probe ran 672 of 678 initialisers, with the same six left out and none failing. Seconds in the order of the table's timed rows: distance search 29.0, former producer limit 7.7, unchanged schema 12.8, standalone generators 11.9, non-incremental build 19.2, no part in another's material 17.0. The saving that every run confirms is the distance search, about 120 s, and the former producer limit, about 14 s.
- `npm run lint:check` passed. Maintainability gate passed with 0 violations.
