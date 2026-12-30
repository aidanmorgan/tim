# Run log: ENGINE-ROPE-WHEEL-PLANE

Append-only run log of [the contract](../spec-rope-wheel-plane.md).

## E1. The state of a wheel that the rope has left (30 December 2026)

Until then its side and turning stood still from the moment the rope left it. When the rope came back from another side, it was laid on the wheel with an arc that it did not have: the length jumped by up to 3 m, and the pull was not the change of that length. The state now follows the rope that runs past (rule 4 of the contract).

## E2. The first form of the repair gained energy

It changed the turning of a wheel off the rope as soon as the axes crossed a right angle, also while the wheel lay in the way. The rope was then on the wheel at once with an arc of 35°. On the engine a Weight rose .09 m above its start. So the turning changes only while the rope is clear of the wheel both ways.

## E3. The limit for a jump, counted two ways

*Strict* compares the length before and after a step of the calculation. *Each change* adds up the limit for every wheel that leaves or joins within the step. The limit itself was set before any run and was not moved.

| Calculated movements | Strict | Each change | Largest jump | Longer at once, at most |
| :--- | :--- | :--- | :--- | :--- |
| 1,197, first form | 16 | 4 | .410 m | .372 m |
| 1,197, final form | 1 | 0 | .279 m | .199 m |
| 11,836 random ones, final form | 1 | 0 | .501 m | .199 m |

The one miss in the 11,836 is the swing with two wheels, number 1137: .247 m as the rope leaves a wheel, .244 m over the limit. It is the same movement as the miss in the 1,197, which has it among the 17 worst (two wheels, number 6). The jump of .501 m makes the rope shorter and keeps the limit (three wheels in a line, number 2078). The pull was the change of the length within .0001 throughout.

**What remains is a known limit of the law, not a pass.** It is accepted because the law without the repair jumps by metres, with a wrong pull.

How often no clear moment exists: in 189 of all 11,913 runs the turning had to wait, for 53,399 of 20.9 million steps. Never did the wheel lie in the way with both turnings. Of 187 wheels taken up, 186 had less than 1° on them and one had 2.2°, in a step in which its neighbours changed too.

## E4. The engine, final form against main

33 runs with the worst calculated movements (a) and 60 swings of layouts that can be built (b).

| | (a) main | (a) final | (b) main | (b) final |
| :--- | :--- | :--- | :--- | :--- |
| Energy more than .02 m above the start | 2 | 0 | 0 | 0 |
| Rope over its length by more than .1 m | 8 | 1 (.15 m) | 6 | 0 |
| Rope over its length by more than .4 m | 7 | 0 | 2 | 0 |
| Weight held at a wheel for a second or more | 7 | 0 | 1 | 1 |

The one held Weight in (b), on both, has a rope that is only as long as that.

## E5. Six machines over 120 s

Three with the Weight on the bench and three with it hanging. None creeps, none is drawn up, and in no 10 s is the energy, height and motion together, above that of the start. A Weight tied .06 m out of the plane sways over .02 m, because nothing damps it ([ENGINE-STRAND-LOSS](../deferred-work.md#engine-strand-loss)).

In one machine, which also swings over .79 m along the wheel, the sway across rises to .10 m at 80 to 90 s. The motion energy along falls at the same time, from .0408 to .0396 m, and comes back to .0401 m when the sway falls. So a swing passes between two directions, as with a real pendulum. Main shows no such exchange, which is no miss: main keeps the rope in one plane.

## E6. Cost, native

Microseconds a tick, optimised build, the lowest of six turns in which main and the final form alternated, at a load of 27 to 40 from other lanes. "Law" is eight evaluations of the length for each rope, "engine" a whole tick with one wheel for each rope.

| | 1 rope | 10 ropes | 50 ropes |
| :--- | :--- | :--- | :--- |
| Law, one wheel, main > final | 2.2 > 1.0 | 21.7 > 10.2 | 109.5 > 51.5 |
| Law, three wheels, main > final | 7.3 > 2.1 | 74.2 > 21.7 | 372 > 109 |
| Engine, main > final | 44.7 > 43.4 | 212 > 200 | 967 > 905 |

## E7. Not taken

- Choosing the state anew each time, or from the first touch only: more and larger jumps.
- Carrying the length across a change of wheels, so that the jump goes into the rope's allowed length until the rope is loose. Calculated on top of the final form it keeps up to .22 m, for up to 26 s, and leaves up to .14 m at the end. A Weight at rest never loosens its rope, so it would hang that much lower for the rest of the Run, which a player would see.
