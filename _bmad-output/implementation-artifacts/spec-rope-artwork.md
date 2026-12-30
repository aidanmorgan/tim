---
title: 'Draw and cut a rope by its connection'
type: 'bugfix'
created: '2026-12-25'
status: 'in-review'
baseline_commit: 'bed5c2e9'
---

# Rope artwork by connection

## Fault

On the live site a rope tied to an Impact lever was never drawn, the page reported "Missing committed rope observation", and the lever
offered no Cut. The page looked for a connection's rope by comparing the rope's two body ids with the two part ids. The lever's ties lie
on its beam, a second body of the part, so nothing matched. Two ropes between the same two parts matched twice.

## Rule

A rope connection names one installed span: the span between the bodies and body-local anchors that its two sockets resolve to
(`MachineWorld.RopeOf`). Drawing, the Cut choice and Cut all ask it. Disconnect removes the authored connection itself, as before.

- The committed observation, the wire schema and the simulation do not change.
- Limit: two ropes that join the same two anchors of the same two bodies are not told apart. That needs two sockets of one body at one
  point on both parts; no delivered part declares two rope sockets at one point.

## Length

Review of 84a29a20 found that a new rope was measured from the part's pose, not from the beam that carries the tie: 0.89 m too long at
+30 degrees and 0.91 m too short at -30. A new rope is now as long as the distance between its ties, each placed on its own body where
the compiled scene starts that body. `ElementPortCatalogue.Anchor` names a socket's body and place for both this and `RopeOf`.

A tied rope keeps its length when its part is moved, turned or configured, the tilt included, and is measured again only when it is tied
again. A part moved closer leaves slack; a part moved away leaves the rope too short, and it pulls when the Run starts. This is the
present rule and does not change.

Not in this slice: `SocketWorld`, the end of a signal or power wire, uses the part's pose. It needs the body's present pose, not its
starting pose, and no delivered part has such a socket on a moving body.

## Acceptance

| # | The player sees | Defect it excludes | Test (`RopeArtworkTests`) |
|---|---|---|---|
| 1 | The ropes of a lever run from its ties to a Weight and to a Rope anchor in Build, while the beam turns, and after Reset; Cut on the lever takes the chosen one | Not drawn, no Cut, or drawn to the resting tie | `RopesOfAMovingBeamAreDrawnFromItsTiesAndCutTakesTheChosenOne` |
| 2 | Two ropes between the same two levers are both drawn, and Cut takes the chosen one | One drawn twice, or the wrong one cut | `CutTakesTheChosenOneOfTwoRopesBetweenTheSameTwoParts` |
| 3 | A rope from a lever over a Pulley has knots at its two ends only, and Cut on the Weight takes the Weight's span | A knot on the wheel, or none on the beam | `ARopeFromABeamOverAPulleyIsKnottedOnlyAtItsEndsAndCutTakesTheChosenSpan` |
| 4 | Anchor to Weight, and anchor to anchor over a Pulley, stay as they are | A regression of the single-body case | Existing rope tests in `WorkshopIntegrationHarnessTests` |
| 5 | A rope from a lever tilted 0, +30 or -30 degrees to a Rope anchor or a Weight is as long as its gap, and the lever rests when the Run starts | A slack rope, or a lever that jumps | `ARopeTiedToATiltedBeamIsAsLongAsItsGapAndLeavesTheBeamAtRest` |
| 6 | The same over a Pulley, span by span | A first span 6 cm short, which turns the lever | `ARopeFromATiltedBeamOverAPulleyIsAsLongAsItsGapsAndLeavesTheBeamAtRest` |
| 7 | The rope follows a lever that is tilted after tying, as after a move ([PLAY-MOVE-PULLEY](spec-play-move-pulley.md)) | A tilt that follows another rule than a move | `ARopeFollowsTheBeamThatIsTiltedAfterTying` |

Rows 1 and 3 run with the connection made in either direction, row 2 has one rope in each direction, and row 5 measures both ways.

## Release note

Ropes tied to an Impact lever are now drawn and can be cut. A new rope tied to a tilted lever has the right length. A rope already saved
from a tilted lever keeps its old, wrong length until it is tied again.

## Merge with main 727a140a

No conflicts. One file changed on both sides, `engine/MachineWorld.Gpu.cs`: main deleted the presentation telemetry there, and nothing
here used it. None of the parts of element batch 1 has a rope socket, so no test rope was added.

## Results

- **Full local round on `ae395d12`** (the merge), clean tree before and after: 10,429 passed, 0 failed, 0 skipped (CuriousContraptions.tests
  9,512; BundleElements.Tests 382; E2eRunner.Tests 378; Coverage.Tests 140; WorkerAotGuard.Tests 17). Five builds without warnings, diff
  check clean.
- **Maintainability on `ae395d12` failed** with one violation that came with main's memory hotfix: `WorkshopObservation` in the game
  project used `NewestRecords`, a class of Core. `6f23b9c8` moves that file unchanged to `CuriousContraptions.Abstractions`, which both
  projects reference.
- **Checks on `6f23b9c8`**, clean tree before and after: five builds without warnings, maintainability 0 violations, diff check clean,
  commit hook 162 passed. 44 classes that use diagnostics or observation, or read the project structure, with the static gates and
  `RopeArtworkTests`: 2,172 passed. The four small test projects: 917 passed. 0 failed, 0 skipped.
- **No second full round:** `6f23b9c8` moves one file between projects and changes no behaviour.

## Chrome on `6f23b9c8`

Release bundle served locally on 25 December 2026, played in the angled 3D view with pointer and keyboard only. No error text, no fault
line and no console message in any of the six scenes.

| Scene | What Chrome showed |
|---|---|
| A level lever, a Weight on one end and a Rope anchor below the other; Cut on the lever, first button | Both ropes drawn in Build and during the Run. The Weight falls, and the anchor's rope stays |
| The same, second button | The anchor's rope goes. The lever tips and carries the Weight |
| The same, cut while paused | "Cut queued", and nothing moves. After Resume the anchor's rope goes |
| Reset after each of the three, then a second Run | Both ropes are back, and the picture is the one before the Run |
| A lever tilted +30 degrees, tied to an anchor from its low end, and from its high end | The rope is straight. From 0.15 to 5 s after Run the lever does not move |
| A lever tilted -30 degrees, tied to an anchor from its high end | The same |

Stopped attempts:

- The first Release bundle, of `ae395d12`: several MSBuild child processes exited while assemblies were trimmed (MSB4166), without a
  compile error. The cause is not proven; the Mac's swap was nearly full. The bundle of `6f23b9c8` was built with at most four processes.
- The first play of two scenes: the playing tool assumed the wide opening view, and this build opens with the close one. Its click missed
  the bench and the game refused the placement. With the right view both scenes played.

## The Cut button during a Run

Chrome on `6f23b9c8` showed that after a Cut during a Run the button still read "Cut rope", could be pressed again, and the status line
said nothing; the rope itself was cut. The fault is older than this slice. The page dropped the answer to a Cut whenever it had drawn a
newer state before the answer came, which nearly always happens during a Run and never while paused. A refusal was dropped in the same
way. `7c2fdb88` repairs it: a Cut counts as queued from the press until the machine shows the rope cut or refuses it.

| The player sees | Test (`RopeArtworkTests`) |
|---|---|
| During a Run the chosen rope reads "Rope cut" and takes no press; the other can still be cut; after Reset and in a second Run both read "Cut rope" | `ACutInARunningMachineIsShownOnTheChosenRopeOnly` |
| A Cut that the running machine refuses is told | `ACutRefusedByARunningMachineIsToldAndLeavesTheOtherRopeUsable` |

- All five cases of the two tests failed without the repair.
- **Checks on `7c2fdb88`**, clean tree before and after: five builds without warnings, maintainability 0 violations, diff check clean,
  commit hook 162 passed. 52 classes, those of `6f23b9c8` and the page's: 2,682 passed. The four small test projects: 917 passed.
  0 failed, 0 skipped. No second full round, because only page code changed.
- **Chrome on `7c2fdb88`**, Release bundle, a lever with two ropes, no fault line and no console message. During the Run the first button
  goes to "Rope cut", a second press on it does nothing, and the second button then cuts its own rope; the same in a second Run after
  Reset. Cut while paused reads "Cut queued", and "Rope cut" after Resume. The first paused play ended with "no button", because the
  playing tool's Escape after Resume had deselected the lever; with the lever selected again the button was right.

## A press before the last answer

Review of `ea63acfd` reproduced two older faults. Reset, Pause, Resume or Step pressed while a Cut or a changed control had no answer
yet met "A Workshop command is pending": the press was lost, and a fault was shown or logged. And a panel drawn anew while Resume or Step
waited kept "Set speed" off for the rest of the Run.

One rule in one place (`WishAsync`, `RunWishes`) now takes every press that commands the machine: Run, Reset, Pause, Resume, Step, a
changed control and a Cut.

- One line, first in, first out, and every press is sent in its turn: only the machine knows whether it runs, because the page's last
  picture can be older. When a press would change nothing (Pause on a paused machine, anything on a machine that has ended), the machine
  refuses it as `WrongPhase`, or as `StaleGeneration` for a Resume or Step sent to a machine that runs on, and the player reads nothing
  of it. The page itself drops only a rope that it has already cut, and everything but Reset after the simulation has stopped with a
  fault. No press takes another back.
- The words of any other refusal stand until the line is empty; they are not written over by the presses behind it.
- A newer value replaces the value of the same control only when that is the last in the line.
- Reset empties the line and goes next; nothing is taken after it. A stopped machine can still be reset.
- When a Run is refused, every press that waits behind it goes with it, a Reset too: there is no machine for them, and the player can build at
  once.
- The line is open from the player's press on Run until a Reset is done or that Run was refused (`RunWishes.IsOpen`). While it is open every
  press is taken, whatever is drawn or unanswered, and Space and the Run button are a Reset; the Run button reads "Back to building" from
  the press on. Pause, Resume, Step, a Cut and a changed control are off when the line is closed, once Reset is asked, and after the Run has
  ended or the simulation has stopped, when only Reset is left. A part can be chosen from the press on Run too.
- In Build, Run and Reset are off while an edit or a save is on its way, because they are not taken then. An overdue edit keeps Reset on,
  to cancel it.
- How the buttons look follows from the line and the machine alone (`ShowMachineControls`), on every change of either and on every frame.
  A waiting button looks pressed; a waiting control of the selected part says "queued". There, too, the panel of the selected part is
  drawn anew when it changes between building and the machine.
- A run control is off only when its part is locked, whatever is on its way.
- Reset behind an overdue command also asks the worker to cancel it. The worker cancels only an edit or a Reset that it still prepares. An
  overdue Run, Cut or changed control is finished (the worker answers `AlreadyCommitted`), and the Reset follows.

Two reviews of the first form of this rule, `da930665`, found faults, because its line let presses take each other back:

| Fault in `da930665` | Test (`RunCommandOrderTests`), failing there |
|---|---|
| Orders of Pause, Resume and Step ended in the opposite state, or lost a Step | `WaitingPressesEndAsTheSamePressesOneByOne`: all 39 orders of up to three presses, in every setting, against a simple model |
| Pause, Resume or Step in Build: the next part placed was refused as busy and gone without a word | `APlaybackPressInBuildDoesNotLoseThePartPlacedAfterIt` |
| A part chosen while Reset waited kept "Cut rope" in Build, where it takes the player's rope away | `APartChosenWhileResetWaitsShowsItsBuildPanelInBuild` |
| A newer speed took the place of one asked before a Step | `ANewerSpeedReplacesOnlyTheLastPress` |
| "Cut queued" stayed after the worker was lost or the Run had ended | `ALostWorkerLeavesNothingQueued`, `AnEndedRunLeavesNothingQueued` |

Review of the second form, `745595b7`, found that the page judged by the phase that it last drew. After Run or Resume that phase is old until
the next frame, so a Pause pressed at once was dropped and the machine ran on:

| Fault in `745595b7` | Test (`RunCommandOrderTests`), failing there |
|---|---|
| A waiting Pause was lost when the machine had moved on before the answer was read | `WaitingPressesEndAsTheSamePressesOneByOne`, the settings with ticks before the answer |
| Pause pressed after the answer to Run but before the next frame was not taken | the same test at `Moment.Answered` |
| The words of a refused Cut were written over at once by the next press | `ARefusalStaysReadableUntilTheNextPress` |

The worker allows this: a refused Pause, Resume or Step changes neither phase nor revision and costs no tick. A refused Pause on a running
machine starts its tick loop again.

Review of the third form, `cd087fbe`, found the same fault once more: a press was still judged by the drawn phase and by whether an answer
was missing.

| Fault in `cd087fbe` | Test (`RunCommandOrderTests`), failing there |
|---|---|
| Pause, Resume and Step were lost while Run was drawn but not answered | `WaitingPressesEndAsTheSamePressesOneByOne`: all 39 orders at each of four moments of Run and of Resume |
| Reset, Space and the Run button were lost there, also behind an overdue Run | `TheWayBackIsTakenAtEveryMoment`, `AnOverdueCommandIsFinishedAndTheResetFollows` |
| A part could not be chosen, cut or set before Run was answered and drawn | `APartCanBeChangedAtEveryMomentOfRun` |

Review of the fourth form, `822a8288`, found one fault: after a refused Run the presses behind it still went to the worker, and a part placed
at that moment was lost without a word. Closing the line now empties it (`RunWishes.Close`). `ARefusedRunLeavesTheBenchUsable` failed there
with Pause, Step, a changed speed, a Cut and a Reset waiting.

In Chrome a Reset pressed just as the Run ended by itself was lost; the level cannon's Chrome run saw it once (`dominoLiesLevel`,
`final-barrels.log`). The Reset names the Run that the player sees, and the worker refuses it as stale
when that Run is over. `MachineWorld.ResetWorkshop` now sends it once more (repair of the ENGINE-ONE-TICK lane, `8295b37d`). For the line it is
one wish: nothing is taken between the two, and the line closes once, after the last answer. Tests:
`AResetThatMeetsTheRunsOwnEndStillReturnsToTheBench` (`RunLengthTests`) and, on the page, `AResetThatMeetsTheEndOfTheRunIsOneResetForThePlayer`.

`RunCommandOrderTests` runs the page over the browser client with answers held back.
`AnOverdueCommandIsFinishedAndTheResetFollows` with a Cut passed on `da930665` already; it fixes the order Cut, Cancel, Reset. `ResumeTakesBackAWaitingPause` went with the rule that it tested.

**Checks on the source of this commit:** five builds without warnings, maintainability 0 violations, diff check clean. 54 classes: 2,864
passed; the four small test projects: 917 passed; 0 failed, 0 skipped. Chrome follows on the merge with main.

## Open

- Remote build and deployment are unverified, and the live playtest follows publication.
