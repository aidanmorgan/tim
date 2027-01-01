# Run log: conveyor-dimensions

Append-only. Contract: [spec-conveyor-dimensions](../spec-conveyor-dimensions.md). Entries are cited by anchor.

## E1 Start, probe and scope

- 1 January 2027. Branch `conveyor-dimensions`, started from 48a3c5ea; `origin/main` at 1a60888e merged before the first edit. Rules read.
- The capability probe is in the contract. It found no need for a new wire record or a changed substep order.
- Coordinator decisions, 1 January 2027: one list of bindings replaces the three, and all their users move in the same commit; the moving treads and the arrow are a slice of their own, with no still treads; the hinge argument of `engine/gpu/RopeSections.cs` may change so that every reader of a hinge gets it at the part's settings.
- Scan for readers of declared hinges, rims, ports and colliders that would pass the list by: one more was found, `PlacementPose.Rest`, which read a free part's colliders at the default size. It is acceptance row G2.

## E2 The one list, and the red tests

- The three bindings and their readers are gone; 13 packages moved to the one list, and the Conveyor still had none.
- First round of the classes that read the list: 9 of 3,085 failed. Eight were one real fault of this change: a resize preview wrote the package's pose over every body, also over a pose the machine had given (a Springboard's collapsed plate). `MachinePart` now moves only the bodies whose own pose the new settings change. The ninth, `RopeTests.CutDuringAnotherPauseKeepsItsRealBusyOutcome`, met the wall-clock limit of a save that another test had started, with the Mac at a load of 15; it passed in the next round.
- A scan of the built bundle for settings that change nothing found only the Conveyor's Length and Width.

| Check | Commit | Result |
|---|---|---|
| `tools/BundleElements.Tests`: BundleValidatorTests, BundleRoundTripTests, SceneGeometryExtractorTests, PortLocatorTests | worktree on 1a60888e | Failed 0, Passed 314, Skipped 0, Total 314 |
| PalettePlacementTests, RopeTests, PlacementPoseTests, ConveyorTests, ConveyorArtTests, before the Conveyor's own bindings | worktree on 1a60888e | Red as expected: Failed 14, Passed 1305, Skipped 0, Total 1319. All 14 are the new or extended Conveyor tests |

## E3 The Conveyor's dimensions, checks and Chrome

- The mechanism with all its users is 2cb0b13a; the Conveyor's own bindings and tests are 7ecdc158.
- First round with the bindings: 3 of 472 failed, all in the tests. Two scenes put the Motor inside the longer belt, and the parity test did not apply a setting to a moving body's collider. Both corrected.
- The maintainability gate found `PlacementPose.Rest` one branch worse; the height scan is now a function of its own. `BundleValidator.EntryCheck.Port` and `CompileBodies` came below the limits and left the complexity list.
- On the rope test in E2: that its failure came from another test's save under load is a reading of the message, not proven.
- Chrome: the session has no Playwright connector, so the repository's own player (`tools/e2e/playtest-player.ts`, installed Chrome, pointer and keyboard only) played the local web publish of 7ecdc158 in the angled view. Battery, Motor by belt, Conveyor and ball at 3 x 1.2, 10 x 4 and 1 x 0.6 m, typed in the settings: the part, its outline and the Motor's belt follow on the bench, the ball is carried off the end in each Run, and Back to building restores the 10 x 4 m machine. No console, page or network problem. Pictures: `.tools/conveyor/pictures/` (local). Not tried in Chrome: the Resize handles and Save and Load.

| Check | Commit | Result |
|---|---|---|
| Registration check with the Conveyor, Weight, placement and scene-geometry classes, compiler logs of the same commit | 7ecdc158 | Failed 0, Passed 3071, Skipped 0, Total 3071 (game 2447, bundle 408, runner 96, coverage 92, worker guard 28) |
| Classes that read the list of bindings, rope-start classes, other catalogue walkers, parts that are driven with a Conveyor | 7ecdc158 | Failed 0, Passed 1986, Skipped 0, Total 1986; 10 further classes taken from the row above |
| `npm run lint:check` | worktree before 2cb0b13a | ok |
| `VerifyPolicy.cs --maintainability` | worktree before 2cb0b13a | PASS, 127 listed, 0 violations |
| Commit hook | 2cb0b13a, 7ecdc158 | passed |
