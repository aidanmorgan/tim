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

## Entry 4 — repairs after the two reviews of `94a95b52`

Red first (`PalettePlacementTests`, 1300 tests, 12 failed, 0 skipped), by behaviour:

- Undo after Tab: 2000 typed after it changed the other field, and the Capacity stayed 3600 J. Only a field with a text that is not given keeps the
  keyboard now.
- A hold of + past the edge of the bench ended at 4 m with "at most 8 m"; a hold into the own limit ended with "Settings changed." when the answer
  came late. In Chrome that second fault came 10 times of 10. The words now name the number that the machine took, and stay when it takes the limit.
- A pipe that was joined to the start of an Airlift by a real drag "reaches into" it. Joined parts do not count any more.
- The words of a rope that grew took the place of the others. Two first versions of that test were wrong: the stand-in client has no rope to draw,
  and a tight rope follows its part without a word, so the rope is now 1 cm longer than its way. The machine refuses a Weight in a Basketball,
  because both move, so the other part is a Wall. It is red by reading: the submission wrote the rope's words alone and the caller returned.
- − and + from a number beyond the limit, and the saves, were green from the start. They close gaps in the tests.

The overhang of a part past the bench has one helper, `PlacementPose.PastBench`.

Green: `PalettePlacementTests`, 1300 passed, 0 failed, 0 skipped.

Chrome, Release build, angled view, a player's controls only, the pictures looked at:

- `94a95b52`: the six points and the five cases that were red by reading hold, apart from the two faults above (the late "Settings changed.", and the
  keyboard after Enter, Tab and Undo).
- With the repairs: 10 holds of 10 into 8 m and one into 0.4 m say the limit; 4 holds of 4 at the edge say "5 m here". After Enter, Tab and Undo, a typed 5
  goes to the width; a text in the height is dropped first. A pipe joined to a pipe and one joined to the Airlift say nothing of reaching. At
  1280 × 720 "Mass can be at most 6.75 kg here, so that it stays on the bench. The Weight now reaches into the Wall." stands whole on the line. No page
  faults. The words of a rope that grew were not played: no control on the page makes a rope longer than its way yet.

`cae5c0e0` holds these repairs. Recorded run on it, `20270102T112143.4757290Z-cea0f009`: 3435 passed, 0 failed, 0 skipped.

## Entry 5 — repair after the second reviews, of `cae5c0e0`

Both reviews found one fault: a hold of + past 8 m that also carries the Wall into a Basketball says only the limit. The press at the limit wrote
its own sentence over that of the change, and wrote it again when the answer came.

- Red on the page of `cae5c0e0` (`PalettePlacementTests`): 1309 tests, 4 failed, 0 skipped: the hold with the answer at once and late, another press
  at the limit before the answer, and a hold that also makes a rope longer. Two rounds before it did not count: in them the scenes were wrong (the
  buttons not laid out yet, the ball too near, the pipes 1.4 m thick).
- The row now knows that its last step found the limit, and the change of the setting puts limit, other part and rope together when it is done. A
  press at the limit alone goes through the same line and says the limit in its turn.
- Words that are said again after another change are left for what has no change of its own to speak for it: a refused text, the working depth, and a
  number of a Run.
- The crossing pipes, the press at a limit while another setting is on its way, and the limit in a Run were green from the start. They are controls.
- Green (`PalettePlacementTests`, `WorkshopHintTests`, `WorkshopIntegrationStartupTests`): 1349 passed, 0 failed, 0 skipped.

`6c3e5355` holds this repair and `d7a91e9c` merges main into it. On `d7a91e9c`:

- Recorded run `20270102T123525.9037170Z-6990d21c`: 3499 passed, 0 failed, 0 skipped. Coupling: 0 violations.
- Chrome, local Release build: 10 holds of 10 of + from 7 past 8 stay on "Width can be at most 8 m, so it is set to that. The Wall now reaches into the
  Basketball."; one more + at 8 says only the limit. No page faults. The words of a rope that grew were not played: no control makes one grow yet.
- The closing check passed it.

## Entry 6 — merge with connect-easily (`0806d814`)

- Two conflicts. An Undo says what connect-easily says of it and then gives the keyboard back to the number. A change of a part carries both its news
  and the revision at which its row of ropes began.
- Read where the two meet: a typed number goes in the line before a click on a strand or a tool, and a refused number stops that click. Escape, Enter
  and digits belong to the field while it has the keyboard; the tool stays in the hand. A tool in the hand closes the settings of the part, so the only
  number typed with one is the working depth. The design document has no number twice.
- New tests: a depth typed with a rope in hand, a wire or a tool clicked while a number is typed (taken and refused), and a number changed after the
  wire of its part was taken away. They show that the merge holds; the page needed no change for them. In the first round the first of them failed
  because its scene swiped the list with a finger while a rope was in hand; it now uses the mouse and the keyboard.
- `PalettePlacementTests`: 1374 passed, 0 failed, 0 skipped.
- Engine directories: the two slices changed different files. Here it is the geometry of placing a part, there the admission and compiling of ropes.
  Neither changed solver, collision, wire format or substep order, and neither uses what the other changed. So there is no full round.
