# Run log: PANEL-NUMBERS

Append-only. Nobody reads it fully; a prompt cites the entry it needs.

## Entry 1 — the new tests on the old page (2 January 2027)

`PalettePlacementTests` with `PanelNumbersTests.cs` on the page of `8f048ce6`: 1282 tests, 1261 passed, 21 failed, 0 skipped.

- All 21 failures are cases of the new file. `AMousePressScrollsNoList` passes: it is the control for F2 and guards the repair.
- Seen on the old page: a Wall at 5 m became 8 m wide (typed) and 7.5 m (by its square); `99` with − or + became 2.8 or 3.2; the Menu moved the
  height field by 106 px and hid Remove; Undo closed the panel; 0.6666667 stood in the field.
- Five cases failed for a wrong reason: the helper `StepOnce` sent the press and the lift but not the click between them, so nothing stepped
  (the four of `AStepAtALimitSaysTheLimit`, and `SizeGiven.Stepped`). The helper now sends all three, and the case at 0.45 m starts at 0.41 m, from
  where one step reaches the limit. They are red by reading: the old page had no words for a step at a limit and no check of the bench.

## Entry 2 — green, before the commit

First round on the repaired page (`PalettePlacementTests`, `PlacementPoseTests`, `CounterTests`, `StandingWallTests`): 1357 tests, 5 failed, 0 skipped.
Each was a test that had to follow the new rules, or a fault of the new test:

- Three compared the field's text with the full number (`1.234567`, `1234.5677`). `ShowsTheMachine` now compares the number in the field to the
  hundredth it shows; the stored value is still compared exactly where it is set.
- `APartInTheAirKeepsItsHeightWhenItsSizeChanges` grew a ball to a radius of 6 m on a bench that is 8 m deep. F1 no longer takes that. It now uses 3.9 m.
- `ThePageSaysWhenOnePartReachesIntoAnother` changed the depth of the work layer, which moves no part. It now moves the Wall with the keys.

Second round (`PalettePlacementTests`, `WorkshopHintTests`, `WorkshopIntegrationStartupTests`): 1322 passed, 0 failed, 0 skipped. `lint:check` passes.

## Entry 3 — on the commits

- `1f22f1d1` holds the slice; `56b793ce` merges main (`184ffe3e`, strand friction). Both passed the commit checks.
- Five compiler logs of `56b793ce` were built without an error or a warning. Coupling: violations=0, canary PASS.
- Registration check, page classes and guards on `56b793ce`, run `20270102T094256.3576060Z-efcf83f1`: 3363 tests, 3362 passed, 1 failed, 0 skipped.
  `AreaTableMatchesEngineUiAndScenes` had no area for `engine/PlacementRoom.cs` and `ui/WorkshopRoom.cs`. Both now have one: all interaction, because
  sizes, moves and turns use them.
- The repair touches only that table of the browser runner, so only the tests of `tools/E2eRunner` ran again.
