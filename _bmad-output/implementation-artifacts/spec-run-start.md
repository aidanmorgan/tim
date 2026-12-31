---
title: 'A scene travels when it is installed, and at no other time (RUN-START)'
type: 'performance'
created: '2026-12-26'
status: 'in-review'
baseline_revision: '89b3c0b7'
context:
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/docs/design/worker-transport-and-lifecycle.md'
---

# A scene travels when it is installed, and at no other time

**Aim.** After Run a machine of more than 100 parts moves at once, also on a slow computer.

**What a player sees now.** With 133 or 142 parts and the page slowed four times, the first second has one gap of 100 to 117 ms between pictures and one to three of 50 ms (four Runs, build with the placement cues, 26 December 2026). At full speed the same build shows no gap over 40 ms.

**Cause.** The worker answers Run, Pause, Resume, Step, Reset and the end of a Run with the whole compiled scene. The page made that scene itself. It reads it out of the answer, writes both scenes out again as bytes and compares them. The Animation worker does the same. Three profiles, 133 parts, slowed four times, ms in the first second of a Run:

| What the page does | ms |
| --- | --- |
| Takes over the worker's answer to Run (`PrepareSchedule`), in one piece | 135 to 142 |
| of it: reads the compiled scene out of the answer | 63 to 77 |
| of it: writes both scenes out as bytes and compares them (`MatchesScene`) | 51 to 63 |
| Draws the pictures | 171 to 309 |
| Places the parts for these pictures | 104 to 147 |
| Clears unused memory (garbage collector) | 20 to 35 |

No shader is compiled in this second. The profiles are older than ENGINE-ONE-TICK, so the cost is measured again on the published main and beside this change, in turns.

On `89b3c0b7` the gap is still there: with the page slowed four times, the first second of a Run has one gap of 100 ms with 133 parts and one of 117 ms with 142 (one Run each, 26 December 2026). At full speed none is over 40 ms.

## Rule

Every installation names its scene. Only the installation of a new scene (`Configure`, which follows Initialize, a construction and a change of the cadence) also carries it, and only then does the page compare it. This is one rule for every installation, not a second way beside the present one.

**What the comparison protects against today, and what does so afterwards.**

| Danger | Protection afterwards |
| --- | --- |
| An answer from a worker of an earlier session | The session, 16 random bytes, new for each start of the workers. It is in the header and in the answer, and both are compared, as now |
| An answer to an older Run | The projection and the command's number must be higher than all before, and the world's epoch must be the installed one, as now. The name does not help here: both Runs have the same scene |
| Another scene, for example after Load or Undo | The name. A scene's identity is the number of the command that brought it. The numbers of a session only rise, so within a session no two scenes share one. After a restart the session differs |
| Load during a Run | A new scene is refused unless the installed world is Building, as now. A late answer of the Run then names an older scene and an older projection |
| A changed cadence | The settings in the Prepare must be those of the named, installed scene |
| A scene damaged on its way to the worker | The page's full comparison at the installation, as now. The Animation worker has no scene of its own to compare with, today as well: it checks that the read fits the scene that came with it |
| The first installation of a session names a scene that nobody has | The first one must be a `Configure`, as now, and that carries the scene |

**What is no longer noticed.** A worker that names the right scene, but whose own copy was damaged after it was installed. The scene cannot be written to after it is made, so this needs a fault in memory. The read that comes with an installation, and each read that moves the page's place, are still compared with the page's own scene, but only for which bodies, drives, joints and other rows there are. A worker whose copy has another mass, friction, connection or rule would not be noticed. That loss is accepted.

## Changes

1. *Schema.* `WorkshopResponse` in `schemas/workshop_wire.fbs` gets `installed_scene: uint64 = null`, the name, as its last field. `scene` stays, for `Configure` only. The C# and TypeScript readers come from this one file. There is no number of a format and no reader for both forms.
2. *What is valid, and where it is refused.* A Prepare must have a name. It carries the scene exactly when the transition is `Configure`, and the carried scene has that name. An answer that installs nothing, and a tick, has neither. The codec cannot tell a Prepare from an answer to a memory query, because both are acknowledgements. So the rule for a transition stands in `ScheduleControlHeader.ValidatePreparedEndpoint`, and the rule for answers and ticks in `ValidateReadOwner`, in place of the comparison that goes. Each refusal gives its own reason.
3. *Admission.* `ValidateInstallation` in `ScheduleValues.cs` takes the settings from the carried scene today and refuses when there is none, so the first Run without a scene would be refused. It gets the settings of the Prepare instead. The rule stays: at one cadence only a `Configure` may change a setting, and only the length of the Run.
4. *Simulation.* `IWorkshopScheduleInstallation.Prepare` gets the compiled scene as an argument of its own, because it needs the settings for the schedule and the scene for the trace. The answer holds only what travels. `ReserveTicks` and `TickRoom` take the settings from the scene and no longer from the answer.
5. *Page.* `FreezePreparation` takes the scene of the command that installs one, and otherwise the installed one, whose identity must be the name. `MatchesScene` runs for `Configure` only. It no longer puts the scene into the answer that it keeps (`BrowserWorkshopClient.Schedule.cs`): that answer is written out again for whoever observes the page and would break rule 2. The prepared schedule already holds the scene beside it.
6. *Animation worker.* `ValidatePreparedScene` takes the carried scene for `Configure`, and otherwise the installed one by its name. `Program.cs` takes the scene of a Commit from what was prepared and no longer from the answer.
7. *Removed.* The comparison of a scene in `ValidateReadOwner`, the Animation worker's comparison of an incumbent scene with an equal identity, and the acceptance of a scene in an answer that installs nothing. No worker sends that today; only a test does.
8. *Design.* `docs/design/worker-transport-and-lifecycle.md`, section 2, gets the rule in two sentences.

## Acceptance

| | A player sees | Proof |
| --- | --- | --- |
| S1 | After Run no gap over 50 ms with 133 and 142 parts, slowed four times | Chrome, in turns with the build before |
| S2 | Run, Pause, Step, Resume, Reset and the end of a Run work as before, also after Undo and Load and after "start again" | the session tests that exist; Chrome by hand |
| S3 | After a refused answer the machine stands as before and the page says why | tests T2 to T5, T8 and T9 |

**Tests.** Unless the table says otherwise, a refusal is tested at both readers, the page (`WorkshopObservationTests`) and the Animation worker (`WorkerHostStartupTests`). Each one asserts the reason and not only that something was refused; otherwise an earlier check could refuse, and the test would say nothing about the name. Each has the accepted answer beside it.

| | Test | A defect that it finds |
| --- | --- | --- |
| T1 | A session builds a machine, runs, pauses, steps, resumes, reaches the end and resets. Only the Prepare after building carries a scene; all name the same one, and a second machine brings another name | The scene still travels with a Run, or a name is used twice |
| T2 | A Prepare of each kind other than `Configure` that names the scene before, or one that never was, is refused, and the installed world is unchanged | The name is not checked |
| T3 | A Prepare without a name, a `Configure` without a scene or with a scene of another name, and a Run or Reset that carries one, are refused. So is a first Prepare of a session that is no `Configure` | A missing or needless scene is let through |
| T4 | Machine A runs, Reset, Load of machine B, then a delayed Prepare for A's Run arrives: refused, and B stands | A late answer brings back the old machine |
| T5 | A new session of the workers gets a Prepare of the old session that names the same number: refused | Scene 2 of the old session is taken for scene 2 of the new one |
| T6 | At the page: a `Configure` whose scene has the right name but a moved part, with a read that fits the page's own scene, is refused | The comparison at the installation is lost |
| T7 | An answer to a memory query, and a tick, that carry a scene are refused | The removed second way still works |
| T8 | The Prepare of a Run and of a Reset with other settings than those of the named scene is refused, and so is a `Configure` with other settings than those of the scene that it carries. For a Run and a Reset `Stage` refuses first: they may not change the settings. For a `Configure` only the check in `FreezePreparation` and `ValidatePreparedScene` ties the two together, so it stays | A Run goes on at another pace or for another time than the player set |
| T9 | Run, Reset, Run on one machine, then the delayed Prepare of the first Run: refused, and the second Run goes on | The name is taken for enough, and an old answer throws the new Run back |

Load during a Run is already covered, with its reason "Configure requires an installed Building predecessor.": twice in `WorkshopObservationTests` and once in `WorkerHostStartupTests`. These tests stay.

**Tests that change with the rule.**

- `WorkerHostStartupTests`, `VerifyCanonicalReset`: an altered scene in a Reset becomes a Reset that carries a scene, and a foreign scene becomes a foreign name. The control with other settings becomes other settings in the Prepare.
- `WorkshopObservationTests.AcknowledgementEmbeddedSceneMustMatchItsExactDeclarations`: becomes T7. Its accepted case goes, because no answer of that kind may carry a scene any more. The test after it that uses a carried scene as its good case uses a plain answer.
- The check that an end of a Run without a scene cannot be written: becomes one without a name.
- Tests that use an answer only to encode and decode a scene stay as they are: the codec does not ask for the name, only the owner of the schedule does.

## Expected gain

At four times slowed about 120 to 130 ms less in one piece, so the one long gap should go. At full speed about 30 ms. Pause, Resume, Step and Reset gain the same. The gain grows with the number of parts. The Simulation no longer writes the scene and the Animation worker no longer reads it; what that saves is not known. All of this is worked out from the profiles and not measured. If the measurement beside the build before shows no gain, the slice is dropped.

**What counts as a gain, fixed on 26 December 2026 before the measurement.** Both builds in turns (before, after, after, before), three Runs each time, 133 and 142 parts, only the first second after Run is released. The middle of the six Runs of each side is compared.

- Slowed four times, with both machines: the longest gap between two frames is at least 35 ms shorter (two pictures at 60 a second), and the machine is first seen to move no more than 17 ms later.
- The gain is larger than the difference between the two series of the build before.
- Not slowed: the longest gap and the first movement are not more than 17 ms worse.

**Result, 30 December 2026: all limits are met.** `347c1542` against `89b3c0b7`, published builds in Chrome, load 4 to 7. Middle of six Runs in ms, lowest and highest in brackets.

| Machine, page | Longest gap before | after | First seen to move before | after |
| --- | --- | --- | --- | --- |
| 133 parts, slowed four times | 83 (67 to 100) | 17 (17 to 33) | 163 (131 to 166) | 65 (63 to 96) |
| 142 parts, slowed four times | 100 (83 to 117) | 17 (17 to 33) | 172 (162 to 181) | 66 (49 to 132) |
| 133 parts, not slowed | 17 (all) | 17 (all) | 63 (46 to 83) | 47 (42 to 83) |
| 142 parts, not slowed | 17 (all) | 17 (all) | 65 (63 to 115) | 46 (44 to 98) |

The two series of the build before have the same middle for the longest gap, with both machines. Their first movements differ by at most 16 ms when slowed, against a gain of about 100 ms. The slowdown is Chrome's, and it holds for the page; a really slow computer was not measured.

**Not part of it.** The installation of a new machine by Load or an edit: its scene still travels and is compared once.

## Publication receipt, 30 December 2026

- **Published:** commit `8b58acd9ea1fbd05403b9f39f2ccff1d594e8d85`, Pages run 52688403627 success, build mark 639342070156012116. SnapshotApproval: not recorded.
- **Live playtest: PASS**, 30 December 2026, with a player's controls only: machines of 34, 131 and 142 parts for whole Runs, Pause, Step and Resume, a Run after an edit and after an Undo, two quick presses of Run, Balloon, Fan and two lessons. No new fault, and no page or console error. Ropes over a Pulley were left out; their two older faults are in the [tool bar's receipt](spec-play-tools.md#publication-receipt-30-december-2026). The first 0.3 s of a Run were not seen.
