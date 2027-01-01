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
