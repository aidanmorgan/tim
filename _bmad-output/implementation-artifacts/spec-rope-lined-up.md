---
id: SPEC-rope-lined-up
title: 'Parts put down at one depth hang in one plane (ROPE-LINED-UP)'
type: 'bugfix'
created: '2027-01-01'
status: 'in-review'
baseline_revision: '1a60888eeedaf03611f0195339ecfba19b5065e9'
companions:
  - '{project-root}/_bmad/custom/project-engineering-contract.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
  - '{project-root}/docs/testing-guidance.md'
sources:
  - '{project-root}/docs/design/constraints-drives-and-transmissions.md'
  - '{project-root}/docs/planning/elements/CAT-053-pulley.md'
  - '{project-root}/docs/planning/elements/CAT-058-rope_anchor.md'
---

# Parts put down at one depth hang in one plane

## Why

A rope over a Pulley slips off sideways in the machines that a player builds first. The Pulley's tie, groove and rim stood 0.12 m in front of the part's middle plane and the Rope anchor's ring 0.18 m; the ties of the other parts are in their middle. Parts placed at one depth therefore made a slanted rope. Both offsets came over from old code; no gameplay needs them.

## What changes

1. **The parts' data.** The Pulley's tie, groove and rim are in its middle plane. Mount and post stay: the mount reaches over the groove and stops a light Weight that is drawn up; moved behind the rope it threw that Weight and the rope off. The spoke and the gold mark, which floated in front of the wheel, lie in its face. The whole Rope anchor moves back 0.18 m, so that its ring is at its origin. The planned levels `counterweight` and `pulley_depth` lose the 0.12 m with which they made up for it.
2. **The start rule**, in how a rope is first laid, never during a Run. Where both ends are loads that fall, the side of each wheel is judged as if the loads hung already, and the rope is laid on that side between the real places. Where only one end falls, the rope on the wheel next to it is laid straight when the line to its neighbours passes the wheel on the socket's side without touching it; before, it was laid round the other side and fell off. On every other wheel the law is the one of before. "Falls" is a general fact of a body: it is dynamic and its gravity is greater than the lift of the air. The bench and the Run ask one function (`RopeLoad.Falls`), so the drawn side and the shown length are those of the Run.

## Out of scope

- A rope against a wheel that it is not laid over at that point ([deferred](deferred-work.md#rope-through-a-wheel-passed)).
- A heavy load that draws a light one into the wheel: nothing stops a load at a Pulley.
- Loads that stand beside the groove opposite a fixed end ([deferred](deferred-work.md#rope-off-the-side-from-beside-the-groove)). The coordinator lifted this limit and the one of the ramp on 1 January 2027: what held there held by accident.

## Engine design answers

- **No element in the engine.** The rule reads motion kind, gravity and ambient loads. A Balloon is no special case: its lift is greater than its weight.
- **Deleted.** The one-argument way of measuring from instances alone (`RopeSections.Ways(…, WorkshopInstances, …)`) and every compensation of .12 and .18 m in content and tests. No second path: a Pulley has one groove, and `Start` one rule with the loads as its input.
- **No wire, save or schema change.**

## Acceptance to tests

All in `RopeLinedUpTests` unless named.

| Row | Test | Control and limits, inline |
| :--- | :--- | :--- |
| A1 Every part with a rope tie ropes in one plane at one depth | `PartsPutDownAtOneDepthAreRopedInOnePlane` | the Hanging bucket's tipping tie is off on purpose |
| A2 2 and 2 kg end over the wheel, .6 m under to .6 m over | `TwoEqualWeightsHangOverThePulley` | rope clear of the wheel, no energy gained |
| A3 1 and 3 kg: over until the light Weight is at the wheel | `AHeavyWeightDrawsALightOneUpToThePulley` | the heavy one is down |
| A4 Hook, Pulley, Weight by eye | `AWeightHangsFromAHookOverThePulley` | the Hook from 1 m lower to 1 m higher |
| A5 Machines out of line, and a Weight on a ramp in line, keep their rope | `AMachineOutOfLineKeepsItsRopeOverTheWheels` | six scenes |
| A6 Bench side and length are those of the Run; Reset; second Run | `TheBenchShowsTheSideAndTheLengthThatTheRunBeginsWith` | against a Weight, a Hook and a lifting Balloon |
| A7 No jump while dragging past the wheel's height | `TheRopeDoesNotJumpWhileAnEndIsDraggedPastTheHeightOfTheWheel` | a Weight against a Weight and a Hook, a Hook against a Weight |
| A9 A lower wheel between higher ones has the rope under it | `ARopeGoesUnderAWheelThatHangsBetweenHigherOnes` | over the higher wheel; green before too, it guards the limit of the rule |
| A8 What is seen is solid | `VisibleSolidColliderTests` | post, rim, eye |
