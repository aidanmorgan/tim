# Specification: lesson goal hotfix — a solved lesson shows SOLVED! and part animation carries on

## 1. Fault
In the shipped game no lesson showed "SOLVED!". From the moment of solving, parts also stopped animating: the lamp of "Wait for it" and "The domino effect" stayed dark, and the Balloon of "A change of lift" never shrank.

## 2. Cause
Solving makes the client ask the Animation worker to fade the goal label in. The goal label's target was `ulong.MaxValue`. The worker takes every target at or above the package base (`5·2³²`) as a part's binding and accepts only visibility controls there, so it refused the goal control with "Foreign declared visibility control.". A refused control retires the Animation worker, and with it every later animation sample.

The target dates from 5a4bf5d9 (9 October 2026) and the worker's range rule from 83de446d (21 October 2026). Native tests missed it because the test client recorded the control and wrote the worker's reply itself; the real worker never received a goal control.

## 3. Fix
- `AnimationTargets` (Abstractions) is the one table of target identities: `Hint` = 1, `Goal` = 2, `DeclaredBase` = `5·2³²`. The client, the scene compiler and the worker read it, and the boundary alone routes a control or an output.
- `WorkshopDeclaredPresentation.TargetBase` is deleted.
- The worker's control handler returns its reply (`ReceiveAnimationControl`), and the browser export sends it, so a native test can run the shipped handler.
- "SOLVED!" is laid out beside the level picker at every screen size; its fixed place dated from a narrower picker and covered the picker's right edge.
- The worker's rule, the client and the physics are unchanged.

## 4. Acceptance
| Behaviour | Proof |
| --- | --- |
| SOLVED! shows at full opacity for each goal kind (captured, activated after, integrity broken), at no earlier frame; Reset clears it; a second solve shows it again | `ASolvedLessonShowsSolvedThroughTheRealAnimationWorkerUntilReset` |
| The worker accepts every hint control and part visibility control before Run, during Run and after Reset | `TheRealAnimationWorkerAcceptsEveryHintAndPartVisibilityControlAcrossRunAndReset` |
| Every UI target is distinct and below the package base; SOLVED! stands clear of the level picker and the Goal button | `WorkshopHintTests` |
| All 15 lessons reach their goal, and not with a part missing | `LaunchLessonSolveTests` |
| In Chrome, with mouse and keyboard on the release bundle: lessons of each goal kind show SOLVED!, the lamp lights, the Balloon shrinks, an unsolved machine shows nothing | manual check, section 6 |

## 5. What a player sees
Solving a lesson fades in "SOLVED!" while the machine keeps running and animating. Reset clears it and returns to building, where the level picker opens the next lesson.

## 6. Evidence for f0cac51b
- **Tests:** 1172 passed, 0 failed, 0 skipped on the merged code; the commit hook ran 161 passed, 0 skipped.
- **Chrome, solved:** ten lessons showed "SOLVED!" and Reset cleared it: First principles, Wait for it, The domino effect, Through the looking tube, Around the corner, Ready to rebound, Spring forward, A change of lift, A gentle turn and A little sidekick. The sidekick result, with the Bumper at (-3.5, 1.0) and (-3.8, 2.2), is not in a saved log.
- **Chrome, not solved:** "A little sidekick" was unsolved at the first position tried, (-3.31, 1.5), and at all six positions in `chrome3.log`. That led to section 7.
- **Two cases read WRONG in the log:** `lift-close` and `lift-touch` solved "A change of lift" where the script expected no solve. The coordinator ruled that such a drop may solve the lesson, so the expectation was wrong and the lesson is unchanged.
- **Empty machines** showed nothing. There were no faults and no console errors.
- **Publication:** both reviews passed and f0cac51b is on main (24 December 2026). The implementer has not checked its build, Pages artifact or deployment.

## 7. Lessons that needed luck
A lesson's authored answer must be a machine the pointer can build: on the 0.1 m grid, turned in 5° steps, inside the bench, overlapping nothing, and winning. Five of the 15 lessons failed that. Only lesson data changed; hints, texts, order and what each lesson teaches did not.

| Lesson | Fault | Change |
| --- | --- | --- |
| A little sidekick | Bumper off the grid; few places won | ball lower (-3, 4); Receiver farther (4.3, 0.9); Bumper (-3.5, 2.0) |
| Bounce into depth | Bumper outside the bench | ball (0, 3.4, 2.6); Receiver (0, 2.4, -3.1); Bumper (0, 2.1, 3.1), unturned |
| Build the rebound | Bumper off the grid | Bumper (-3.5, 1.4); Wall (-1.8, 4) |
| Meet in the middle | Pipe turned -37.5° | Pipe turned -40° |
| Wind, then release | the upright spring overlapped the ball when put down | ball raised to y 4.8; answer unchanged |

- **Winning area**, over the same 234 Bumper places (0 to 0.8 m aside, height 0.5 to 3.0 m, precision .45): "A little sidekick" 8 before, 82 after; "Bounce into depth" 8 before, all outside the bench, 49 after.
- **Neighbours:** in both lessons and "Build the rebound", all eight places around the Bumper's answer win at precision .45, and none straight under the ball does.
- **Limits:** "Wind, then release" wins at 24 of 25 places near the answer, but one 5° step either way mostly loses, because the throw moves about 1 m per step. A Wall leaned 5° in "Build the rebound" mostly loses. "Meet in the middle" wins at 25 of 25 places at -40°, 20 at -45° and 10 at -35°.
- **Tests:** `LessonAnswerPlacementTests` builds all 15 answers by the pointer's rules and runs them, and holds the Bumper lessons to at least six winning neighbours of eight.
- **Chrome** (release bundle, mouse and keyboard): "A little sidekick" solved at (-3.5, 2), (-3.6, 1.9) and (-3.4, 2.1), and not at (-3, 2); "Bounce into depth" solved at z, y of (3.1, 2.1), (3, 2.2) and (3.2, 2); Build the rebound, Meet in the middle, Wind, then release, Saved for later and Through the looking tube solved. Reset cleared the message each time. One further case, a Bumper overlapping the ball, stopped the Run; it is in deferred work.

## 8. Three page faults from the live playtest
- **Parts panel:** its settings widened it to about 450 px, over the bench, and it stayed wide. It is now 220 px wide always. Each setting stands under its own name, and long names and button labels wrap.
- **Refused edits:** some said nothing (a click outside the bench), and the rest only spoke in small print at the bottom, without naming a part. Every refused placing, moving, turning, sizing and connecting now says why beside the pointer and on the status line. An overlap names both parts: `InitialOverlapAdmission` reports the two bodies it found, and the page turns them into part names. The admission rule is unchanged.
- **Console error "Inner radius and outer radius cannot be the same":** it came from a part's selection ring, not from the scoop. The ring's two radii were changed one after the other on a live mesh, so growing a Ramp from 3 to 3.1 m made them equal for a moment. A resized part now gets a new ring mesh; the joint marker does the same.
- **Tests:** `PalettePlacementTests` covers the ring, the click outside the bench and the panel width; `WorkshopIntegrationHarnessTests` covers the named overlap.
- **Totals for 0c75794c:** 2105 passed, 0 failed, 0 skipped, and the commit hook 161 passed. That round left out both lesson classes because of a fault in the scratch script; the reviewer ran them on the same commit: 76 passed.

## 9. A part stands where the player points
**Not met yet:** the owner's instruction is "Everything should open in the angled 3d view" (24 December 2026). In this commit the 15 lessons still open in the front view. The next commit of this slice (commit B) opens them angled and gives their answers room for error in that view.

**Fault:** in the angled view the pointer was taken to a plane 3 m above the bench. A click on the bench reached that plane metres away. On the live page a click on the middle of the bench placed 0 of the 46 parts, without a preview or a reason, and 102 of 135 places on the bench refused a small part.

**Rule** (`PlacementPose.Under` and `PutDown`), for a new part and for a dragged one:
- It stands on the first surface under the pointer: the bench top or another part. On a side too steep to stand on, it goes to the foot of that part, on the side pointed at and beyond everything that sticks out there. A ledge with no room for the part counts as part of the side; a side that faces its own part's inside, as in a basket, leads down inside.
- A part that would reach past the bench is moved inside. The preview shows the moved place before the click.
- Where the place is taken it moves to the nearest free place on the same surface, never up onto something the pointer is not on. A hollow part counts as solid when a part moves aside past it. Beside a part, the places on the side pointed at come first, and a place behind it only when that side is full. With no free place within 2.5 m the click says so. A pipe mouth in reach joins first.
- Two hollow shapes are first told apart by distance alone (`PlacementPose.SurelyApart`): it answers "surely apart" or "surely joined", and leaves every close case to the exact test.
- One source of geometry: the ray, the bounds, the free test, the parts on the bench and the part in hand all use the colliders of every body, moving pieces included, posed by the compiler's own `AssembleInitialBodies`.
- A part stands at most 0.25 m above the point pointed at, clear of what it stands on, as between the arms of a scoop or on a slope. A part that must rise further has no room there and goes to the foot.
- Before a part is refused, the places aside are looked through once more with the drawn shapes of hollow parts, so that a free place in or under one is found. A place counts as free there only when distance alone shows it.
- A dragged part starts where it stands. Until the pointer has once been both 24 page pixels from the press and more than 0.3 m from the foot, on the level of the foot, it means the surface the part stands on and no other: past the edge of that surface, or where the place is taken, the part goes to the free place on it nearest to the pointer, or stays where it stands when there is no other. One search does this for a part that stands: the grid places on its own surface, at about the height of its foot (it follows a slope or a curve by up to 0.15 m), are tried nearest first, and the first free one is taken; the place where the part stands is always free and ends the search. Nearest means nearest to the line of sight through the pointer, so distance is as the player sees it. From far away, as on an upright phone where 23 page pixels are 3.2 m on the level of the foot, the grid places along a slanting edge are all about as near, so a place at the edge counts from the edge beside it; the part follows such an edge evenly and stands at most one grid cell (0.14 m) further away than the best place. On a surface with a gap or a notch, such as a Basket's opposite rims or a Conveyor whose end collar sticks out beyond the belt, the part goes over in one step when the other side is nearer. Back within the 6 pixels that begin a drag, the part is back at its start. Both limits are needed: in the opening view 8 pixels up the picture are 0.15 m there but 0.32 m on the level, more than a Wall is deep. From then on, for the rest of that drag, the pointer decides, and the parts that hid the foot at the grab are looked through, whole, until the pointer leaves them. A pointer that has not moved moves nothing. A part dragged off the edge of what it stands on comes down.
- **Architecture guard** (`PutDownTests.AHeldPartCostsFewHollowTestsAmongThirtyParts`): the preview asks for a place on every frame of the page's one thread, so among 30 parts one place costs at most 100 exact tests of a solid against a hollow shape, 12 of two hollow shapes, and nothing at all while the question is unchanged.
- **One search in portions:** the search, first at the place pointed at and then aside, gets 8 ms in a frame and goes on in the next one from where it stopped. Until it is over, the preview or the dragged part stays at its last place and nothing is refused. A pointer that moves on starts the search anew, so over a full bench a hollow part's preview follows a moving pointer only now and then. Two ways to finish the older search as well were measured in Chrome over 36 parts with parts turned 45 degrees, and not taken. The older one first: 7 new pictures instead of 18 in a sweep of 5 s with a Pipe. Half the time for each: more at full speed (Pipe 20 to 18, 45 degree bend 45 to 44, 90 degree bend 37 to 28, Funnel 25 to 23), but with the processor slowed 4 times 16 to 17 with a Pipe and 21 to 22 with a Funnel, which failed the rule set before the run, at least as many for all four at both speeds. That miss is no larger than the scatter: a second slowed run of the way taken gave 20 with a Funnel, not 22. A click and a release do not wait for the frames: they finish the same search at once. In Chrome over 36 parts on a Mac at load 20 to 45, 99 % of the frames took 17 ms with each of nine parts in hand, and a press took 17 to 350 ms, the longest with a Funnel. One frame in 300 took 100 to 167 ms: a Pipe that comes to another hollow part's end needs one exact test of two hollow shapes, which cannot be cut (deferred work, HOLLOW-PAIR-COST). No real phone was measured.
- The place pointed at is tested with the real shapes, so a pipe stands under the arch of a bend, against a detector's ring or with its end in a Basket. Only the search from there, upwards or first aside, takes a hollow part as the solid box around it.
- The place where a dragged part stands always counts as free: a part that already stands close to another, or through it, moves a grid step with the pointer or stays.
- A place that the start of a Run would refuse is never offered (`PutDownTests.ADraggedPartIsNeverOfferedAPlaceTheGameRefuses`): the free place where a dragged part stands counts only at its own height, and a lifted part stands at most 1 mm clear of what is below it, not against it.
- The search for a lift pauses after every pair of colliders, so that a bend on a bend holds no frame.
- A stretched bed (Trampoline) is a top at its rest height, as drawn.
- The height control holds the part above that place: over the point pointed at, or over its place at the foot where that is taken.
- A click never does nothing: it puts the part down or says why, also beside the bench. A press needs no movement before it, so a finger works too.
- The front view keeps its own rule: the pointer is the part's centre at the chosen depth.

**Also here:** the opening camera shows the whole bench clear of the panels; the depth starts at 0 on every change of level; a part moved by its arrow joins a pipe it reaches.

- **Tests:** `PutDownTests` covers the rule. `PalettePlacementTests` covers the 135 places from the opening and a turned camera, every part on the bench and on a Conveyor, a dragged part, the height control, the arrow that joins, the opening camera in three window sizes, the depth, and a finger at 412 x 915. Rounds of the repair: 2263 passed and 1 failed (a new enum without its wire role, since added), then, after the last changes, the touched classes and the guards: 835 passed, 0 failed, 0 skipped, every class found by name. After the repair of small drags the wide round: 2276 passed, 0 failed, 0 skipped. After the review of that repair (a nudge never leaves its surface), every class that uses placement or pointer input, and the guards: 1185 passed, 0 failed, 0 skipped. That list missed three tests that this branch had broken: two of `WorkshopWallResourceTests`, which held the ring's old shape, and `HalfPrecisionGuardTests`, which read a word in a comment and a tuple's name. The list is now every test class that uses a type, scene or content this branch changes against main, 162 classes, 107 of them new to the list: 6232 passed and 2 failed, that guard and a drag test whose page was not drawn as the real one is. Both are repaired; the touched classes and the guards after that: 731 passed, 0 failed, 0 skipped. After the review of the nudge along a surface, the same 162 classes: 6238 passed, and the four other test projects in full: 366, 135, 391 and 17 passed; 0 failed, 0 skipped. The test projects under `tools` belong to every round: `SelectionTests` lacked this branch's new engine file.
- **Nudge over the whole catalogue** (native, every part straight and turned by 30 degrees, six parts on top, 552 pairs, 830,208 steps of an upright phone's pointer at two zooms): never more than one grid cell further from the pointer than the best free place, except in 54 steps with at most 0.05 m more, where the lift of the part counts too; no refusal; one call at most 5 ms and an answer at most 8 ms. In 520 steps the part moves more than 0.5 m at once, at most 1.7 m between the rims of a Basket: gaps and notches of the top. In 161 of them there is also a free place within 0.25 m of the middle, but further from the pointer than the new one.
- **Chrome, repair:** the playtest lane put each of the 46 parts at four places, 184 of 184 clicks. A ball of each size, the Basketball too, pointed at the floor of the scoop's tray from the opening view stands in it. With a part in hand over 31 parts, a bend among them, the worst frame at each of 64 places: Funnel and Pipe 16.7 ms for 90 % and 33.3 ms at most; Basket, scoop, 90 degree bend and Basketball 16.7 ms at most. No console errors.
- **Before publication:** this branch lacks main's 7f2991e2, so no drive belt is drawn on it. After the merge of main the line between a Motor and a Conveyor is to be seen in Chrome.
- **Chrome, first candidate** (release bundle, 1440 x 900, pointing only): 46 of 46 parts at the bench's middle, back and front and on a Conveyor, each with a preview; a Basketball at 40 of 40 places. A Basketball put on a Conveyor driven by a Motor was carried off its end. A ball dragged onto a Wall stood on it; a click beside the bench said why. After a turn of the camera the first click placed the part in "Bounce into depth", "The domino effect" and "A change of lift". With touch at 412 x 915, tap, refusal and drag worked. No console errors.
- **Limits:** on a phone the page is a strip 412 px wide with very small words; the phone lane owns that. A Conveyor without a Motor carries nothing. Admission can accept a solid cylinder that stands on the edge of a hollow wall, because the shared contact query misses that overlap; the engine lane's repair of that query ends this.
