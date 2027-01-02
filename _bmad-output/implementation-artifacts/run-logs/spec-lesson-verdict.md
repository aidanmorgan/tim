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
