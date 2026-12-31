# ENGINE-ROPE-SAG: a loose rope hangs as a real rope does

Status: in progress. Base: main `021f595e`. Branch: `rope-sag-sideways` (local). Closes `rope-sag-sideways` in [deferred work](deferred-work.md).

## The defect

A loose piece of rope bends square to the straight line between its ends. When that line is almost upright, the piece stands out sideways, and it turns over to the other side at once when a Weight passes below the rim: .32 m of picture for 2 cm of movement.

## Picture only

The sag is only in the picture. The rope's law (`RopeGeometry.EvaluateRoute`: length and pulls) and its running state take the rope as tight and do not know the sag. `RopeGeometry.LaySpans` is called from `engine/gpu/PhysicsPresentationRead.cs` alone, `RopeGeometry.Draw` from `ui/WorkshopConnections.cs` alone. No save holds a lay. This slice changes no physics.

## What changes

- A loose piece is a hanging curve of its given length in the upright plane through its two ends. It is a function of the two ends and the length, so the wire's `RopeLay` stays as it is and nothing is remembered between ticks.
- All loose pieces of a rope share one horizontal pull. This replaces the share by the cube of the lengths.
- Where a loose piece ends on a wheel, the arc goes on until the piece leaves the rim along it.
- Deleted: the sag square to the line, its 24-step search, the side it took when upright (`UnitX`), and the share by cubes.

## Acceptance

| Row | A player sees | Defect that it excludes |
|---|---|---|
| S1 | The picture moves continuously when an end passes below the rim of its wheel, or one end below or above the other | It turns over by .32 m within 2 cm |
| S2 | A loose piece hangs below the line of its ends, in the upright plane through them | It stands out sideways by up to a third of its length |
| S3 | A loose piece ends on the rim along it and does not cut its wheel worse than on main | It hangs through the wheel |
| S4 | The drawn length equals the length of the rope | A rope that seems to stretch or shrink |
| S5 | A tight rope is drawn as before | Any change of the tight way |
| S6 | Two pieces of one rope share the slack by one horizontal pull: a piece that begins to rest on a wheel keeps its shape | The picture jumps when a piece meets a wheel |

Tests, all in `RopeDrawingTests`: S1 to S4 `ALooseRopeHangsDownAndDoesNotTurnOver`; S3 and S4 over rows also `ALooseRopeRestsOnTheWheelsThatItReaches`; S5 `ATightRopeIsDrawnAlongTheRimsAndAsLongAsItIs`; S6 `WhatARopeHasToSpareHangsBetweenTheWheelsAndNotInItsUprightLegs` and `ARopeThatJustRestsOnAWheelIsDrawnAsOneThatJustHangsClear`. The four new cases fail on main.

Chains and cables use the same code and get the same curve. Belts and other wheel links are drawn elsewhere and do not change.

## What stays

- The law, its running state, the wire format, saves, and the lay that comes first at a start (`rope-first-lay` is its own slice).
- An end that stands above or inside its own wheel: the rope falls to the one or the other side of it, and the picture changes over at once ([deferred work](deferred-work.md#rope-end-above-wheel)).
- A loose rope that runs under a wheel clings to its underside.

## The calculation

- **The curve** is the catenary of the given length. Its bow comes from four Newton steps. Ends one above the other count as 1 mm apart, so the loop hangs straight down and has no side.
- **Sharing.** All pieces have the same bend (the weight against the level pull). A real rope without bending stiffness gives an upright piece none of the slack. So that a rope with only upright pieces still has a place for it, a fifth of a piece's rise counts as width. This one number is chosen, not derived.
- **On a wheel** the end of the arc and the lengths are fitted to each other three times. Each end is found by at most eight steps, 2.7 on average. All loops are bounded, and the scratch space is made once for each read.

<a id="measured"></a>
## Measured

Random machines with one to eight wheels, in a level row, with low wheels between, and climbing: 60 of each of 26 kinds, 1,560 in all. The slack grows by 2 mm a step up to 2 m, and the end moves across below or above its last wheel by 5 mm a step.

| | main | this slice |
|---|---|---|
| Machines whose picture jumps as the end moves | 1,481 | 113 |
| of these with the end above the rim | 167 | 105 |
| Largest such jump | 4.06 m | 3.24 m |
| Low-row machines that jump as the slack grows, of 360 | 18 | 11 |
| Largest such jump | .047 m | .034 m |
| Deepest cut into a wheel that the tight rope is clear of | .116 m | .023 m |
| Drawn length off by at most | .010 m | .012 m |

The owner's case, a Weight led across 1 m below its wheel: .32 m for 2 cm on main; now .020 to .022 m.

## Assumptions

- The world's up is `+Y`, as in all presentation code.
- A wheel holds a loose rope up from below; a rope that hangs beside a wheel that it does not run past is drawn without regard to it, as before.
