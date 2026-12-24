---
title: 'An edit leaves the bench running, and a belt is drawn with its wheels in every frame'
type: 'bugfix'
created: '2026-12-24'
status: 'published in part (7b368b41); belt commits await the merge; live playtest pending'
baseline_revision: '05d73c1a and 8be01611 merged for the first publication, f0cac51b for the belt'
---

# Drag clock hotfix

**Problem.** In the shipped game, editing a placed part could stop the workshop with "Native browser clock retired or reversed." Two of 15 lessons stopped as they opened. The belt between a Motor and a Conveyor was missing from most frames.

**Causes and changes.**

| Commit | Cause | Change |
| --- | --- | --- |
| `5e2e0fe2` | An edit's answer redrew the bench between two display frames and took a clock time there. A worker message then moved the clock past it, and the next display frame offered the older time. | `TryPresent` alone admits a display frame. It observes the clock and uses the time at once. Every other read answers for that frame. |
| `30353e3e` | Each worker installs a new world on its own, so the Animation worker's output could arrive before the browser's Commit and was refused as foreign. A hint stood still while an edit waited. | Output of a later installation is not drawn. Output that no installation can have is still refused. Display frames begin while an edit waits. |
| `7f2991e2` | Only the newest belt sample was kept, and it is always a little ahead of the frame, so it was replaced before its time came. | Samples wait in pulse order until their time is shown. |
| `431d56fd` | Every installation started without belts until the worker's first sample. | Every installation starts each belt at its committed endpoint, as it does each body. |
| `dd9db038` | Belts changed at the Commit, while the parts waited for the edit's answer or the next admitted frame. | The world keeps the belts it drew and takes new ones only when it places or poses the parts. |

`6cfb9c50` adds the test that a disconnected belt leaves the bench, and corrects a comment. The rules are in [worker transport](../../docs/design/worker-transport-and-lifecycle.md), sections 2 and 5.

| Row | Acceptance | Proof |
| --- | --- | --- |
| R1 | After each kind of edit, a worker message and then a display frame leave the bench editable | `AnEditAnsweredBetweenFramesLeavesTheBenchEditable`, 14 edits |
| R2 | A clock that really runs backwards still stops the bench | `AReversedClockStillStopsTheBenchAfterAnEdit` |
| R3 | Animation output ahead of the browser's Commit is not drawn and is no failure; impossible output is refused | `AnimationAheadOfBrowserTests` |
| R4 | A hint goes on fading while an edit waits | `AHintKeepsFadingInWhileAnEditWaitsForItsAnswer` |
| R5 | A connected belt is drawn from the first frame of every installation, including a refused edit, Step, Run completion and Reset | `EveryInstallationStartsWithItsOwnBelts`, `TheBeltIsDrawnInEveryFrameThoughItsNewestSampleIsAhead`; every drawn frame counted in Chrome |
| R6 | A belt and its wheels move in the same frame, and a disconnected belt goes | `ABeltMovesInTheSameFrameAsThePartAnEditMoves`, `ABeltWaitsWithItsWheelsForTheNextAdmittedFrame`; every drawn frame of 8 Undos in Chrome |

**Known limits.**

- The channels for part animation, the hint and the goal still keep only their newest sample. That is safe while animation does not run faster than presentation, and no control in `ui/` changes these rates. Whoever adds one must give these channels the belt's queue.
- The design says that a rendering failure never faults a run, but a presentation clock fault stops the bench. This slice removes the false fault and keeps that behaviour.
- After a transport fault the belts stay drawn with the parts. Before `dd9db038` they vanished while the parts stayed.
- While a player drags a connected part, its belt stays at the installed place until the drop.

Proof is scoped to the change by the owner's instruction of 24 December 2026, so there is no full round. Results are in the [run log](run-logs/spec-drag-clock-hotfix.md).
