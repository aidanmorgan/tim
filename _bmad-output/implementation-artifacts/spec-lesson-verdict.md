---
id: SPEC-lesson-verdict
title: 'A lesson is called unsolved only when nothing more can happen, and has the air that it declares'
type: 'bugfix'
created: '2027-01-02'
status: 'ready for review'
baseline_revision: 'main 0a523e17'
companions:
  - '{project-root}/_bmad/custom/project-engineering-contract.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
  - '{project-root}/docs/testing-guidance.md'
sources:
  - '{project-root}/docs/design/player-experience.md'
  - '{project-root}/_bmad-output/implementation-artifacts/spec-play-clear.md'
  - '{project-root}/docs/planning/elements/EL-125-authored-atmosphere-preset.md'
---

# Two lessons that judge wrongly

## Why

Found on the live page on 2 January 2027:

- **EARLY-VERDICT.** A correct machine for the last lesson, "Saved for later", is told "Not solved yet: …" in 8 of 12 Runs, about 2 s before the same Run is solved.
- **VACUUM-BALLOON.** "A change of lift" is solved with nothing placed once the player sets Atmosphere to Vacuum: the Balloon falls and bursts on the bench, in 4 of 4 Runs.

## Cause, played natively

**EARLY-VERDICT.** With the lesson's stored solution, at precision 0, 0.45 and 1, the rule "nothing moves and no timer counts" is true at one tick of the whole Run before it is solved:

| Tick (120 a second) | Bodies | Timers | Wound spring |
| ---: | :--- | :--- | :--- |
| 595 | all still | the second Delay box counts | wound |
| **596** | all still | **none counts:** the second Delay box has just ended | wound |
| 597 | the spring's shaft turns | none | let go by the signal of tick 596 |

A signal given in one tick is acted on in the next. The page judges only the ticks that it draws, usually every second one, so some Runs meet tick 596 and others miss it. Nothing ever took the sentence back: a machine that moved on only made the page work the reason out afresh at the next rest.

**VACUUM-BALLOON.** The lesson teaches that hot air lifts a balloon to something sharp. Its stored solution was proven in `Standard`, and no lesson declares its air, although the same definition declares everything else the lesson stands on. Of the 15 lessons, untouched, in both airs and at precision 0, 0.45 and 1, only this one in `Vacuum` solves itself (tick 87).

## Rules

1. **Rest lasts.** While a Run goes on, the verdict comes when the machine has been at rest for a quarter of a second of its own time without a break. At rest means: no part on the bench moves, no timer counts, and no signal source has its next signal or change already due. The quarter second is counted in the machine's ticks, at its own rate, so a slow page, Pause and Step give the same verdict.
   - **Why this rule.** The cause is the one tick between a signal and its effect. Listing what may be pending (signals, released springs, doors) would need a new entry for every new mechanism; a stretch of rest needs none. A quarter of a second is thirty times that tick, and too short for a player to notice.
   - **Added wait:** 0.25 s of simulated time for a machine that has failed. When the Run is over the verdict comes at once, as before.
   - **A running clock** has its next signal due for as long as it has power. Without this part of the rule the verdict would come between two signals, which are up to 12 s apart. Such a machine is judged when its clock stops or its Run ends.
   - **Limit: what happens between two drawn frames.** The page looks at the ticks that it draws. On a very slow page, or after the browser tab was in the background, two drawn ticks can lie so far apart that the machine moved and rested again in between; the page then counts one rest, and the verdict can come too early. The tick in which something last moved is not in what the page receives: a body carries its speed and whether it sleeps, and the tick in a body's state is that of the whole state. Sending it would change the wire format, so it is left out. Such a verdict is taken back at the next drawn frame in which the machine moves (rule 2).
2. **The verdict is taken back.** If the machine moves on after all, for example because something that fell over the edge pulls a rope taut, the line returns to the words of a Run, and the ring and the name boxes go with the sentence. Words that the player asked for in between stay.
3. **One rule for all goals.** The rule names no part, no lesson and no kind of goal. The Free workshop has no goal and so never a verdict.
4. **A lesson declares its air.** Each playable lesson has the field `atmosphere`. Its machines are built with that air, and a machine with another is refused as `PuzzleSettings`, like one with another length of the Run. The control "Atmosphere" shows in the Free workshop only. A lesson without the field, or with an air that the game does not know, is refused. "As at first", and so "Start again", compares a lesson with its own air and the Free workshop with the standard one. A later lesson that wants to offer the choice declares it; that is not built now.
5. **A machine kept from a lesson in the other air** does not fit the lesson any more. The lesson opens fresh and says "Your last machine here cannot be opened in this version of the game."; the row of such a save in the Load list says that it cannot be opened. Nothing is converted.

## The line

Every sentence on the line has a [kind](spec-play-clear.md). The verdict is **told**: the page says it of its own accord. What replaces it when it is taken back is the sentence that the Run began with.

```mermaid
stateDiagram-v2
    [*] --> Running: Run
    Running --> Resting: nothing moves, counts or is due
    Resting --> Running: something moves, counts or is due
    Resting --> Told: 0.25 s of the machine's time
    Told --> Running: something moves, counts or is due / the sentence, ring and names go
    Running --> Solved: goal reached
    Resting --> Solved: goal reached
    Told --> Solved: goal reached
    Running --> Told: Run over
    Resting --> Told: Run over
    Told --> [*]: Back to building
    Solved --> [*]: Back to building
```

Pause stops the machine's time, so it keeps the state. "Told" still waits until the player has had time to read words that he asked for.

## Scope

- **Changed:** `ui/WorkshopReasons.cs`, `ui/WorkshopKeeping.cs` (the call in each frame, and "as at first"), `ui/WorkshopAtmosphere.cs`, `engine/gpu/PuzzleDefinition.cs`, `engine/gpu/PuzzleCatalogue.cs`, the refusal in `engine/gpu/AuthoredInstanceTemplate.cs` that now names the wrong field, `content/puzzles.json`, and the sentences about both in the design documents.
- **Capability probe:** everything needed is in the committed read (bodies, timers, signal memory with its due tick) and in the lesson data. No change to solver, collision, wire format or the order of a tick.
- **Deleted:** the rule of the single moment, and the flag that kept a sentence on the line while the machine moved.
- **Not built:** a lesson that offers the choice of air; more airs (the rest of [EL-125](../../docs/planning/elements/EL-125-authored-atmosphere-preset.md)).
- **Review tier:** engine, because `engine/gpu` changes.

## Acceptance

| Row | What holds | Fault it excludes | Test |
| :--- | :--- | :--- | :--- |
| V1 | The stored solution of "Saved for later", drawn at every tick, is never called unsolved | the verdict at tick 596 | `AWorkingMachineIsNotCalledUnsolvedBetweenTwoSignals` |
| V2 | A failed machine is told 0.25 s after its rest, on a fast and a slow page and after a Pause | 0 s, or a wait counted in frames or by the wall clock | `AMachineThatHasFailedIsToldSoonAfterItsRest` |
| V3 | A verdict goes, with ring and names, when the machine moves on, and comes back at the next rest | the sentence stands while the machine moves | `AReasonIsTakenBackWhenTheMachineMovesOn` |
| V4 | Between two signals of a running clock there is no verdict; at the end of the Run there is | the verdict about 3 s before the signal | `AClockThatWillStillTickHoldsTheReasonBack` |
| V5 | A verdict that the machine overtook while the page spoke of a long wait does not return with the answer | the covered verdict stands over a moving machine | `AReasonThatTheMachineHasOvertakenDoesNotComeBackAfterAWait` |
| A1 | Every lesson has the air it declares and refuses the other; the Free workshop admits both | "A change of lift" solves itself in a vacuum | `ALessonHasTheAirThatItDeclares` |
| A2 | A kept lesson machine in the other air does not shut the lesson; the line says why it is fresh | the lesson does not open | `ALevelOpensWhateverTheBrowserKeeps` |
| A3 | The Free workshop keeps its own air across lessons and Undo; no lesson shows the control or gets that air | the other air comes into a lesson | `TheAirOfTheFreeWorkshopStaysThere` |
| A4 | A lesson without an air, or with an unknown one, is refused by name and field | it gets the standard air unseen | `ALessonWithoutAKnownAirIsRefused` |
| A5 | An untouched lesson that declares a vacuum is as at first, and "Start again" is off | "Start again" is on and puts back what is there | `ALessonInTheAirThatItDeclaresIsAsAtFirst` |
