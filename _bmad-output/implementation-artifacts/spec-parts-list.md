---
title: 'The parts list keeps its rows (PARTS-LIST)'
type: 'performance'
created: '2026-12-25'
status: 'done'
baseline_revision: '2715d877'
context:
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/docs/design/visual-and-ux-design.md'
  - '{project-root}/docs/design/worker-transport-and-lifecycle.md'
deferred:
  - summary: >-
      TAB-TO-PARTS-LIST: Tab does not lead from the menu button to the parts list.
    evidence: |-
      Seen in Chrome on the page of c2dc6485, and so on main 2715d877 before this branch. Deferred by the coordinator under Re-review scope. Destination: the package of spec-placement-cues.md.
    location: >-
      _bmad-output/implementation-artifacts/deferred-work.md
    severity: low
---

# The parts list keeps its rows

**Aim.** After Run is pressed the machine begins to move, also on a slow computer. With 131 parts on a processor slowed four times, the picture stood still for 1.2 to 1.5 seconds in most Runs.

**Cause.**

1. The page threw the whole parts list away and built it again whenever anything about it could have changed: before and after every command, and at every change of phase.
2. The answer to Run is often overtaken by the machine's first read. The world then stays in the phase Starting until it takes the next read. The page compared the phase with the last one it had shown, never noted Starting as shown, and so refreshed everything again at each step.
3. That comparison ran in Godot's physics step. Godot makes up for a late frame with up to eight physics steps, so each rebuild caused more of them.

**Changes.**

1. *The rows stay.* `ui/WorkshopPalette.cs` builds the rows once for an inventory. After that only what a row shows changes: its count, and whether it can be chosen. The rows used to lose the keyboard whenever they were built anew; now it is a rule. A row pressed with the mouse or a finger never keeps the keyboard, whether it is grey or not. A row reached with the keyboard keeps it, also through a Run, until its part is placed; Enter chooses the outlined row, and Space is the key for Run and Reset alone and presses no button. Rows stay on while a change is on its way to the machine; choosing one then is answered in words and sends nothing.
2. *A phase on the way is shown once.* The list notes the phase in which it was last brought up to date. When a phase on the way ends, the list follows it, whichever phase comes next.
3. *Once for each drawn frame.* The page's look at the worker's reports moved from Godot's physics step to the drawn frame. Nothing on the page works in the physics step now. The physics itself runs in the worker and was never there.
4. *The test engine keeps an even clock.* `ATapOnAGlidingListOnlyStopsIt` failed once in this work. The list takes its speed from the length of the last frame of a swipe, and the tests ran in real time, so one late frame made the same swipe glide far more slowly. The one failure itself could not be repeated. The tests now start Godot with a fixed frame of a sixtieth of a second, so the load of the machine no longer changes the glide.

`physics_ticks_per_second` stays: nothing on the page depends on it any more.

| Row | Acceptance | Proof |
| --- | --- | --- |
| R1 | The list shows how many of a lesson's parts are left, and offers none that is used up | `ALessonCountsItsPartsDownAsTheyArePlacedAndUpAgainOnUndo` |
| R2 | The list is the chosen lesson's | `TheListFollowsTheChosenLesson` |
| R3 | Parts can be chosen while building and not during a Run | `PartsCanBeChosenOnlyWhileBuilding` |
| R4 | A wait for the machine leaves nothing behind on the page | `TheListFollowsThePhaseThatEndsAWait`: Reset gives the list back, and the machine's read ends the words of the wait |
| R5 | Enter chooses a part only from a row that the player reached with the keyboard, and not again after the part is put down | `ARowPressedWithMouseOrFingerDoesNotAnswerToEnter`, `APartIsChosenWithTheKeyboardOnce` |
| R6 | The rows are built once for an inventory | Architecture guard `GuardTheRowsAreBuiltOnceForAnInventory`: the player sees only the time it takes |
| R7 | Nothing on the page works in Godot's physics step | Architecture guard `GuardNothingOnThePageWorksInGodotsPhysicsStep`: it reads the assembly's types |
| R8 | A finger lifted on a list that was built anew presses nothing | `ALiftOnARebuiltListPressesNothing`; the list now changes from a lesson's to the free workshop's, because Reset no longer builds it anew |

**Measured.** Chrome on the development Mac, a local build with the same page code as `2715d877` and a local release build of this change, in turn, 131 powered parts, three Runs in a row, twice. The machine was shared with other work. Longest time that the picture stood still after Run was pressed, for each Run:

| Processor | Before | After |
| --- | --- | --- |
| Slowed 4x | 233, 1417, 1300, 1500, 1267, 1167 ms | 133, 133, 117, 150, 150, 117 ms |
| Normal | one gap of 50 ms in six Runs | none over 40 ms |

**Played.** On a local release build of this change, by mouse and keyboard, before the review's repair of the keyboard rule: the counts of "First principles" go from 2 to 0 and back to 1 with Undo, the row is grey during the Run, Space runs the machine after a part is put down, the lesson is solved twice, and the free workshop's list comes back. Nine pictures of these steps show the same as on the build before; only the running clock differs. No console problem.

**Left.** The gaps of 100 to 150 ms at 4x: the worker's schedule is decoded, encoded again and compared, all parts are placed, and the first pictures are drawn. The grey row is Godot's own look for a disabled button, and its text moves by two pixels; it was so before.

**Out of scope.** The numbers on the loading screen and a file that is sometimes downloaded twice: the next slice.

## Review Triage Log
Only the point left open in the last pass stands here.

| Pass | Finding | Reason | Evidence | Destination |
| --- | --- | --- | --- | --- |
| `c2dc6485`, all four reviewers Pass | `[low]` `[defer]` Tab does not lead from the menu button to the parts list | outside the last repair and what it directly affects; as old as main | Chrome, page of `c2dc6485`; so on main `2715d877` | `spec-placement-cues.md` |

The coordinator decided this on 26 December 2026 under Re-review scope (owner decision, 21 November 2026). Details in `deferred-work.md`.

## Publication receipt, 26 December 2026

Published in `3fee2812` together with placement. The receipt stands in [spec-lesson-goal-hotfix.md](spec-lesson-goal-hotfix.md#publication-receipt-26-december-2026).
