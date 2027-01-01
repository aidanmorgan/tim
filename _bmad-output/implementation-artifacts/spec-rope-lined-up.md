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
2. **The start rule**, in how a rope is first laid, never during a Run. On a wheel next to an end that falls, the rope is laid as it will lie once that end hangs straight down: over the top, or, where the other neighbour stands above the wheel and within about its radius of the middle, down against the wheel's side. Where the Pulley's socket is, and so how the Pulley is turned, does not matter there. On every other wheel the law is the one of before. "Falls" is a general fact of the root body of a part: it is dynamic and its gravity is greater than the lift of the air. The bench and the Run ask one function (`FallingEnds.Falls`), so the drawn side and the shown length are those of the Run.

3. **The groove.** The owner, 1 January 2027: "the groove is a good idea and should be done". The live playtest found that a rope in line came off the Pulley when the Hook was about 1 m over the axis: the law laid the rope in the plane through the wheel's centre and its two neighbours, in line no such plane is given, and so the wheel held the rope sideways no better than a ball.
   - **Law.** The rope lies on a wheel at the radius R + H·x²(3 − 2x). x is how far up the flank it rides: R·sin(angle between the rope's plane and the wheel's) / W, at most 1. A tight rope takes the shortest way near to where it lay, and so slides down into the groove. A pull stronger than the flanks takes it over them, and there it lies in its neighbours' plane, which may take it off the wheel. The pull on the ends is the slope of the length at every height, so nothing gives energy.
   - **Data.** A guide port declares the wheel's axle, the groove's half width W and its height H. The law reads them for every guide. A guide without a groove has height 0 and lies in its neighbours' plane everywhere. The Pulley declares its local Z, 8 cm and 4 cm.
   - **Why 4 cm.** The rope is 5 cm in radius, so it lies four fifths of that deep, and 3 cm of groove are free on each side of it. The height must turn a load 5 cm aside back with the Hook up to 1.5 m over: 1.5 and 2 cm lose it, and 3, 4, 6 and 8 cm hold all 102 machines in line and nearly so and all 60 of the live list for 30 s. **The range is 3 to 8 cm.** In it 4 is the highest that keeps a light Weight outside: drawn up against the rope, its eye stands .44 m from the axis, and the flank's top is at .4 + .04 m.
   - **Picture.** The wheel gets two flanks beside the rope with that depth and that width, and they are solid.

## Out of scope

- A rope against a wheel that it is not laid over at that point ([deferred](deferred-work.md#rope-through-a-wheel-passed)).

Three limits, accepted by the coordinator on 1 January 2027, with figures and causes in [E9](run-logs/spec-rope-lined-up.md):

- **a.** A Weight .1 to .28 m beside the groove opposite a fixed end comes off the side: 0 of 9 hold, main held 4 ([deferred](deferred-work.md#rope-off-the-side-from-beside-the-groove)).
- **b.** 1 against 3 kg: 3 of 9 keep the rope for 15 s, as many as on main but not the same. In the other six it comes off after 3 to 14 s: the light Weight lies against the wheel and slips off it ([deferred](deferred-work.md#light-load-slips-off-the-wheel)).
- **c.** When an end is dragged sideways above the wheel, the rope's way and the length shown jump, by up to 3.5 m ([deferred](deferred-work.md#rope-way-jumps-above-the-wheel)). "No drag jumps more than on main" was dropped as a condition because no rule can meet it: an end led once round the wheel must meet a place where the way changes.

## Engine design answers

- **No element in the engine.** The rule reads motion kind, gravity and ambient loads. A Balloon is no special case: its lift is greater than its weight.
- **Deleted.** The one-argument way of measuring from instances alone (`RopeSections.Ways(…, WorkshopInstances, …)`) and every compensation of .12 and .18 m in content and tests. No second path: a Pulley has one groove, and `Start` one rule whose input says of each end whether it falls. The slice's own earlier rules, with the enum `RopeLoads` and its wire role, are gone too.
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
| A10 A turned Pulley holds as an upright one | `AWeightHangsFromAHookOverATurnedPulley` | turned by 180, 135 and 90 degrees, both ways |
| A11 Two Weights on one side of the wheel, or one under the other | `TwoWeightsOnOneSideHangOverThePulleyInEitherOrder` | both tying orders, mirrored |
| A12 A wheel straight between Hook and Weight | `AWeightHangsBesideAWheelThatStandsInTheWayOfItsRope` | the Hook 1.5 and 3 m above it |
| A13 No jump where the rule promises none | `TheRopeStaysRoundTheWheelWhileOneEndIsDraggedPastTheOther` | up past the other end; sideways under the wheel |
| A14 Nothing pulls a Weight on the bench with its rope on the wheel | `RopeStartTests.AWeightThatNothingPullsStaysOnTheBench` | too short, fitting and loose; without a Pulley |
| A8 What is seen is solid | `VisibleSolidColliderTests` | post, rim, eye |
