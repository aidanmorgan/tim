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
| Every UI target is distinct and below the package base; SOLVED! stands clear of the level picker | `WorkshopHintTests` |
| All 15 lessons reach their goal, and not with a part missing | `LaunchLessonSolveTests` |
| In Chrome, with mouse and keyboard on the release bundle: lessons of each goal kind show SOLVED!, the lamp lights, the Balloon shrinks, an unsolved machine shows nothing | manual check |

## 5. What a player sees
Solving a lesson fades in "SOLVED!" while the machine keeps running and animating. Reset clears it and returns to building, where the level picker opens the next lesson.
