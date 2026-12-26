---
title: 'What a picture looks up is looked up once, until it changes (LOOK-UP-ONCE)'
type: 'performance'
created: '2026-12-26'
status: 'done'
baseline_revision: 'c2dc6485'
context:
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/docs/design/animation-and-rendering.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
---

# What a picture looks up is looked up once, until it changes

**Aim.** The game's own code spends less time on each picture of a running machine, so big machines run smoothly on slow computers. The mark: from about 8 ms to 5 ms or less a picture, with the page slowed four times.

**Cause.** For every picture the page asks again for things that had not changed: a node for its material, a part for the nodes it hangs in, a connection for its two parts, the panel for its height. It compares both ticks that a picture reads with the whole scene, and builds two lookup tables of the scene for each of them.

**Rule.** Each value stays with the object that uses it, and is dropped when the thing that it comes from changes. There is no general cache.

| | What is kept | Where | Dropped when |
| --- | --- | --- | --- |
| 1 | the material of an animated colour | `WorkshopVisualBinding` | the part gives its artwork other materials, the first time it goes pale (`MachinePart.SetOpacity`) |
| 2 | the nodes that a body's node hangs in; their places are read for each picture | `InstalledBody` | the next accepted construction brings new `InstalledParts` |
| 3 | the two parts, the sockets and the rope of a connection | `WorkshopConnections` | the world has other `InstalledParts`: after an edit, Undo, Load or a Reset with construction |
| 4 | the height of the parts list | `Workshop.ResizePartsToolbox` | the panel's smallest size or the window changes; Godot tells both before the picture |
| 5 | a scene's bodies by identity, and the route of each rope span | `WorkshopCompiledScene` | never: a compiled scene does not change |

**The checks of a tick.** A picture lies between two ticks and reads both.

- A tick that is read while it is written is refused by the ring itself: its sequence number is odd or has changed.
- The Simulation compares each tick with the scene before it stores the tick.
- The later tick moves the page's place in the Run. The page still compares it with the scene, so faulty data from a worker is refused there as before.
- The earlier tick is drawn, and it also becomes the page's own state (`World.WorkshopRead`), which the Cut buttons go by. That is the normal case: a picture between ticks 14 and 15 reads 15 first, so 14 has been passed when it is read. The page still checks its session, schedule, tick range and revision, and its bodies when it takes the state over. It no longer compares the other rows with the scene: ropes, drives, lamps, transmissions, contact works. That is safe, because the Simulation compared them before it stored the tick, the decoder still checks their form, and the ring refuses a copy that was written to meanwhile.

**Acceptance.**

| | A player sees | Proof |
| --- | --- | --- |
| L1 | A lamp or ring that was pale still changes its colour | `AColourReachesAPartThatWentPaleAfterItWasLit` |
| L2 | A body stands where the simulation has it, whatever it hangs in | `ABodyIsDrawnAtItsPlaceWhateverItHangsIn`, `NestedLivePoses…` |
| L3 | Wires and ropes end at the parts that are there: after a removal, another socket, a cut, a Reset | `AWireEndsAtThePartsThatAreThere`, `RopeArtworkTests` |
| L4 | The parts list fits beside the settings of a part and in a smaller window | `ThePartsListFitsBesideWhatElseThePanelShows` |
| L5 | A faulty tick is refused where the page takes it over | the refusals in `WorkshopObservationTests`, unchanged; for a tick that the page has passed `AnOlderTickOfAnotherRunIsRefused` |
| L6 | Each step of a building session looks as before | Chrome, the 27 steps of DRAW-ON-CHANGE |
| L7 | Each point saves time that can be measured with the page slowed four times, or it is taken out | Chrome, 133 and 142 parts, the same ticks of a Run, in turns before, after, after, before |

**Measured.** Chrome on the development Mac, the page slowed four times, the same ticks of a Run, two runs of each version in turns before, after, after, before. Other work on the Mac was 8 to 10. "Before" also lacks slice DRAW-ON-CHANGE and the placement update, so the whole page work below is not the gain of these points alone. The rows of the points name only the functions that each point changes.

| Milliseconds a picture | 133 parts, before | after | 142 parts, before | after |
| --- | --- | --- | --- | --- |
| 1. Writing the animated colours | 1.0 to 1.2 | 0.2 | 1.1 to 1.4 | 0.3 |
| 2. Placing the bodies | 1.0 | 0.4 | 0.7 | 0.3 |
| 3. Drawing the connections | 0.5 to 0.7 | 0.1 | 0.02 | 0.01 |
| 4. Height of the parts list | 0.4 | 0 | 0.4 to 0.5 | 0 |
| 5. Comparing ticks with the scene | 0.7 to 0.8 | 0.3 | 0.5 | 0.2 |
| All of the game's own code | 7.5 to 8.3 | 4.9 to 5.0 | 6.8 to 7.4 | 4.3 to 4.5 |
| All page work, runs without the profiler | 13.4 to 15.4 | 10.9 to 11.5 | 13.4 to 15.5 | 11.0 to 11.9 |
| New pictures a second, same runs | 45 to 59 | 60 | 51 to 59 | 60 |

"After" in row 1 is all writing of animated values, not only colours. The mark of 5 ms is met, on 133 parts without room to spare. Reading and checking a tick, 1.9 to 2.5 ms, is now the largest part.

**Proposal, not built: the Simulation says which rows changed.** Resting parts write the same row in every tick. The page decodes them again each time.

- *How.* Each row of bodies, latches and drives carries the tick in which it last changed. The page keeps the decoded rows of the last tick that it read. A row whose number is not newer than that tick is taken from there. "Changed since the tick before" would not do, because a slow page skips ticks.
- *Price.* Four more bytes a row, and one comparison a row in the Simulation for each tick. It changes the wire format, so all readers change with it.
- *Expected gain.* Decoding costs 1.5 ms a picture at four times slowed with 133 parts, and about half of it goes into rows that can rest. If all of them rest, that is at most 0.8 ms a picture; if half of them rest, 0.4 ms. This is worked out from one profile and not measured.
- *Advice.* Decide after RESTING-ISLANDS, when it is known how many rows really rest in a big machine.

**Published** as `89b3c0b7` on 26 December 2026; the receipt is in [draw on change](spec-draw-on-change.md#publication-receipt-26-december-2026).
