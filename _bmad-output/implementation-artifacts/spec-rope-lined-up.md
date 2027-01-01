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

1. **The parts' data.** The Pulley's tie, groove and rim are in its middle plane. The mount stays: it reaches over the groove and stops a light Weight that is drawn up; moved behind the rope it threw that Weight and the rope off. The post stands 5 cm farther back, clear of the back flank. The spoke and the gold mark, which floated in front of the wheel, lie in its face. The whole Rope anchor moves back 0.18 m, so that its ring is at its origin. The planned levels `counterweight` and `pulley_depth` lose the 0.12 m with which they made up for it.
2. **The start rule**, in how a rope is first laid, never during a Run. On a wheel next to an end that falls, the rope is laid as it will lie once that end hangs straight down: over the top, or, where the other neighbour stands above the wheel and within about its radius of the middle, down against the wheel's side. Where the Pulley's socket is, and so how the Pulley is turned, does not matter there. On every other wheel the law is the one of before. "Falls" is a general fact of the root body of a part: it is dynamic and its gravity is greater than the lift of the air. The bench and the Run ask one function (`FallingEnds.Falls`), so the drawn side and the shown length are those of the Run.

3. **The groove.** The owner, 1 January 2027: "the groove is a good idea and should be done". The live playtest found that a rope in line came off the Pulley when the Hook was about 1 m over the axis: the law laid the rope in the plane through the wheel's centre and its two neighbours, in line no such plane is given, and so the wheel held the rope sideways no better than a ball.
   - **Law.** The rope lies on a wheel at the radius R + H·x²(3 − 2x). x is how far up the flank it rides: R·sin(angle between the rope's plane and the wheel's) / W, at most 1. A tight rope takes the shortest way near to where it lay, and so slides down into the groove. A pull stronger than the flanks takes it over them, and there it lies in its neighbours' plane, which may take it off the wheel. While both ends stand outside the rope's circle, the pull on them is the slope of the length at every height, so the rope gives no energy as long as the length does not jump. How far round the wheel the rope goes is measured in its own plane, with the full turns it had before. An end inside the rope's circle does not hold the plane. By derivation the pull on an end is at most 4.5 times the tension while both ends stand outside the circle. Inside it, in front of the hub, the law is rough, and its [limits](deferred-work.md#rope-end-before-the-hub) are known; they were settled by play.
   - **Data.** A guide port declares the wheel's axle, the groove's half width W and its height H. The law reads them for every guide. A guide without a groove has height 0 and lies in its neighbours' plane everywhere. The Pulley declares its local Z, 8 cm and 4 cm.
   - **Why 4 cm.** The rope is 5 cm in radius, so it lies four fifths of that deep. At the crest of the flanks 3 cm are free on each side of it, at the height of its middle about 2 mm. The height must turn a load 5 cm aside back with the Hook up to 1.5 m over: 1.5 and 2 cm lose it, and 3, 4, 6 and 8 cm hold all 102 machines in line and nearly so and all 60 of the live list for 30 s. **The range is 3 to 8 cm.** In it 4 is the highest that keeps a light Weight outside: drawn up against the rope, its eye stands .44 m from the axis, and the flank's top is at .4 + .04 m.
   - **Why 8 cm wide.** Half the width over the radius is the sine of the greatest angle that the groove can hold: at 11.5° the rope goes over the flank. What holds in play is less ("What comes off" below). 12 and 6 cm, the same slope, was tried: it holds no wheel farther askew and loses machines that 8 and 4 hold, the steep rope among them.
   - **Picture.** The wheel gets two flanks beside the rope, and they are solid. What is seen is what holds: their crests are at .44 m, the R + H of the law, and 8 cm to each side. The law knows the rope by its middle line, so a rope that lies over a flank is drawn sunk into the ring by its radius, 5 cm; nothing physical follows from that.
   - **What it holds for 30 s:** the 102 machines and the live list of 60, among them 16 lifts of 1 and 3 kg and the Pulleys turned in their own plane; loads up to 5 cm aside with the Hook .3 to 1.5 m over; the steep rope.
   - **What comes off, as intended.** The wheel has to stand in line with its rope, or the rope comes off: past 11.5° it lies over a flank and nothing draws it back. Four machines were turned: at 0 to 8° all hold, at 10° three of them, and the fourth, 1 kg level with its Hook, comes off after 7.7 s; at 46° it comes off. A light Weight that a heavy one flings over the wheel, half a radius to the side, takes the rope off, as from a real pulley (`drawnUp`), and so does a load that hangs far in front of the wheel (`edgeSlide`). In none of them does the machine gain energy, the Weight's turning counted.

## Out of scope

- A rope against a wheel that it is not laid over at that point ([deferred](deferred-work.md#rope-through-a-wheel-passed)).

Limits, decided by the coordinator, 1 January 2027, with figures in [E9 to E11](run-logs/spec-rope-lined-up.md):

- **a.** A Weight .1 to .28 m beside the groove opposite a fixed end: 3 of 9 hold, without the groove none ([deferred](deferred-work.md#rope-off-the-side-from-beside-the-groove)).
- **b.** When an end is dragged sideways above the wheel, the rope's way and the length shown jump, by up to 3.5 m ([deferred](deferred-work.md#rope-way-jumps-above-the-wheel)). "No drag jumps more than on main" was dropped as a condition because no rule can meet it: an end led once round the wheel must meet a place where the way changes.
- **c.** A Weight that swings in from 1.2 to 1.8 m out, level with the wheel: 56, 51 and 52 of 60 keep the rope for 30 s, in line, 2 cm and 5 cm aside; without the groove 60, 0 and 0. With the flanks at .39 m and the law before the review it was 58, 53 and 55. Two lost in line then were traced: a contact pushed them sideways, not the groove's law ([deferred](deferred-work.md#rope-off-after-a-hit)).
- **d.** A span that leaves the wheel goes straight to its tie, and passes through the rim of a cheek when it swings sideways ([deferred](deferred-work.md#rope-through-the-rim-of-a-cheek)). Decided 2 January 2027.

## Engine design answers

- **No element in the engine.** The rule reads motion kind, gravity and ambient loads. A Balloon is no special case: its lift is greater than its weight.
- **Deleted.** The one-argument way of measuring from instances alone (`RopeSections.Ways(…, WorkshopInstances, …)`) and every compensation of .12 and .18 m in content and tests. No second path: a Pulley has one groove, and `Start` one rule whose input says of each end whether it falls. The slice's own earlier rules, with the enum `RopeLoads` and its wire role, are gone too. So is the law that laid every rope in its neighbours' plane: the groove's law is the only one, and height 0 is a value of it.
- **Wire.** The compiled guide records carry the groove (`schemas/workshop_wire.fbs`). No save changes.
- **Refused.** A groove that is not whole (an axle that is no direction, a width or a height that is no usable size, a half width over the wheel's radius) and a groove on a port that is no guide, each with its reason.

## Acceptance to tests

All in `RopeLinedUpTests` unless named.

| Row | Test | Control and limits, inline |
| :--- | :--- | :--- |
| A1 Every part with a rope tie ropes in one plane at one depth | `PartsPutDownAtOneDepthAreRopedInOnePlane` | the Hanging bucket's tipping tie is off on purpose |
| A2 2 and 2 kg end over the wheel, .6 m under to .6 m over | `TwoEqualWeightsHangOverThePulley` | rope clear of the wheel, no energy gained |
| A3 1 and 3 kg: the light Weight is drawn up and stays with its rope | `AHeavyWeightDrawsALightOneUpToThePulley` | the heavy one is down |
| A4 Hook, Pulley, Weight by eye | `AWeightHangsFromAHookOverThePulley` | the Hook from 1 m lower to 1 m higher |
| A5 Machines out of line, and a Weight on a ramp in line, keep their rope | `AMachineOutOfLineKeepsItsRopeOverTheWheels` | five scenes, one of them a wheel a little askew |
| A6 Bench side and length are those of the Run; Reset; second Run | `TheBenchShowsTheSideAndTheLengthThatTheRunBeginsWith` | against a Weight, a Hook and a lifting Balloon |
| A7 No jump while dragging past the wheel's height | `TheRopeDoesNotJumpWhileAnEndIsDraggedPastTheHeightOfTheWheel` | a Weight against a Weight and a Hook, a Hook against a Weight |
| A9 A lower wheel between higher ones has the rope under it | `ARopeGoesUnderAWheelThatHangsBetweenHigherOnes` | over the higher wheel; green before too, it guards the limit of the rule |
| A10 A turned Pulley holds as an upright one | `AWeightHangsFromAHookOverATurnedPulley` | turned by 180, 135 and 90 degrees, both ways |
| A11 Two Weights on one side of the wheel, or one under the other | `TwoWeightsOnOneSideHangOverThePulleyInEitherOrder` | both tying orders, mirrored |
| A12 A wheel straight between Hook and Weight | `AWeightHangsBesideAWheelThatStandsInTheWayOfItsRope` | the Hook 1.5 and 3 m above it |
| A13 No jump where the rule promises none | `TheRopeStaysRoundTheWheelWhileOneEndIsDraggedPastTheOther` | up past the other end; sideways under the wheel |
| A14 Nothing pulls a Weight on the bench with its rope on the wheel | `RopeStartTests.AWeightThatNothingPullsStaysOnTheBench` | too short, fitting and loose; without a Pulley |
| A8 What is seen is solid | `VisibleSolidColliderTests` | post, flanks, eye |
| A15 A Hook .3 to 1.5 m over the wheel, the Weight up to 5 cm aside, 30 s | `TheGrooveHoldsTheRopeOfAHookAboveTheWheel` | the live fault |
| A16 A rope that comes off throws nothing | `ARopeThatComesOffTheWheelThrowsNothing` | the wheel 46° across; a light Weight flung from the side |
| A17 The law: the flank draws a load back, a plain wheel lets it go | `RopeWheelPlaneTests.AGrooveDrawsALoadBackThatAPlainWheelLetsGo`, `.ARopeLiesOnTheFloorOfTheGrooveOrOverItsFlank`, `RopeSectionTests.AnEndBeforeTheWheelDrawsTheRopeOverTheFlankOnlyFromFarOut` | the same load without a groove |
| A18 A groove is whole and no wider than its wheel, and only a guide has one | `RopeGuideTests.AGrooveThatIsNotWholeIsRefusedWhereverItIsDeclared`, `.OnlyAGuideHasAGroove` | |
| A19 Every pull is the change of the length: on a flank, close to the circle, at places inside it and outside, over two wheels out of line | `RopeWheelPlaneTests.EveryPullOnAFlankIsTheChangeOfTheLength`, `.AnEndDrawnUpToAGroovedWheelIsPulledAsTheLengthChangesAndNoHarderThanByAPlainOne`, `.EveryPullOverTwoGroovedWheelsOutOfLineIsTheChangeOfTheLength` | the limit of the pull is the plain wheel's |
| A20 Led over the edge of the groove and back, the length jumps only where the rope slides over a flank | `RopeWheelPlaneTests.ARopeOverAGroovedWheelChangesItsLengthAtOnceOnlyWhereItSlidesOverAFlank` | |
| A21 A rope in the groove gains or loses no whole turn when both ends pass the axle in front of the wheel | `RopeWheelPlaneTests.ARopeInItsGrooveGainsNoTurnWhenBothEndsPassTheAxleInFrontOfTheWheel` | up and back down |