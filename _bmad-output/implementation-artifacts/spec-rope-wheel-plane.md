---
id: SPEC-rope-wheel-plane
title: 'A rope lies in the plane of its two legs on a wheel (ENGINE-ROPE-WHEEL-PLANE)'
type: 'feature'
created: '2026-12-30'
status: 'draft'
baseline_revision: 'cc025215bc6f0d8dba6be64545ff4f5a49ef1a01'
companions:
  - '{project-root}/_bmad/custom/project-engineering-contract.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
  - '{project-root}/docs/testing-guidance.md'
sources:
  - '{project-root}/_bmad-output/implementation-artifacts/spec-rope-creep.md'
  - '{project-root}/docs/design/player-experience.md'
  - '{project-root}/docs/design/constraints-drives-and-transmissions.md'
---

# A rope lies in the plane of its two legs on a wheel

Stage 1 is built. Every figure comes from a calculation outside the game, with points for the loads, unless it says otherwise.

## Why

Today a rope is laid round a wheel in the wheel's own flat plane, and the depth of an eye is added to its leg afterwards. An eye in front of the wheel then has two faults:

- **The length jumps.** An eye that crosses the axis 1.3 m in front of the wheel changes the length by 1.0 m at once.
- **The pull points the wrong way.** The solver pulls along the leg, but the length changes in another direction: 33° off for an eye 0.3 m below the axis, 0.5 m aside and 1.3 m in front, up to 65° in the places calculated. In a flat layout it is 0°.

## Decided (coordinator, 30 December 2026)

The rope lies in the plane through both legs and the wheel's centre. The side is chosen once at the start and kept in the running state. The page draws from the same route function. The drawn wheel stays fixed at first; a turning wheel is judged from pictures afterwards.

## The law

For one wheel of radius R, seen from its centre: the eyes at distances d₁ and d₂, the angle θ between them (0 to 180°), and the angle Θ that the rope goes round from one eye to the other on its side: θ the short way, 360° − θ the other way.

    length = h(d₁) + h(d₂) + R·Θ        h(d) = √(d² − R²) − R·acos(R/d)

This is the exact length of tangent, arc, tangent. **The pull on an eye is the derivative of this one function**, never a second formula. Outside the special places below it is the direction of the leg, with size 1. Flat layouts keep their length of today (5.955 m by both).

### 1. The side

- At the start the rope takes the way that touches the wheel. If both do, it takes the one whose middle lies nearer to the mark on the wheel.
- The side is kept. When the eyes pass through exactly opposite places, the short way becomes the other way and back; both are 180° there, so the length does not jump.
- The running state keeps for each wheel the plane's direction, whether the rope goes the short or the other way, whether it turns the same way there as on the next wheel, and whether it lies on the wheel at all (section 4). A wheel's state follows the points that the rope really runs between, never a wheel that it has left. Beyond 90° between the legs the direction decides, and the way follows from it. Below 90° the way decides, and the direction follows. Each is undefined only where the other one decides. With the direction alone, legs that pass exactly the same direction would change the length by 2.5 m at once (calculated); with both the largest change was 0.2 m for each metre moved.
- An eye that passes *beside* the opposite place keeps its way, and the plane swings round quickly instead. If one substep skips that, the length is wrong by no more than about the distance moved in it. This is reasoned, not calculated.

### 2. Both legs the same way from the wheel

The plane is undefined there. Keeping the last plane and turning it at a limited rate was considered and is not proposed: during the turn the pull would no longer be the derivative of the length, and that can add energy.

Instead Θ is rounded in a narrow band. For θ below ε = 0.1 rad (6°), θ is replaced by θ²/2ε + ε/2. Above it nothing changes. The length and the pull are then both continuous, without any state:

| Angle past the other leg, eye at 2 m | Length | Size of the pull | Sideways part |
| :--- | :--- | :--- | :--- |
| −0.10 rad | 6.7631 m | 1.000 | +0.101 |
| −0.05 | 6.7781 | 0.985 | +0.051 |
| 0 | 6.7831 | 0.980 | 0 |
| +0.05 | 6.7781 | 0.985 | −0.051 |
| +0.10 | 6.7631 | 1.000 | −0.101 |

In the middle of the band the length is 2 cm less than the exact path. The start uses the same function, so this pulls nothing in. The place is a ridge: the rope pushes an eye away from it, so a load does not come to rest or tremble there.

### 3. An eye nearer than the radius

There is no tangent there. The leg counts nothing (h = 0), and the arc's part fades with the distance: Θ becomes 180° + w·(Θ − 180°), with w = x(3 − x²)/2 and x = d/R. With both eyes inside, both factors apply.

Said so that it also holds for a rope that leaves the wheel (4): the eye is put on the surface in its own direction, the length is taken from there, and w mixes it with the length for Θ = 180°. Where the rope lies on the wheel this is the same formula. Without it, an eye that enters the radius while its rope is off the wheel would change the length at once.

- Length and pull stay continuous at the radius and through the centre.
- The pull stays the derivative, but it is stronger than 1: 2.1 at a distance of 0.3 m on the line calculated, and up to 4.6 near the centre in the runs below.
- Some of this cannot be avoided. On the surface the length differs by R·180° between opposite sides, and that must be made up across the wheel, so any continuous rule reaches at least 1.57.
- **What a player sees:** a Weight that is drawn up in front of the wheel is pulled across its face towards the far side, and quickly. Six runs of 3 s, with 4 kg as a point drawn up by 6 or 12 kg and nothing solid in the way, reached 5 to 9 m/s. No energy was gained, and the rope stretched by up to 5 cm. So the law is without a jump, but it can fling a light load.
- Whether a Weight can bring its eye much nearer than 0.3 m in the game is not known. Its body and the solid rim should stop it. **The build measures this first.** If a Weight gets there and is flung, the build stops and the coordinator decides.

### 4. A rope that leaves the wheel

If the arc on the short way falls to nothing, the rope is straight and does not touch the wheel. Its length is the distance between its neighbours. With one wheel, or several whose planes agree, length and pull are continuous at that moment, because both legs lie on one line there. Without this rule the pull is wrong by up to 18°.

While it is off the wheel, the wheel's state goes on following the rope that runs past it. So a wheel that is touched again takes its side and its turning from where the rope then is, not from where it left. Its turning, with or against its neighbours, changes only while the rope is clear of the wheel with the one turning and with the other. If the wheel lies in the way with either, it keeps the turning that it has. So the rope takes a wheel up when it first touches it, and never with a finished arc. After each move the rope drops the wheel that it touches least, or takes up the one that is most in its way, until neither is left.

**Known limit with several wheels.** The planes beside a wheel that the rope leaves or takes up are found from the wheels' centres, so they change at once. If they are twisted against each other, the length can jump then. The limit set for that jump, before any run, is 2·(R₁·δ₁ + R₂·δ₂): the radii of the two neighbours, and at each the angle between the wheel in question and the point that follows it. The law does not keep this limit in every run; see the run log. Those misses are a known limit of the law, not a pass.

### 5. Several wheels

Each wheel's plane goes through its own centre and its two neighbours: an eye, or the *centre* of the next wheel that the rope lies on. So every plane is known at once, and the route is ready in one pass. Only a wheel that the rope leaves or takes up (4) makes a further pass.

The piece between two wheels with radii R₁ and R₂ and centres D apart, turning the same way, counts

    √(D² − (R₁ − R₂)²) − (R₁ + R₂)·90° + (R₁ − R₂)·asin((R₁ − R₂)/D)

(the first version had a minus before the last term; it is zero for equal wheels, the only ones calculated then) and turning opposite ways √(D² − (R₁ + R₂)²) − (R₁ + R₂)·acos((R₁ + R₂)/D). Which of the two holds is settled at the start and kept for as long as the rope lies on the wheel; a wheel that the rope has left follows rule 4. Chosen anew each time, the length would jump when the planes of two wheels turn past a right angle to each other: by 0.08 m for wheels 4 m apart, 0.24 m at 1.4 m. Kept, it is wrong by up to that much after such a turn, but it does not jump. The rows for several wheels show whether a player meets this.

In 4,000 random layouts each with one, two and three wheels, unequal and turning both ways, the pull was the measured change of the length within 10⁻⁸. The length of the drawn path was compared for equal wheels turning the same way only:

| Layout | Length by the law | Length of the drawn path |
| :--- | :--- | :--- |
| Flat | 13.157 m | 13.157 m |
| Second wheel 2 m deeper, as in `pulley_depth` | 11.144 | 11.144 |
| The same, one eye 1 m in front | 12.512 | 12.513 |
| Eye 2 m in front on a leg 1 m high | 10.529 | 10.551 |
| Wheels 1.4 m apart, 1 m of it in depth | 8.702 | 8.704 |

The pull at both eyes has size 1.0000 in all five, and is the derivative by construction. The price is that the drawn path between two wheels that are twisted against each other can be some centimetres longer than the law says, 2.2 cm at worst here.

### 6. Wheels that move or turn

- **A wheel that moves.** The derivative with respect to its centre is the pull on the wheel. Eyes and wheels together sum to zero (below 10⁻⁹), so a rope adds no momentum. The row for moving wheels belongs to `ENGINE-TENSILE-EXTENSIONS`; every wheel of today is fixed. This slice supplies the derivative and leaves the row with its two ends.
- **A wheel that spins about its axis** changes neither length nor pull. The rope runs over it without friction, as today. The drawn angle still follows the rope's travel, and the travel uses the new pull.
- **Friction and drive** stay a law of their own on the travel. This slice adds none.

## Drawing

The route function also gives the points of the path: tangent points and arcs in space. The page draws these for every tight rope over a wheel. Nothing is measured on the page.

## What changes in play

- **Lengths of ropes with an eye in front of the wheel change.** For the bench layouts of the creep repair: 5.757 → 5.173 m, 5.890 → 5.547 m, 4.514 → 4.854 m. A stored rope that is now too short starts with its way. One that is now too long hangs loose, by 0.58 m in the first layout. **The way out is to move one of its parts, or to press "As short as fits".** This affects machines saved between the two updates and is accepted (coordinator, 30 December 2026); the time between them is kept short.
- **A Weight hangs opposite its anchor.** If the anchor stands well in front of the wheel's plane, the Weight comes to hang behind it. With a fixed drawn wheel the rope then crosses the rim at a slant.
- **A rope can slide from over the wheel to under it**, round the front, if one eye is led round the opposite place. Accepted (coordinator, 30 December 2026); W13 measures how a player gets there.

## What goes

`ChooseWinding`, `TangentAngles`, `RopeWinding` and the four passes of `RopeGeometry.EvaluateRoute`; the straight drawing to the mark on a wheel. Tests that hold the flat formula for an eye out of the plane are judged one by one.

## Cost

Estimated, not measured. Counted: about 80 calls of angle functions for each wheel and evaluation today, about 5 with the law; eight evaluations a tick. Assumed: 15 ns a call natively, three times that in the browser. Without the row's solve:

| Ropes over one pulley | Today, browser | With the law, browser |
| :--- | :--- | :--- |
| 1 | 0.03 ms | 0.005 ms |
| 10 | 0.3 ms | 0.05 ms |
| 50 | 1.5 ms | 0.25 ms |

A tick has 8.3 ms. The build measures 1, 10 and 50 before and after.

## Acceptance

Native, real engine. "Still" is 2 cm, one unit of the page, as in SPEC-rope-creep.

- **W1** Flat layouts, one wheel and two: the length is that of straight pieces and arcs worked out by hand. The tests of the creep repair pass.
- **W2** An eye led across the axis in front of the wheel, exactly through and closely beside the other leg's direction and the opposite one, and through the middle, and two wheels whose planes turn past a right angle to each other: the length changes by no more than the eye's step times the greatest pull stated here. Control: the old law fails this with its jump of 1 m.
- **W3** The pull equals the measured change of the length for a small step, in every place of W2, for both eyes and each wheel's centre, with one, two and three wheels, different radii and both turning senses.
- **W4** A Weight on the bench 1.3 m in front of the pulley, on either side and on the axis, stays still for 30 s.
- **W5** A Weight hung under the wheel's middle swings, never wider than at first, and fades no more slowly than the same Weight on a straight rope of like length. Hung at its place of rest, it stays still.
- **W6** Energy of motion and height together never rise above the start by more than 2 cm of the Weight's height, in 30 s: swinging in the plane, pushed out of it, and swinging past the anchor's direction.
- **W7** A heavy end lifts a light one by as much as it falls, over two wheels, one 2 m deeper.
- **W8** A rope drawn straight over one wheel leaves it and lies on it again, without a jerk.
- **W9** The side is kept through a whole Run, and Reset gives back the side of the start.
- **W10** A Weight drawn up in front of the wheel crosses to the far side and is never faster than its fall or its pull explains.
- **W11** The drawn path touches each rim along its arc and is as long as the law says, within 3 cm.
- **W12** A spinning drawn wheel turns by travel over radius, as today.
- **W13** With ordinary parts, a Weight, a pulley, an anchor and what pushes or swings the Weight, the layouts are found in which the rope slides from over the wheel to under it by being led round the front. The record names them and the push or swing that each needs. Control: a Weight that swings in the wheel's plane keeps its rope over the wheel.

What the calculation shows for W5 and W6: three swings of 30 s with a Weight as a point gained at most 0.0037 J/kg, 0.4 mm of height, and did not widen beyond 2 cm. They did not fade either, because the calculation has no loss. The Weight declares no drag, so the game has no intended loss for a free swing either. Whether a Weight on a rope loses swing in the game at all has not been established; so W5 compares with a straight rope instead of naming a time.

## Stages

0. Two measurements before any code of the law, both on the engine of the baseline. First, whether a Weight that swings on a straight rope ever comes to rest and sleeps, with the time and the width; if it never does, that is a finding of its own. Then how near a Weight can bring its eye to the wheel's centre. The second is repeated with the law at the start of stage 2. **Both are done**, on `cc025215`:
   - A swinging Weight never came to rest in 300 s. That is a slice of its own, [ENGINE-STRAND-LOSS](deferred-work.md#engine-strand-loss).
   - In 48 runs of 5 s, a Weight of 4, 1 or 0.25 kg in front of the wheel, drawn up by 8 kg, brought its eye inside the radius twice, both when it started 0.5 m in front of the axis: 1 kg to 0.275 m, 0.25 kg to 0.249 m. The 4 kg came no nearer than 0.575 m.
   - The coordinator then approved stage 1 (30 December 2026). The repeat adds places nearer than 0.5 m in front of the axis, and a doubled pull. **The build stops if a Weight gets inside the radius and leaves faster than today.** A Weight's eye holds one rope and a Weight has at most 8 kg, so the doubled pull is a heavy body with twice the mass and moments, which no machine of the game has.
   - **Measured with the law, and accepted (coordinator, 30 December 2026).** 28 places, 5 s each, drawn up by 8 kg; ×2 is the doubled pull. Speeds are those at which the eye comes out of the radius, and the top speed of any run.

     | Weight, pull | Runs inside, today → law | Nearest (m) | Fastest leaving (m/s) | Top speed (m/s) |
     | :--- | :--- | :--- | :--- | :--- |
     | 4 kg ×1 | 0 → 0 | .563 → .563 | none | 5.04 → 5.18 |
     | 1 kg ×1 | 3 → 0 | .275 → .481 | 2.97 → none | 7.24 → 6.87 |
     | 0.25 kg ×1 | 3 → 2 | .249 → .228 | 3.51 → 5.06 | 7.56 → 7.13 |
     | 4 kg ×2 | 0 → 1 | .481 → .350 | none → 1.18 | 6.40 → 5.76 |
     | 1 kg ×2 | 10 → 1 | .216 → .277 | 3.82 → 4.14 | 7.58 → 7.19 |
     | 0.25 kg ×2 | 4 → 3 | .152 → .284 | 3.80 → 4.80 | 7.86 → 7.28 |

     The build stopped, because some Weights leave faster than today. The reason to accept it: 7 runs come inside instead of 20; with a pull that the game has it is only the lightest Weight, in 2 of 28 places; and it leaves more slowly than it already moved in the same run. That is no fling. **Not taken:** a gentler pull inside the radius. It can lessen the effect but not remove it, since any rule without a jump reaches at least 1.57 there.
1. The law and its derivative as one function, with W1 to W3. The old route goes.
2. The running state and the row, with W4 to W10, W12 and W13, and the measured cost.
3. The drawing, with W11, and pictures for the question of the turning wheel.

## Run log

- **30 December 2026, the state of a wheel that the rope has left.** Until then its side and turning stood still from the moment the rope left it. When the rope came back from another side, it was laid on the wheel with an arc that it did not have: the length jumped by up to 3 m, and the pull was not the change of that length. The state now follows the rope that runs past (rule 4).
- **The limit for a jump, counted two ways.** *Strict* compares the length before and after a step of the calculation. *Each change* adds up the limit for every wheel that leaves or joins within the step. In 1,197 calculated movements the first form of the repair missed the limit 16 times strictly and 4 times by each change; the final form misses it once strictly (two wheels, .247 m, the rope leaves a wheel) and never by each change. The largest jump fell from .410 to .279 m. The pull stayed the change of the length within .0001. **What remains is a known limit of the law, not a pass.** It is accepted because the law without the repair jumps by metres, with a wrong pull.
- **The first form of the repair gained energy.** It changed the turning of a wheel off the rope as soon as the axes crossed a right angle, also while the wheel lay in the way. The rope was then on the wheel at once with an arc of 35°. On the engine a Weight rose .09 m above its start. So the turning changes only while the rope is clear of the wheel both ways. In 1,257 calculated movements the turning had to wait in 30, for 5,983 of 2.3 million steps. Never did the wheel lie in the way with both turnings, and every one of the 33 wheels taken up was taken up with less than 1° on it.
- **On the engine, final form against main.** 33 runs with the worst calculated movements (a) and 60 swings of layouts that can be built (b). Runs with energy more than .02 m above the start: (a) 0, main 2; (b) 0, main 0. Runs with the rope over its length by more than .1 m: (a) 1 (.15 m), main 8; (b) 0, main 6. By more than .4 m: none, main 7 and 2.
- **Six machines over 120 s.** Three with the Weight on the bench and three with it hanging. None creeps, none is drawn up, and in no 10 s is the energy, height and motion together, above that of the start. The Weight tied .06 m out of the plane sways over .02 m, because nothing damps it ([ENGINE-STRAND-LOSS](deferred-work.md#engine-strand-loss)). In one machine, which also swings over .79 m along the wheel, the sway across rises to .10 m at 80 to 90 s. The motion energy along falls at the same time, from .0408 to .0396 m, and comes back when the sway falls. So a swing passes between two directions, as with a real pendulum. Main shows no such exchange, which is no miss: main keeps the rope in one plane.
- **Not taken.** Choosing the state anew each time, or from the first touch only: more and larger jumps. Carrying the length across a change of wheels, so that the jump goes into the rope's allowed length until the rope is loose: calculated on top of the final form it keeps up to .22 m, for up to 26 s, and leaves up to .13 m at the end. A Weight at rest never loosens its rope, so it would hang up to 13 cm lower for the rest of the Run, which a player would see. That is why it was turned down.

## Open

1. The fixed drawn wheel, after the pictures of stage 3. If it turns, its solid rim has to turn with it.
