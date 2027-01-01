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

## E4 Repair after the first review

- Reviews of 3c119e65: blind Pass, informed Fail with two repairs. `origin/main` at b1b121d7 merged first (e2d4476e); rules read.
- The compiler refused a part without a body as soon as it bound any geometry, also a port, which admission allows. That term is gone. Admission still refuses a collider, hinge or rim binding on such a part with `UnresolvedReference`, now tested.
- The put-down beside a resized Conveyor's moved wheel is tested, with the default size as control. The code was right; only the proof was missing.
- Added as well: a Run of a 1 x 4 m and of a 10 x 0.6 m Conveyor, and of a 6 x 2 m one turned by 90 degrees. A literal null for `GeometryBindings` is refused with `JsonException` when the bundle is read; a test now says so.
- The game has no command that copies a part, so there is no copy that could lose its size.
- The Motor's belt that looks crossed at 10 x 4 m is in deferred work, with the treads.

| Check | Commit | Result |
|---|---|---|
| IndependentSignalCompositionTests, ConveyorTests, PutDownTests, SignalBundleValidatorTests, BundleValidatorTests, before the repair | worktree on e2d4476e | Red: Failed 25, Passed 225, Skipped 0, Total 250. 23 are the compiler's refusal of the bodyless part; two were mistakes in the new tests (a missing setting, the end of a message), corrected |
| The same with the other signal, port, scene, placement and bundle classes (15 classes) | worktree on e2d4476e, as committed with this entry | Failed 0, Passed 882, Skipped 0, Total 882 (game 583, bundle 299) |
| `npm run lint:check` | the same | ok |

## E5 The full round, and the missing wire role

- The coordinator ran the full round on 5fb1ed6c (run 20270101T053208.8866240Z-c8fce76f). Its one failure was real: `WireEnumMirrorTests.EveryProductionEnumHasExactlyOneWireRole`, "GeometryTargetKind: no wire role".
- `GeometryTargetKind` now has the role `NoRecord`, beside `GeometryComponent`. Checked first: the wire schema, the TypeScript, the Simulation project and the web project do not name it, no code converts it to or from a number, and the engine uses it only to place ports and rims while it compiles. The three deleted bindings had no enum of their own, so no old entry remains; the guard itself refuses one. The guard is unchanged.
- The registration check missed it because neither its list of classes nor the changes that call for it named enums. `docs/delivery-workflow.md` now names both, and the same words are in the loop protocol and the role card. The impact rules (`tools/E2eRunner/ImpactRules.cs`) select browser suites only and need no change.
- `origin/main` at 52f10d87 merged first (ad7f46ea).
- Why the other 13,453 passes stand: since 5fb1ed6c the changes are this one line in a test's table, documents and slice records, and from main `export_presets.cfg` and one test in `CSharpStaticGateTests`. No game, tool or build code changed. The classes that read the changed files ran again, below.

| Check | Commit | Result |
|---|---|---|
| Full local round, by the coordinator | 5fb1ed6c | Failed 1, Passed 13453, Skipped 0, Total 13454 |
| WireEnumMirrorTests, CSharpStaticGateTests with new compiler logs, and the 12 other classes that walk enums, types or production sources | worktree on ad7f46ea, as committed with this entry | Failed 0, Passed 1748, Skipped 0, Total 1748 (game 1637, bundle 111) |
| ExportedCatalogueFileTests, which reads `export_presets.cfg` | the same | Failed 0, Passed 20, Skipped 0, Total 20 |
| `npm run lint:check` | the same | ok |

## Terminal receipt — 1 January 2027 (playtest lane)

- **Published:** commit `e83b7724`, Pages run 53097103741, build mark 639343806215375073.
- **Live playtest: PASS**, accepted by the coordinator. Chrome through Playwright with a player's controls only, in the angled view. No page or console error.
- **Played on two later builds**, which both contain this work: `79bf418b` (Pages run 53099161731, mark 639343819778489958) and `6342a2bb` (Pages run 53106311789, mark 639343864352353873). The verdict covers these two as well.
- "Same" means that the picture of the bench differs by 0.00 %. A whole Run ended by itself after 30.0 to 30.3 s.

| Played | Mark ends in | Result |
|---|---|---|
| Length and Width typed: 10 x 4, 10 x 1.2, 1 x 4, 1 x 0.6 m and back to the default; the Resize squares to 5 m and 2.2 m | 9958 | PASS |
| A ball carried the whole belt and off its end at 10 x 4, 3 x 1.2, 1 x 0.6 and 10 x 0.6 m, a whole Run each | 9958 | PASS |
| Resized with the Motor's belt, a rope, a Weight, a Basket and a Wall on it; whole Runs; four Undos | 9958 | PASS, same |
| Numbers out of range refused with a message; squares stop at the ends of the range; Escape while dragging | 9958 | PASS |
| 6.644 x 2.551 m: Save, Load, Undo of the Load, two reloads, whole Runs | 9958 | PASS, same |
| − and + of Length; a loose ball, Domino and roped Weight on the belt while it is made longer, wider, narrower, and shorter from under them; three whole Runs; four Undos | 3873 | PASS, same |
| First load, Save, reload, leave and return, Load, a second tab; two Runs of 15 s | 3873 | PASS, same |
| A machine of 16 parts with two larger Conveyors joined by a belt; three whole Runs, one of them at 3 x 3.2 m; Save, Load, reload | 3873 | PASS, same |

**Older fault, not of this slice:** the Motor's belt stays behind while a part is dragged, with the Move arrow as with the Resize squares: [deferred work](../deferred-work.md#belt-follows-the-preview).

**Small things:** the selection ring does not grow with the Conveyor and lies across it as an arc; "Belt per turn" starts at 0.6666667, and − and + do not lead back to it; a size set without Shift shows seven decimals; parts hang in the air on the bench when the belt is shortened from under them, and fall at Run.

**Not tested live:** a part carried from one Conveyor onto the next, so the larger machine does not show the second Conveyor at work; the front view; frame rate.
