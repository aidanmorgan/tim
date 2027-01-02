---
id: SPEC-strand-loss
title: 'A taut strand rubs where it is held (ENGINE-STRAND-LOSS)'
type: 'feature'
created: '2027-01-02'
status: 'in-review'
baseline_revision: '5adf51d4'
companions:
  - '{project-root}/_bmad/custom/project-engineering-contract.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
  - '{project-root}/docs/testing-guidance.md'
sources:
  - '{project-root}/docs/design/physics-core-and-soa.md'
  - '{project-root}/docs/design/constraints-drives-and-transmissions.md'
  - '{project-root}/docs/planning/elements/CAT-067-weight.md'
  - '{project-root}/docs/planning/elements/CAT-053-pulley.md'
---

# A taut strand rubs where it is held

## Why

- A Weight on a rope tips and spins about its knot for the whole 30 s of a Run.
- A Pulley that stands a few degrees out of its rope's line loses the rope within 30 s in 110 of 387 machines.

**Cause, the same for both.** A rope only pulls. Nothing takes energy from the turning between the rope and what holds it. So a tip or a spin at the knot lives for ever. At a wheel that stands askew the swing along the wheel feeds a swing to its side, which grows until the rope slips over the flank.

## What changes

1. **Law.** Where a taut strand is held, it resists being turned against its own straight piece, with at most the moment *lever × tension*. It is dry friction: one `Coulomb` block for each place over the strand's own row. It only takes energy, it fades with the tension and a slack strand has none. A body that turns with its strand, as a pendulum in line does, meets none of it.
2. **The lever is a value of the place**, in metres, and the law never asks who holds the strand or whether it can move:

   | Place (`RopeAttachmentRole`) | Lever | Why |
   | :--- | :--- | :--- |
   | `Load`, a knot tied to a body | 3 mm | about .3 of a rope of 1 cm in radius; general knowledge of ropes, not looked up |
   | `Anchor`, a ring or hook that the rope tips freely in | 0 | with friction here the swing in line itself dies (Rejected, 2) |
   | `Guide`, a wheel | 5 % of its radius, 2 cm on the Pulley | general knowledge of ropes, not looked up; 3 % held all machines too |

   0 is a valid value and means no friction. A negative or nonfinite lever is refused with a reason, in `TensileSpanDeclaration.Validate`.
3. **What each place resists.** An end resists every turning across its piece. A wheel resists only the turning out of the strand's plane on it; along the wheel the rope runs as free as before. Twist is resisted once for each strand, between its two ends, by the greater of their two levers. So a rope is free to tip in a Hook's eye, whose lever is 0, but the knot of the Weight on it still stops the Weight's spinning: the rope winds up and rubs in itself.
4. **Wire.** `TensileSpanRecord` carries `friction_arm_a` and `friction_arm_b`. A record without one of them is refused by name. All writers and readers change together. No save changes, because a save holds the connection and not its spans.

A knot on a body that stands still has its friction too. That is intended: a rope tied to a beam rubs there.

**Belt and chain do not meet this law.** A belt is a `Transmission` row between two hinges. The Drive chain (EL-201) is not built, and is planned as a bilateral transmission. Neither is a strand.

## What stays

- A Weight that swings in line with its rope goes on swinging for the length of a puzzle, and keeps its machine awake. That is intended.
- No drag on a body, no change to a free fall.
- **Resting tilt.** A friction of 3 mm × the tension can hold a Weight crooked by at most asin(.003 / .28) = .6°, for the smallest Weight, whose middle hangs .28 m under its tie. Larger ones have a longer lever and less tilt. That cannot be seen.

## Rejected

1. **A damper on the relative turning.** Its moment goes with the speed, so its constant has to be chosen for each mass, and a slow tip never ends.
2. **The same friction at the Hook.** The swing in line falls from .49 to .43 rad in 30 s, and on a rope of .4 m to .07 rad. Lessons rely on that swing.
3. **Friction at the knot only.** It cures the tipping, but 11 of 65 sampled turned Pulleys still lose their rope.

## Engine design answers

- **No element in the engine.** The law reads a span's levers and its path. `StrandHold.FrictionArm` maps the role of a socket to its lever in one switch, at compile time. The code says "friction arm", because the lever is a part of the game and the solver may name none.
- **No new solver and no second rule.** The rows join the one table as a new family, `StrandFriction`, after `TensileSpan`. They use the block friction that contacts use.
- **Momentum.** The forces and moments of each row add up to nothing, so a pair of free bodies keeps its drift and its turning.
- **Short pieces.** A straight piece no longer than the lever is left alone: on it the friction would push harder than the strand pulls.
- **A piece along the axle.** A wheel's place has no row while the straight piece runs along its axle, because then no turning is out of the strand's plane.
- **Names of the rows.** A wheel's two places are numbered by its index on the route. A place so keeps its own impulse when the strand leaves or takes another wheel.

## Acceptance to tests

All in `StrandFrictionTests`. "Without" is the value of the defect.

| Row | Test | Right, and without | Control and limits |
| :--- | :--- | :--- | :--- |
| A1 Tipping ends, the swing stays | `AWeightStopsTippingAboutItsKnotAndGoesOnSwinging` | after 30 s less than half the tip of the same machine whose ropes rub nowhere | .25, 1 and 8 kg; the swing keeps over half; no energy gained |
| A2 A swing in line loses nothing | `AWeightThatSwingsInLineWithItsRopeKeepsItsSwing` | over .46 of .5 rad after 30 s; a loss against the world leaves .43 | .25 and 1 kg |
| A3 A Weight hangs straight | `ATippedWeightComesToHangStraightUnderItsRope` | under .09 rad; a rope as stiff as its radius .18 | the smallest Weight, the worst case |
| A4 A spin ends | `AWeightThatSpinsAboutItsRopeComesToRest` | under 1.5 rad/s after 30 s; without 3 | .25 and 8 kg; straight and over a Pulley |
| A5 A turned Pulley keeps its rope | `ARopeStaysOnAPulleyThatStandsALittleAskew` | on for 30 s; without off after 6.6 to 21 s | 4 to 12° and -10°, 1 kg; 4°, 8 kg; 0°; the swing along the wheel stays |
| A6 No effect without tension or lever | `OnlyATautStrandThatIsHeldWithFrictionSlowsASpin` | of 5 rad/s, 5 stay | taut with a lever: 3.5 are left after .5 s, with twice the friction 2 |
| A7 The place decides, not its body | `APlaceThatStandsStillRubsByItsLeverToo` | a place that stands still rubs by its lever | the same place with lever 0 |
| A8 Momentum is kept | `TwoFreeBodiesOnARopeKeepTheirMotionTogetherWhileTheSpinOfOneDiesDown` | drift under .0015 m/s; without the answering forces .003 | both balls free |
| A9 No jitter on a very light turning mass | `ABodyThatHardlyResistsTurningComesToRestWithoutShaking` | comes to rest and stays | a ball of 1 kg and 3.5 cm, 4.9e-4 kg m² |
| A10 Three wheels | `ARopeOverThreePulleysCalmsDownAndGainsNothing` | the side swing halves; without it stays | no energy gained; the rope stays on |
| A11 A Pulley in line turns as easily | `AWeightALittleHeavierThanTheOtherStillDrawsItUpOverAPulley` | 1.05 kg draws up 1 kg by over .3 m in 2 s; held by friction 0 | |
| A12 Levers reach the engine | `EveryPlaceOfARopeReachesTheEngineWithItsOwnLever` | Hook 0, knot 3 mm, wheel 2 cm | the same on both sides of a wheel |
| A13 A lever that is none is refused | `ALeverThatIsNoFrictionIsRefused` | typed message | negative, NaN, infinite |
| A14 A message without a lever is refused | `ASpanThatArrivesWithoutAFrictionArmIsRefused` | `MissingField` | the untouched message is read |
| A15 A wheel has one lever | `TwoSpansThatGiveTheirWheelDifferentLeversAreRefused` | refused | the same spans unchanged are taken |
| A16 A place keeps its impulse | `APlaceKeepsItsOwnImpulseWhenTheStrandLeavesAnotherWheel` | the keys of the places behind the wheel stay | the left wheel has no rows |
| A17 A piece along the axle | `APieceOfStrandAlongTheAxleOfItsWheelLeavesEveryFrictionANumber` | every direction is a number | the other wheel still rubs |
| A18 A still Weight falls asleep | `AWeightThatHangsStillFallsAsleep` | asleep within 3 s | .25 and 8 kg; straight and over a Pulley |

## Measurements

Two Debug builds of the same probe, 2 January 2027: main (5adf51d4) and this slice. Each Run is 30 s. Angles are the largest in the last 3 s, in rad.

**Ropes that come off**

| Series | Main | This slice |
| :--- | ---: | ---: |
| Pulley turned 4 to 12°, Hook and Weight about level | 110 of 387 | 0 of 387 |
| Hook, Pulley and Weight in line | 0 of 102 | 0 of 102 |

No machine that held before loses its rope now. The traced machine (Pulley turned 8°) swung .8 m aside before its rope came off at 14.1 s; now .004 m aside is left, and the swing along the wheel is still about 1 m.

**Weight on a rope of 1.8 m**

| Start | Mass | Tip, main → slice | Swing, main → slice |
| :--- | ---: | :--- | :--- |
| Swung .5, standing crooked to its rope | .25 kg | .358 → .006 | .474 → .454 |
| | 1 kg | .384 → .014 | .471 → .444 |
| | 8 kg | .468 → .056 | .451 → .365 |
| Tipped .5, rope straight down | .25 kg | .360 → .010 | .063 → .038 |
| | 1 kg | .377 → .010 | .078 → .046 |
| | 8 kg | .436 → .011 | .196 → .106 |
| Swung .5 in line | .25 kg | .038 → .010 | .493 → .492 |
| | 1 kg | .057 → .016 | .493 → .490 |
| | 8 kg | .179 → .089 | .484 → .467 |
| In line, rope of 4 m | 1 kg | .028 → .000 | .496 → .497 |
| In line, rope of .4 m | 1 kg | .260 → .068 | .509 → .395 |

- **Where a swing does lose.** On a short rope, or with a big Weight, the Weight tips against its rope at each end of the swing, and there the knot rubs. The worst case measured is the rope of .4 m, which keeps .395 of .5 rad.
- **Spin about the rope, 3 rad/s.** On main it stays 3.000 for 30 s. Now .25 kg stands within 3 s and 8 kg within 18 s, straight or over a Pulley, and each falls asleep (.25 kg at 2.0 s, 1 kg at 3.2 s, 8 kg at 16.0 s; on main never).
- **Pulley turned 4, 8, 10, 12 and -8° with 8 kg.** Main loses the rope in 4 of 45 machines, this slice in none. Turned -8, -10 and -12° with 1 kg: 2 of 9 on main, none now.
- **Weight level with a Pulley in line, let go 0, 2 or 5 cm out of its plane (.5 to 8 kg).** Main loses the rope in 21 of 180 machines, this slice in 1: 8 kg, 1.8 m out, 2 cm aside, after 8.5 s.
- **Two Pulleys at two depths, nothing turned (1 and 8 kg).** As on main, the rope lies across the face of the first wheel and holds for 30 s: its plane leans 24° at the end on both. This law does not change that.
- **Balloon.** Tipped, it is at rest after .508 s on both builds. Swung, it calms down the same on both.
- **Energy.** No run gains more than .003 J, and main gains the same .003 J in that run (the 4 m rope, 1 kg).

**Cost of a tick.** One rope over a Pulley, Debug, the whole tick with its publication, in the order main, slice, slice, main: 4.74, 5.05, 4.72 and 4.67 million instructions. That is about 4 % more on average, but the two runs of this slice differ by 7 %, so only the order of size is known.
