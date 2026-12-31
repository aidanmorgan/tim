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

All three stages are built, except the pictures for the question of the turning wheel. Every figure comes from a calculation outside the game, with points for the loads, unless it says otherwise.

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
- The running state keeps for each wheel the plane's direction, whether the rope goes the short or the other way, whether it turns the same way there as on the next wheel, and whether it lies on the wheel at all (section 4). A wheel's state follows the points that the rope really runs between, never a wheel that it has left. Beyond 120° between the legs the direction decides, and the way follows from it. Below 120° the way decides, and the direction follows. On the other way the direction is kept as well, so that the rope can go a little more than the full turn round, until the way of section 2 is the shorter one. Each is undefined only where the other one decides. With the direction alone, legs that pass exactly the same direction would change the length by 2.5 m at once (calculated); with both the largest change was 0.2 m for each metre moved.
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

**With several wheels** the neighbour whose direction is passed can be a wheel. The rope then has two whole paths, with the wheel turned the one way or the other, and with other pieces and other wheels touched beside it. It takes the shorter of the two, and joins them where they are nearly as long: with Δ the length of the other path less that of this one, b = 2·R·ε and s = ½ − Δ/2b, held between 0 and 1, the length is L + s·Δ − b·s(1 − s). For one wheel that is the table above. With an end inside the wheel's radius, b has the end's weight of section 3 too, so that the rounding is gone when the end is at the centre. The other path counts only while the rope goes the far way round that wheel on it too. Among wheels that almost touch each other it can come off the wheel instead: a much shorter path, but none that the rope can pass into.

Every wheel that the rope goes far round has this choice, however many there are, as long as its legs are less than 120° apart; beyond that it cannot turn over. The rope takes the shortest of all combinations. They need not be tried one by one. The straight pieces between two such wheels depend only on the choice at these two, and the arc on a wheel only on the pieces beside it. So one pass along the rope finds the shortest, carrying for each choice at the last two wheels the best length so far, and joins two paths wheel by wheel as above. Wheels in between that the rope goes near round, or has left, belong to the piece in which they lie. The pull is found by going back through the same pass.

What was built first turned the direction over and kept the turning towards the next wheel. The rope was then drawn .1 m off its length, or more, and jumped by that when it left the wheel; among wheels in one plane too, where section 4 promises that it does not.

### 3. An eye nearer than the radius

There is no tangent there. The leg counts nothing (h = 0), and the arc's part fades with the distance: Θ becomes 180° + w·(Θ − 180°), with w = x(3 − x²)/2 and x = d/R. With both eyes inside, both factors apply.

Said so that it also holds for a rope that leaves the wheel (4): the eye is put on the surface in its own direction, the length is taken from there, and w mixes it with the length for Θ = 180°. Where the rope lies on the wheel this is the same formula. Without it, an eye that enters the radius while its rope is off the wheel would change the length at once.

- With several wheels, the wheel that has the say is the first one from that end that the rope lies on or that has the eye within its radius, never one that the rope has left.
- The drawn arc is not this path. The law's length is a mixture of two paths, which no single arc shows; the page draws the arc that joins the two pieces, up to 1.36 m longer or shorter than the law's in calculated places.
- Length and pull stay continuous at the radius and through the centre.
- The pull stays the derivative, but it is stronger than 1: 2.1 at a distance of 0.3 m on the line calculated, up to 4.6 near the centre in the runs below, and up to 8 within 3 mm of the centre among close wheels in a zigzag. There the length can also step by 1.8 cm, where the wheel's choice (2) ends at 120° between its legs. No Weight can bring its eye there, because the wheel is solid.
- Some of this cannot be avoided. On the surface the length differs by R·180° between opposite sides, and that must be made up across the wheel, so any continuous rule reaches at least 1.57.
- **What a player sees:** a Weight that is drawn up in front of the wheel is pulled across its face towards the far side, and quickly. Six runs of 3 s, with 4 kg as a point drawn up by 6 or 12 kg and nothing solid in the way, reached 5 to 9 m/s. No energy was gained, and the rope stretched by up to 5 cm. So the law is without a jump, but it can fling a light load.
- Whether a Weight can bring its eye much nearer than 0.3 m in the game is not known. Its body and the solid rim should stop it. **The build measures this first.** If a Weight gets there and is flung, the build stops and the coordinator decides.

### 4. A rope that leaves the wheel

If the arc on the short way falls to nothing, the rope is straight and does not touch the wheel. Its length is the distance between its neighbours. With one wheel, or several whose planes agree, length and pull are continuous at that moment, because both legs lie on one line there. Without this rule the pull is wrong by up to 18°. The wheels are open: a rope laid over one can lift off it, as when a Balloon draws it up.

While it is off the wheel, the wheel's state goes on following the rope that runs past it. So a wheel that is touched again takes its side and its turning from where the rope then is, not from where it left. Its turning, with or against its neighbours, changes only while the rope is clear of the wheel with the one turning and with the other. If the wheel lies in the way with either, it keeps the turning that it has. So the rope takes a wheel up when it first touches it, and never with a finished arc. After each move the rope drops the wheel that it touches least, or takes up the one that is most in its way, until neither is left.

One wheel off the rope says nothing about the side on which the rope runs past it: one whose two neighbours lie to the same side of it. When the rope leaves or takes up a wheel beside it, its neighbours change, and its old side would lay the rope round it the wrong way, by up to .64 m in a row of two. So it forgets that side and takes the near way from its new neighbours. Where these lie on one line with it they show no way round. Then it takes the side on which the rope runs over them, as a wheel at the start takes the side of its mark. One rule serves both, and it always gives a direction, so a wheel never has a state without one.

**Known limit with a straight row of wheels.** In one plane the length can still jump when the rope leaves the wheels of a straight row and takes them up again:

- Wheels threaded in the order in which they stand, one end fixed: no jump in 21.6 million steps with two and three wheels.
- The same with both ends moving freely past the row: 288 jumps in 21.6 million steps, by up to .785 m with three wheels .9 to 1.2 m apart between the centres, and by at most .19 m from 1.6 m on.
- Wheels threaded in another order than they stand, so that the rope doubles back: jumps with one end fixed too, by up to .83 m at .9 to 1.2 m, and up to .27 m from 1.6 m on.

The cause of the second is known by reading: two wheels off the rope never compare their turning senses. The third has not been examined. Both are [deferred work](deferred-work.md#rope-straight-row-jump).

**Known limit with several wheels.** The planes beside a wheel that the rope leaves or takes up are found from the wheels' centres, so they change at once. If they are twisted against each other, the length can jump then. The limit set for that jump, before any run, is 2·(R₁·δ₁ + R₂·δ₂): the radii of the two neighbours, and at each the angle between the wheel in question and the point that follows it. The law does not keep this limit in every run: one of 11,836 random movements misses it, by .244 m ([run log, E3](run-logs/spec-rope-wheel-plane.md)). That miss is a known limit of the law, not a pass. What a player sees of it depends on the direction. If the path round the wheels is at once *shorter*, the rope is too long for it: it hangs loose, and the Weight falls freely by up to that much until the rope is tight again. If the path is at once *longer*, the rope stays tight and draws the Weight in slowly: by .065 m, about 1.3 mm a tick, in the case measured on the engine. A shorter path gives the Weight no energy. A longer one can give it a little, up to about its weight times the jump: the most measured was 7 cm of height, from a jump of 8.8 cm, and no Weight came more than .7 cm above what it had at the start.

With 1 m or more between the rims the largest jump measured is .36 m; with twisted wheels that almost touch it is 1.28 m, with eight of them.

Twisted wheels can also jump, rarely, while the rope lies on the same wheels: by up to 1.4 cm in most layouts, and once by .33 m with two wheels almost touching ([run log, E14](run-logs/spec-rope-wheel-plane.md)).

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

The pull at both eyes has size 1.0000 in all five, and is the derivative by construction. The price is that the drawn path between two wheels that are twisted against each other can be some centimetres longer or shorter than the law says, 2.2 cm at worst here. The law measures that piece as if both wheels lay in one plane. When the planes are twisted, the piece from rim to rim is longer by up to about R²/D if the rope runs along both wheels, shorter by up to as much if it crosses over between them, and bends at the rim by up to R/D: 5.3 cm and 8° for wheels 3 m apart. In 60,000 random tight ropes over two wheels 3 m apart it was 5.2 cm at worst, and 10.4 cm in 20,000 over three. Wheels that almost touch each other and are strongly twisted reach .3 m with two and .55 m with three.

### 6. Wheels that move or turn

- **A wheel that moves.** The derivative with respect to its centre is the pull on the wheel. Eyes and wheels together sum to zero (below 10⁻⁹), so a rope adds no momentum. The row for moving wheels belongs to `ENGINE-TENSILE-EXTENSIONS`; every wheel of today is fixed. This slice supplies the derivative and leaves the row with its two ends.
- **A wheel that spins about its axis** changes neither length nor pull. The rope runs over it without friction, as today. The drawn angle still follows the rope's travel, and the travel uses the new pull.
- **Friction and drive** stay a law of their own on the travel. This slice adds none.

## Drawing

The route function also gives the points of the path: tangent points and arcs in space. The page draws these for every whole rope, tight or loose. What a loose rope is longer than its path hangs in the straight pieces. Nothing is measured on the page.

### A loose rope over wheels that a tight one would leave

The law follows the tight rope, so in a straight row it leaves the wheels in the middle (4). For length and pull that is right. The drawing adds what a loose rope does there, and the law, the kept state and the engine's row know nothing of it:

- **It rests.** A hanging piece that would sag through a wheel it runs past rests on that wheel, where it touches it first on its way down, and is two pieces from there. The wheels are taken in the order in which a rope that is let out meets them, so no later one lifts the rope off an earlier one. A rope that runs under a wheel sags away from it, and one that hangs less deep than a low wheel does not reach it.
- **The slack** is shared among the pieces by the cube of their lengths. That is how one pull through the whole rope bends it alike everywhere. So a piece keeps its shape when it begins to rest on a wheel and is divided there. Shared by the lengths alone, the pieces on both sides would jump.
- **A short arc on the rim, not one point.** A hanging piece runs steeper than a straight one. If it bent in one point it would cut into the rim: by 5.8 cm with .4 m of slack over three wheels, more than the strand's radius of 5 cm, and by more with more slack. So on every wheel that a loose rope lies or rests on, the arc goes on until the piece leaves the rim along it. The sag counts for this, and so does the slope of a piece that runs down to a wheel on which the rope rests. Only what the tight rope runs into the rim already does not count: between wheels at different depths it does so a little, and if that counted too, a rope with 2 mm to spare over two wheels close behind each other would be drawn .8 m longer than a tight one. A tight rope is drawn as before.

**Known limit: a tight rope laid under a wheel and through the next ones.** The law can lay a rope under the first wheel at the start of a Run although its mark is on top, and the tight rope then runs through other wheels. The drawing shows that, tight or loose. It happens when the ends stand some centimetres before or behind the wheels' plane, as a Hook (.06 m before the groove) and a Weight (.12 m behind it) do. Among random rows that a player can build, with two to eight Pulleys on the .1 m grid and the ones between the ends up to .4 m low, .9% to 1.8% with a Hook and a Weight are laid so, and none with all points in one plane. The loose rope then cuts up to .30 m into a wheel. Where the tight rope is clear of the wheels, no loose rope on the grid cuts deeper than .17 m, with up to 2.05 m of slack and wheels up to 1 m low (W14 has the figures for less slack). The cause is in the route, not in the drawing: when the wheels between drop out, the first wheel's next neighbour changes, and its direction passes beside the one opposite the end. The wheel then keeps its way, and the plane turns over (section 1). [Deferred work](deferred-work.md#rope-side-beside-opposite), with a slice of its own.

**Known limit: a rope laid under a low wheel.** At the start the rope takes the marked side of a wheel only if it touches the wheel there (section 1). So a wheel whose centre stands its radius or more, .4 m for a Pulley, below the straight line between its two neighbours has the rope laid under it, although its mark is on top. A single wheel .4 m or more below neighbours of equal height is such a one. A loose rope then does not rest on it from above. Two low wheels beside each other are neighbours of each other, so they are laid over at .6 m too ([run log, E17](run-logs/spec-rope-wheel-plane.md)).

**Known limit: a rope that doubles back.** A hanging piece rests only on the wheels that come between its two ends in the rope's own order. If the wheels are threaded in another order than they stand, a loose piece can hang across the face of a wheel that comes earlier or later in the rope. The live scene orderFour (wheels 1, 3, 2, 4) shows it until the rope is tight again.

**Known limit: a loose rope clings to the underside of a wheel.** A rope led under a wheel stays on it when it is loose, although a real one would hang down from it. The drawing allows slack only in the straight pieces. Accepted for now (coordinator, 31 December 2026).

**Known limit: a piece that hangs almost straight down bulges sideways.** The sag is square to the piece. So a loose piece between a rim and a Weight close below it stands out to one side, and turns over to the other, by up to the width of the bulge, when the Weight passes below the rim. [Deferred work](deferred-work.md#rope-sag-sideways), with a slice of its own.

**Known limit: a small jump where a rope comes to rest.** Between wheels at uneven heights the drawing can move at once by up to 6.5 cm when a piece begins to rest on a wheel: in 52 of 1,200 random low rows on the grid ([run log, E17](run-logs/spec-rope-wheel-plane.md)).

The path travels with each tick's read of the rope: for every span its piece, and the arc on the wheel after it. Between two ticks the page draws between the two paths. If the rope leaves or meets a wheel, rests on one or lifts off it, or is cut, between them, it draws the earlier one.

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

Ropes over many wheels, measured natively on the build: one evaluation in microseconds, eight a tick. "Four at most" is the version in which at most four wheels could choose their way round ([run log, E14](run-logs/spec-rope-wheel-plane.md)).

| Wheels | 1 | 2 | 4 | 6 | 8 | 16 | 32 |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| Four at most | .11 | | | 5.62 | | | |
| Every wheel | .12 | .50 | 1.60 | 3.81 | 6.90 | 22 to 25 | 51 |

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
- **W11** The drawn path touches each rim along its arc and is as long as the law says, within 3 cm. Over several wheels it may be longer or shorter by the twist of their planes, up to R²/D for each piece between two wheels (section 5), and among wheels in one plane it differs by no more than the rounding of section 2, R/20 for each wheel. The strand lies on the drawn rim, neither in it nor above it.
- **W12** A spinning drawn wheel turns by travel over radius, as today.
- **W13** With ordinary parts, a Weight, a pulley, an anchor and what pushes or swings the Weight, the layouts are found in which the rope slides from over the wheel to under it by being led round the front. The record names them and the push or swing that each needs. Control: a Weight that swings in the wheel's plane keeps its rope over the wheel.
- **W14** A loose rope over a row of three, four or five wheels lies on each of them and hangs between them, also on one that stands too low for the tight rope and in a row that climbs, where the start lays the rope over that wheel (known limit: a rope laid under a low wheel). It rests on the wheels that it reaches as it is let out, and hangs clear of the others. It cuts less than 3 cm into a rim with up to .5 m of slack, less than 8 cm with up to 1 m and less than 16 cm with up to 2.05 m. That holds for rows on the .1 m grid with .9 m or more between the centres, those between the ends up to 1 m low, where the tight rope is clear of the wheels. A rope that just rests on a low wheel is drawn within 2.6 cm of one that is 1 cm shorter and just hangs clear, in the even row of the test; uneven rows have the known limit above. Drawn tight, it lifts off without a jump. A rope that is hardly loose is drawn as long as a tight one, also over wheels at different depths. Controls: a rope under the row, and a wheel lower than the rope hangs, stay free (`RopeDrawingTests`).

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

## Open

1. The fixed drawn wheel, after the pictures of stage 3. If it turns, its solid rim has to turn with it.
