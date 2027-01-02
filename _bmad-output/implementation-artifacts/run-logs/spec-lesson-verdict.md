# Run log: two lessons that judge wrongly

Contract: [spec-lesson-verdict.md](../spec-lesson-verdict.md).

## R1 Both faults played natively (main `0a523e17`)

A probe, since deleted, played the 15 lessons through the production simulation at precision 0, 0.45 and 1.

- **The verdict.** With the stored solution of "Saved for later", tick 596 is the only tick before the solution at which nothing moves and no timer counts. Its second Delay box has ended; the Wound spring lets go at tick 597.
- **The vacuum.** With nothing placed, only "A change of lift" in `Vacuum` solves itself, at tick 87. No lesson does in `Standard`.

## R2 Red tests

On the old rule exactly the new tests fail, and nothing else in their three classes: V1 with the sentence at tick 596, V2 told at once when nothing moves, V3 with the sentence still there while the Balloon moves, V4 with the sentence between two signals, A1 and A2 and A3 with the vacuum in a lesson.

Three scenes were tried for V3 before the present one. A powered gate with a Fan never came to rest. Switching on the supply makes the line say so by itself. On a rope of 120 m the Weight never pulls, because bodies stop 64 m below the bench.

## R3 The repair, on main `5adf51d4`

- The branch had no commit of its own, so main came in by a fast-forward under the uncommitted work. Main changed none of the files of this slice and no agent rule.
- **V1 finds its moment by itself.** It draws every tick, notes those at which nothing moves and no timer counts, and fails if it met none. It names no tick, so the changed solver cannot leave it without its moment unseen.
- `IdentityExhaustionRefusesTheProposalWithoutUndoAndWideIdentitySucceeds` chose a vacuum in a lesson in order to have a step to undo. That choice is gone. The test now asserts that the refused parts left no step behind; the choice of air and its Undo stay covered by `AtmospherePickerEditsOnlyBuildStateAndUndoRestoresTheExplicitPreset`.
- **Texts about the control in lessons:** none in hints, help or `tools/e2e`.
- **The hook refused the first commit,** because the comparison of the air took `PuzzleCatalogue.Validate` to a complexity of 22. The comparison of the declared settings is now a method of its own, and the member's entry on the shrinking list is gone.

## R4 Recorded run on `4803fd03`

Run 20270102T050343.0558430Z-b718dbb0: every class that reads the lessons or the air, and the guards.

| Project | Passed | Failed | Skipped |
| :--- | ---: | ---: | ---: |
| `CuriousContraptions.tests`, 57 classes | 3,895 | 0 | 0 |
| `tools/Coverage.Tests`, 1 class | 8 | 0 | 0 |
| `tools/E2eRunner.Tests`, 3 classes | 116 | 0 | 0 |
| `tools/CodeGate.Tests`, 5 classes | 364 | 30 | 0 |

All 30 failures say that `CSHARP_STATIC_GATE_BINLOGS` is required: the run was started without the compiler logs. Those classes run again on the merge below, with the logs.

## R5 Main `5412e302`

The numbered line of commit checks, and the removal of unused code in `tools/Ownership`. It changes no file that the game or its tests read, so the game tests of R4 stand. One file of this slice was changed on both sides, the shrinking list, and Git merged it: both removals are in it.

## R6 The repair after the review

The blind review passed. The informed review failed the slice on the first two points below.

- **"As at first" compared every machine with the standard air.** One method of the catalogue now says which air a level has at first, and both the fresh level and the comparison ask it. Red before the repair: A5, "Start again" was on in an untouched lesson.
- **No test refused a lesson without an air.** A4 does. An unknown air was refused already; a missing field was refused without its name, which was the red half. The refusal now names the field for every authored record.
- V1 names its lesson. The sentence after the last lesson has a test of its own, `TheLastLessonSaysThatItWasTheLast`.
- V3 first asserts that the marked part has its name on the bench, then that the name is gone.
- **Rest between two frames:** the page receives no tick of the last movement. The limit stands in the contract, under rule 1.

Red run on `bac28bef` with the new tests, of `FallenPartTests`, `LaunchLessonSolveTests` and `PalettePlacementTests`: 1,317 passed, 2 failed, 0 skipped. The two are A5 and the missing field of A4.

Recorded run 20270102T061412.5602170Z-0d3e59cf on `a7600fed`, with the compiler logs: 4,498 passed, 0 failed, 0 skipped.

| Project | Passed | Failed | Skipped |
| :--- | ---: | ---: | ---: |
| `CuriousContraptions.tests`, 58 classes | 3,918 | 0 | 0 |
| `tools/CodeGate.Tests`, 5 classes | 394 | 0 | 0 |
| `tools/Coverage.Tests`, 2 classes | 40 | 0 | 0 |
| `tools/E2eRunner.Tests`, 4 classes | 146 | 0 | 0 |

It was built with `ImportDirectoryPackagesProps=false`, because the primary checkout already had its `Directory.Packages.props` and this lane did not.

## R7 Main `6d17d89f`

The sentence of the status line, and the exact package versions. One conflict, at the end of `TellGoal`: the verdict is said as the merged line says it, and the field `_reasonStands` is gone, because whether the verdict stands is read from the line. V5 is new: the words about a long wait cover a verdict, and the line must not bring it back once the machine has moved on.
