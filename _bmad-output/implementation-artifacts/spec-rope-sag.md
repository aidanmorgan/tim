# ENGINE-ROPE-SAG: a loose rope hangs as a real rope does

Status: done. Published as `a8a4a01a`, live playtest PASS on 1 January 2027 ([receipt](#terminal-receipt--1-january-2027)). Base: main `021f595e`. Branch: `rope-sag-sideways` (local). Closes `rope-sag-sideways` in [deferred work](deferred-work.md).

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
| S7 | A loose rope that carries a wheel from below lies once round it, also when a leg leans in a little | It is wound once or twice more round the wheel and drawn up to 2.8 m too long |
| S8 | A loose rope over wheels that touch, or that stand nearly one above the other, is as long as it is | The Run stops, or the rope is drawn up to 1.3 m too long |
| S9 | A loose rope that comes to rest on a wheel where its rim is steep runs over that wheel | It is drawn through the wheel, or round its wrong side |

Tests, all in `RopeDrawingTests`: S1 to S4 `ALooseRopeHangsDownAndDoesNotTurnOver`; S3 and S4 over rows also `ALooseRopeRestsOnTheWheelsThatItReaches`; S5 `ATightRopeIsDrawnAlongTheRimsAndAsLongAsItIs`; S6 `WhatARopeHasToSpareHangsBetweenTheWheelsAndNotInItsUprightLegs` and `ARopeThatJustRestsOnAWheelIsDrawnAsOneThatJustHangsClear`; S7 `ALooseRopeThatCarriesAWheelIsNotWoundRoundItAgain`; S8 `ALooseRopeOverWheelsThatStandCloseIsDrawnAsLongAsItIs`; S9 `ALooseRopeRunsOverAWheelThatItMeetsOnASteepRim`. The cases for S1 to S6 that this slice added fail on main. Those for S7 to S9 pass there or are drawn otherwise; they fail on `823a6e86`, the first version of this slice, whose two reviews found the defects. The third row of S8 was wrong only in the first form of the repair.

A chain or cable tied between parts as a rope section would use this code and get this curve; no such part exists yet. Belts and other wheel links are drawn elsewhere, power cords as one straight line, and neither changes.

## What stays

- The law, its running state, the wire format, saves, and the lay that comes first at a start (`rope-first-lay` is its own slice).
- An end that stands above or inside its own wheel: the piece stands on the rim below its end, and its loop hangs down into the wheel; or the picture changes sides at once ([deferred work](deferred-work.md#rope-end-above-wheel)). **More pictures cut a wheel in this way than on main.**
- A loose rope that runs under a wheel clings to its underside.
- An upright loose piece hangs a loop of up to .2 to .33 m below its lower end. If that end is low, the loop goes through the Weight or the bench. The picture knows neither.
- Both ends exactly on the rim of one wheel: no straight piece is left in which the slack could hang, so the rope is drawn as if tight, short by its slack.

## The calculation

- **The curve** is the catenary of the given length. Its bow comes from four Newton steps. Ends one above the other count as 1 mm apart, so the loop hangs straight down and has no side.
- **Sharing.** All pieces have the same bend (the weight against the level pull). A real rope without bending stiffness gives an upright piece none of the slack. So that a rope with only upright pieces still has a place for it, a fifth of a piece's rise counts as width. This one number is chosen, not derived.
- **On a wheel** the end of the arc and the lengths are fitted to each other three times. Each end is found by at most eight steps.
- **How far an arc may go on.** Not past the place where the rim faces down, or where it stands straight below the far end of the piece; and not farther than the piece reaches, as rope that goes on to the rim comes off the piece. So arcs and straight ways are never longer than the rope, and no end finds a second place farther round.
- **Coming to rest.** The place on a wheel that the tight rope clears is found by halving, twelve steps. The arc there turns the way in which the rope runs along the rim.
- All loops are bounded, and the scratch space is made once for each read.

<a id="measured"></a>
## Measured

Random machines with one to eight wheels, in a level row, with low wheels between, and climbing: 60 of each of 26 kinds, 1,560 in all. The slack grows by 2 mm a step up to 2 m, and the end moves across below or above its last wheel by 5 mm a step.

| | main | this slice |
|---|---|---|
| Machines whose picture jumps as the end moves | 1,481 | 79 |
| of these with the end above the rim | 167 | 71 |
| Largest such jump | 4.06 m | 1.11 m |
| Low-row machines that jump as the slack grows, of 360 | 18 | 12 |
| Largest such jump | .047 m | .034 m |
| Deepest cut into a wheel that the tight rope is clear of | .116 m | .023 m |
| Drawn length off by at most | .010 m | .012 m |

Jumps that come with a change of the law's own way are not in these numbers. In the 8 machines that jump with the end not above the rim, a loose piece comes to rest on a low wheel or lifts off it, and one piece becomes two or two become one: .02 to .035 m.

These machines have no rope under a wheel with ends high above it, and no wheels close together. So a second set was made after the reviews: one to four wheels .8 to 3 m apart in any direction, ropes over and under, ends anywhere outside the wheels, 0 to 2 m to spare, the end led on by 1 cm a step. "Carried" has one wheel in the rope, "touching" wheels exactly .8 m apart, "stacked" wheels nearly above each other. Main first, this slice second:

| | Any, 200,000 | Carried, 40,000 | Touching, 40,000 | Stacked, 40,000 |
|---|---|---|---|---|
| Pictures, in thousands | 7,493 / 7,386 | 1,753 / 1,647 | 1,489 / 1,468 | 1,489 / 1,470 |
| Not a number | 0 / 0 | 0 / 0 | 0 / 0 | 0 / 0 |
| Length off by more than 2 cm | 13,549 / 10,762 | 0 / 0 | 14 / 0 | 0 / 0 |
| Most | .305 / .348 m | .003 / .004 m | .023 / .018 m | .015 / .015 m |
| Cut deeper than 3 cm | 391,338 / 366,060 | 3,495 / 221,507 | 118,328 / 101,183 | 80,061 / 37,675 |
| of these with an end above its own wheel | 70,691 / 92,378 | 3,495 / 221,507 | 19,877 / 21,475 | 11,610 / 18,955 |
| Deepest | .400 / .400 m | .114 / .400 m | .400 / .400 m | .400 / .400 m |
| Jumps | 10,707 / 1,444 | 27,677 / 3 | 2,664 / 272 | 2,889 / 313 |
| Largest | 3.84 / 2.46 m | 4.02 / .02 m | 3.74 / 1.73 m | 3.97 / 1.81 m |
| Machines that jump farther than on main | 633 | 0 | 125 | 64 |

What this does not reach:

- **Length.** Among "Any", 10,762 pictures are more than 2 cm off, the worst .348 m against .305 m on main. Nearly all have wheels at different depths, where the tight way of the law is itself not as long as its arcs and pieces, as on main. In a sample of 60,000 machines the only ones off with all wheels at one depth were at most .027 m off. Pictures with an end inside a wheel are not in the table: 3,509 of them are off, 3,580 on main.
- **Cuts.** With an end above its own wheel more pictures cut the wheel than on main, and with a carried wheel also deeper.
- **Jumps.** At least three in four of those left happen when the law takes the rope on to a wheel or off it, as on main.

The owner's case, a Weight led across 1 m below its wheel: .32 m for 2 cm on main; now .020 to .022 m.

**Cost.** Median time of the read that lays the ropes, and of the whole tick, in µs, on the Debug build. Lowest to highest of four runs each, main and this slice in turns (A B B A, twice), all code compiled from the start:

| Ropes | Read, main | Read, this slice | Tick, main | Tick, this slice |
|---|---|---|---|---|
| 50 over one wheel, 1 m loose | 217 to 243 | 158 to 186 | 475 to 560 | 424 to 472 |
| 10 over three wheels, 1 m loose | 121 to 131 | 70 to 74 | 242 to 296 | 190 to 211 |
| 50 over one wheel, tight | 29 to 33 | 28 to 29 | 283 to 332 | 289 to 339 |
| 10 over three wheels, tight | 12 | 12 | 132 to 166 | 133 to 153 |

Loose ropes cost less than on main, tight ropes the same. With the run time's usual stepwise compilation the first seconds vary more: 50 loose ropes then read in 461 to 679 µs against 358 to 398 on main, and the smaller loose machines in less time than on main. A tick allocates no more than on main (169 kB against 182 kB with 50 loose ropes).

**In Chrome** (local build of the merge with main `3aeda275`, angled view, 31 December 2026): a Weight dragged by its arrow from right to left below its Pulley in ten steps of .1 m, on a rope 1 m too long; Weights that fall and swing on loose ropes over one Pulley and over two; a loose rope over three Pulleys with a low one between; and a machine built by hand whose rope goes loose in the swing. In every picture the loose pieces hang down, and none turned over. No faults and no console problems. The page has no control for the length of a rope yet, so the four longer ropes came from prepared saves, opened with Load. The parts list has no chain, so none was seen. Belts and power cables look as on the live page. In the machine built by hand the rope also changes the side of its wheel as it swings; it does so on the live page too.

After the repair (page built from the repaired code, 1 January 2027), from prepared saves, at rest and in a Run: a Pulley carried in a loose rope between two upright legs; a rope over one and under the other of two touching Pulleys; a rope over a Pulley and past a second one almost straight below it. Each rope lies once on each wheel, and its loose pieces hang down. No faults and no console problems. Nothing moved in these three.

## Assumptions

- The world's up is `+Y`, as in all presentation code.
- A wheel holds a loose rope up from below; a rope that hangs beside a wheel that it does not run past is drawn without regard to it, as before.

## Terminal receipt — 1 January 2027

- **Published:** commit `a8a4a01a3a356185821718e62ce290a329d240dd`, Pages run 53000218075 success, build mark 639343330084011654 on the live page.
- **Live playtest: PASS**, 1 January 2027, in Chrome through Playwright with a player's controls only, in the angled view. No rope flipped, wound itself round a wheel or stopped a Run. No page or console error.
- **Pages played on:** later builds that contain this commit: `ca531ecf` (639343363915617444), `ba91b74b` (639343377227693321) and `40dc36df` (639343404283419979).

| Played | Result | Seen on the live page |
| --- | --- | --- |
| Weight led by its arrow 1 m across below its Pulley, then swinging | PASS | The rope lies round the wheel and changes sides with the swing, as before |
| Loose rope over two and over three Pulleys | PASS | Hangs in smooth loops and lies still |
| Two touching Pulleys, and one above the other, loose | PASS | No winding. One above the other: the rope changes sides as the caught Weight swings below |
| Loose rope under a Pulley, both ends above | PASS | Clings to the underside of the wheel, as this record says |
| Pulley upside down | PASS | A loop hangs beside the wheel and crosses its lower edge from about .06 to .5 s, then lies still; known and accepted |
| Tight ropes: two and three Pulleys, a rope at an angle still and swinging, a light Weight drawn up to the wheel, six Pulleys as a tackle | PASS | As before; the drawn-up Weight's rope now lies on the wheel's rim |
| Belts and power cables in a large machine with ropes | PASS | Two whole Runs, as before |
| Save, page left and opened again, Load | PASS | The machine returns, and its ropes run as before |

Every scene in the table ran its whole 30 s and ended by itself; Back to building restored the bench.

**Finding, not of this slice:** a rope tied level across its Pulley goes through the wheel at the start of a Run. This slice draws the rope and does not lay it. The scenes are in [deferred work](deferred-work.md#rope-side-beside-opposite).

**Not tested:** a chain (the parts list has none), and a rope lengthened by a control (the page has none; the ropes in the loose scenes go loose because a Weight tied high beside its wheel falls).
