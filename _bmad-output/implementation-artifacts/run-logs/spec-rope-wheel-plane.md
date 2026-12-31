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

## E8. Run 1137, what the known limit looks like (30 December 2026)

Accepted by the coordinator; no third repair. Two wheels whose planes are twisted against each other, and a swing: as the rope leaves one of them it is .247 m shorter at once. On the engine the same layout, with 4 kg and with .25 kg, never had its rope more than .004 m over its length and gained no energy. The largest jump of the length, beyond what the Weight itself moved, was .055 m, against 2.477 m on main. So the player would see the rope come off the wheel and, if it is tight, the Weight drawn on by up to a quarter of a metre in a moment; in the engine's run nothing of that was visible.

## E9. Which layouts lead a rope from over the wheel to under it (W13)

128 layouts on the engine, 15 s each: an anchor 2.2 m from the wheel's centre, raised by 0, 30, 60 or 80° and turned out of the wheel's plane by 0, 30, 60 or 90°; a 4 kg Weight 3 m below the centre at eight places, .5 or 1 m in front. The Weight is only let go: the swing comes from where it was put, and nothing pushes it. "Under" is the middle of the arc more than .2 of the radius below the centre.

| Anchor raised by | Layouts | Rope slid from over to under |
| :--- | :--- | :--- |
| 0° or 30° | 64 | 0 |
| 60° | 32 | 2 |
| 80° | 32 | none that starts over the wheel; 15 that start level with its middle or a little under go further down |

The two: turned by 30°, Weight 1 m to the right and .5 m in front; turned by 60°, Weight .5 m to the right and 1 m in front. In both the arc's middle goes from .11 of the radius above the centre to .48 below, after 2 s. So a player meets it only with an anchor steeply above the wheel and out of its plane, and a Weight on the anchor's side. Harder pushes were not searched.

## E10. A Weight drawn up in front of the wheel (W10)

18 layouts, 8 kg against .25, 1 or 4 kg, 4 s. The game refused eight at the start: all six with the Weight .5 m in front, and the two with 4 kg at .8 m. In the other ten the energy of the two together never rose above the start. The 4 kg cross to the far side and reach at most 4.7 m/s, 1 kg 14 m/s and .25 kg 26 m/s. So the lightest is flung fast, but only with what the fall of the 8 kg gives.

## E11. Two ways round a wheel (the common repair after d215cc89)

The blind reviewer's two programs, on the reviewed commit and on the repair. "Moves" leads both ends along a line past two or three wheels of .4 m; "walks" lets both ends wander for 6,000 steps of 2 mm past wheels of .25 to .55 m. A jump is a change of the length beyond the movement of the ends: over 2 cm in the moves, over 1 mm in the walks. The numbers are jumps, and in brackets the worst in metres.

| Layout | d215cc89 | Repair |
| :--- | :--- | :--- |
| Moves, one plane, .1 m or 1 m between the rims, two and three wheels (59,199) | 145 (.61) | 0 |
| Moves, twisted, .1 m, two wheels (22,027) | 714 (.67) | 715 (.67) |
| Moves, twisted, .1 m, three wheels (21,980) | 739 (.63) | 739 (.63) |
| Moves, twisted, 1 m, two wheels (24,480) | 454 (.22) | 453 (.22) |
| Moves, twisted, 1 m, three wheels (24,490) | 450 (.36) | 450 (.36) |
| Walks, one plane, apart, two and three wheels | 181 (.41) | 0 |
| Walks, one plane, rims a few centimetres apart, two wheels | 47 (1.10) | 4 (.19) |
| Walks, one plane, rims a few centimetres apart, three wheels | 17 (.46) | 4 (.02) |
| Walks, twisted, apart, two and three wheels | 28 (.24) | 28 (.24) |
| Walks, twisted, rims a few centimetres apart, two wheels | 27 (.92) | 32 (.92) |
| Walks, twisted, rims a few centimetres apart, three wheels | 19 (.54) | 19 (.54) |

No worst case is worse than before. The jumps left in one plane need wheels of different sizes with a few centimetres between the rims; the game has one size of wheel, and with that there were none. Among twisted wheels the known limit stays as it was.

Five other forms were tried before this one and rejected. Four left jumps; the last two of those made new ones of up to 1.9 m among three wheels that almost touch: there the other path can come off the wheel altogether, is then much shorter, and was taken at once. One refused every path that was shorter by more than the rounding, and held a rope that was laid on the longer way at the start. The last asks only whether the rope still goes the far way round the wheel on the other path.

The drawn path among wheels in one plane was up to .33 m off the law's length and is now at most .039 m off. Among twisted wheels it stays up to .55 m off where the rims almost touch, .31 m with 1 m between them.

## E12. The strand on the wheel, in Chrome

The rope's middle runs at .4 m and the strand is 5 cm thick on each side. The drawn ring reached .435 m, so the strand ran inside it, and at an angle through the wheel's back edge. Now the ring reaches .35 m and the wheel .285 m. The rope's path is unchanged.

A production build of the repaired tree, played in Chrome in the angled view, from the front and from the side, before and during the Run: one wheel straight and at an angle, two and three wheels, a loose rope, a rope that leaves the wheel, a wheel that turns with its rope, the two layouts of E9, a load over the bench's edge, four with two wheels in one plane where the Weight passes the line of the centres, and three saves of the game before this slice. All loaded and ran, without a message in the console. Straight, the strand lies on the ring without a gap. At an angle the tilted loop stands about 3 cm off the ring at the top. No rope ran through a rim or bent visibly between two wheels. Where the anchor stands steeply above the wheel, the rope still runs through the mounting block, which is no obstacle for a rope.

After Reset the picture of five layouts, in which the Weight goes far, differed from the one before, in one of them only in one run of two. The difference is the camera's place: with the angled view chosen again, all seven layouts that were checked for this, four of those five among them, gave the picture from before.

## E13. Cost

Main 634e90b7 against the repair, optimised, windows of .25 s, in the order main, repair, repair, main. Microseconds for each tick, as the fastest window of the two rounds; other work kept the Mac at a load of 23 to 44, and the medians of these rows differ more between two rounds of the same code than between the two codes.

| | 1 rope | 10 ropes | 50 ropes |
| :--- | :--- | :--- | :--- |
| Engine step | 18.0 → 17.5 | 147 → 142 | 753 → 728 |
| Read | 1.4 → 1.4 | 7.4 → 7.0 | 35.4 → 33.4 |
| Drawing's points | .1 → .2 | .8 → 2.3 | 4.4 → 12.4 |
| Whole tick | 46 → 46 | 224 → 210 | 1,057 → 1,031 |
| Allocated in the whole tick, kB | 55.5 → 58.0 | 128 → 141 | 451 → 510 |

A whole Run of 30 s of the machine of 142 parts, which has no rope: medians 377 and 354 µs on main, 351 and 356 on the repair, 424 kB a tick on both.

## E14. More than four wheels (the repair after f9042c2c, 31 December 2026)

f9042c2c let four wheels at most choose their way round. In a tackle the wheels in the middle used these up, and the last one, where the load hangs, had no choice. Now one pass along the rope finds the shortest of all combinations, and every wheel has its choice.

**The case found.** Wheels of .4 m, .6 m apart, in two rows 3 m apart. The end is led 1.2 m round the last one, from 30° before straight down to 50° past it. "Pull" is the part of the pull along the way that the end goes.

| Wheels | Length of a rope laid anew | f9042c2c: length, pull | Repair: length, pull |
| :--- | :--- | :--- | :--- |
| 3 | 13.754 m | 13.754 m, +.33 | 13.754 m, +.33 |
| 6 | 26.544 m | 27.190 m, −.33 | 26.544 m, +.33 |
| 7 | 30.808 m | 31.453 m, −.33 | 30.808 m, +.33 |

**Wandering ends, wheels in one plane.** One to eight wheels in rows and zigzags, .5 to 1.5 m apart, ends outside the wheels, 21,254,763 steps. The numbers are jumps over the movement of the ends, and in brackets the worst in metres.

| Layout | f9042c2c | Repair |
| :--- | :--- | :--- |
| Zigzag, 5 wheels | 7 (2.62) | 0 |
| Zigzag, 6 wheels | 31 (2.99) | 0 |
| Zigzag, 7 wheels | 24 (3.02) | 0 |
| Zigzag, 8 wheels | 29 (2.89) | 0 |
| Row, 2 wheels | 3 (.64) | 1 (.13) |
| All others | 0 | 0 |

The one that is left: two wheels with 1.05 m between the centres. It is not the only one of its kind: E15 has a walk that finds more of them. The length was never longer than the shortest combination, counted one by one. The three jumps in the row of two on f9042c2c came from the side of a wheel that the rope had left (section 4).

**Twisted wheels.** 36 million steps on each version, with two, three and five wheels, twisted or with their centres in a line: 508 jumps on f9042c2c, 509 on the repair, and in each of the 24 layouts the same largest jump that makes the rope shorter. With five wheels in a line and .4 to 1 m between the rims the largest that makes it longer went from .161 to .218 m; elsewhere it is the same. With 1 m and more between the rims the worst was .22 m, in the informed reviewer's walks .34 m, and in the moves of E11 .36 m. With less than .4 m the worst was 1.05 m, in the reviewer's walks 1.09 m with three wheels and 1.28 m with eight. The .501 m of E3 has .53 m between the rims of one pair of its wheels, so it does not contradict the figure for 1 m and more.

Twelve of the 509 came while the rope lay on the same wheels: eleven by .2 to 1.4 cm, and one by .33 m, with two wheels 9.5 cm apart whose centres nearly stood in a line with the end. All are on f9042c2c too.

**Energy.** 900 machines with two or three twisted wheels and a swinging Weight of .25 or 4 kg, 10 s each, all of what the Weight has: height, motion and spin. Seven had a jump of more than 2 cm that makes the path longer. Afterwards the Weight had at most 1.7 cm of height more, from a jump of 4.3 cm; that one came .7 cm above its start, no other did. None gained from a path that became shorter. The informed reviewer's swings gave more: .070 m of height from a jump of .088 m, and .040 from .073, both with three wheels. They measured this again on 5c696364 with the spin counted. The .070 m, with 4 kg, stays; without the spin it is .078. Before the jump the Weight kept what it had to .1 mm. So .070 m is the most measured. This Weight too did not come above its start.

**An end inside a wheel.** The pull reaches 7.4 in the walks and 8.0 in a finer cut of one step of them. There the length also steps by 1.8 cm: 1.9 mm from the wheel's centre, where the legs come to 120° from each other and the choice ends. f9042c2c has the same step. A Weight cannot bring its eye there, because the wheel is solid.

**Drawing.** In a tackle of six wheels the drawn path is up to .020 m off the length while the load is in the plane of the wheels, and up to .12 m when it is 3 cm out of it and passes the line to the wheel before. That is the known limit of twisted planes: two, three and four wheels show the same on f9042c2c.

**Cost.** One evaluation, in microseconds:

| Wheels | 1 | 2 | 4 | 6 | 8 | 16 | 32 |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| f9042c2c | .11 | | | 5.62 | | | |
| Repair | .12 | .50 | 1.60 | 3.81 | 6.90 | 22 to 25 | 51 |

With one wheel and both ends in the middle of the rounding it is .26 on f9042c2c and .38 now.

**In Chrome.** A production build, three tackles of six wheels with a swinging load of 4 kg, .6 and 1 m between the wheels, one of them for the whole Run of 30 s. The strand lay on every wheel while the load hung on either side of the last one. Reset brought back the picture from before, and the console had no message.

## E15. Wheels in one straight line (the closing repair after 5c696364, 31 December 2026)

**The fault.** On 5c696364 a wheel off the rope lost its direction when a wheel beside it was taken up or left, and got a new one from its new neighbours. Where both lay on exactly one line with it, they gave none, and the wheel kept a direction of length 0. The next tick refused that state with "Invalid tensile guide state", and the Run stopped. The blind reviewer found it, with a rope over three or more Pulleys in one row or column, threaded in another order than they stand.

**The repair.** The rule by which a wheel gets its direction at the start now serves here too: the two neighbours give it, and where they lie on one line, the side that the rope is on gives it. At the start that side is the wheel's mark; later it is the side on which the rope runs over the neighbours. The rule always gives a direction of length 1. The check that refused the state is unchanged.

**Runs.** The blind reviewer's 130 machines, 8 s each on the engine: none stops, and no Weight gains more than 1 mm. On 5c696364 the four named machines stop after ticks 312, 336, 320 and 160.

**Walks past a straight row.** The informed reviewer's walk (wheels .4 m in radius, two or three, threaded in the order in which they stand), and the same with three to five wheels threaded in any order:

| Order of the wheels | Ends that move | Steps | Jumps, 5c696364 | Jumps, repair | States without a direction, 5c696364 | The same, repair |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| As they stand | One | 21.6 million | 0 | 0 | 0 | 0 |
| As they stand | Both | 21.6 million | 288 | 288 | 0 | 0 |
| Any | One | 32.4 million | 674 | 674 | 93,855 | 0 |
| Any | Both | 32.4 million | 844 | 844 | 120,551 | 0 |

The largest jump is the same on both versions in each of the 60 layouts. As the wheels stand it is .785 m (three wheels, .9 to 1.2 m between the centres) and at most .193 m from 1.6 m on. In any order it is .834 m, and .272 m from 1.6 m on. On f9042c2c the informed reviewer counted 409 jumps in the second row of the table, up to 14 m. So the repair ends the fault and leaves these jumps as they were; they are [deferred work](../deferred-work.md#rope-straight-row-jump).

**Other walks.** One to eight wheels in rows and zigzags, and the 36 million steps among twisted wheels, give the same figures as 5c696364. The cost is the same within the spread of the measurement.

## E16. A loose rope over a row of wheels (the drawing, after 41eac175, 31 December 2026)

**The fault.** The live playtest saw a loose rope over three Pulleys hang below the middle one and pass through it when it was drawn tight. The length and the pull were right. The tight rope leaves the middle wheel of a straight row, and the page hung all the slack in one arc past it.

**The repair** is in the drawing only: see the contract's section Drawing. The route, the kept state and the engine's rows are unchanged. Three things were found on the way:

- The path was torn beside a wheel that the rope had left, by up to .57 m. The spans in between stood where the arc begins, and now stand where it ends.
- Bent in one point of the rim, the rope cut 5.8 cm into it with .4 m of slack. It now has a short arc there.
- The first version drew a rope with 2 mm to spare .80 m longer than the tight one, over two Pulleys of which one stands close behind the other. The random ropes below showed it. The drawing now counts only the sag.

**Tests.** On 41eac175's drawing 8 of the 14 cases in `RopeDrawingTests` fail; with the repair all 16 pass.

**Random ropes.** 12 million loose ropes over one to eight wheels: in a row, with low wheels, climbing, at different depths, and anywhere.

| | 41eac175 | Repair |
| :--- | :--- | :--- |
| Places where the path is torn | 9.0 million | 0 |
| Drawn length against the rope's own, largest difference | .397 m | .397 m |
| Cut into a wheel that the rope lies or rests on, 99.9% of the ropes over a row, by number of wheels | .079 to .228 m | .035 to .077 m |
| The same with eight wheels of which some stand low | .083 m | .149 m |
| Largest cut of all | .390 m | .390 m |

The large differences in length are between wheels that are twisted against each other, where the law and the path differ (section 5).

**The deeper cuts among eight wheels.** That table counts only wheels that the rope lies or rests on. A rope that 41eac175 draws straight through a wheel it has left is not in it, and the same wheel counts as soon as the rope rests on it. Counted for every wheel that the rope runs past, with 40 lengths from .05 to 2 m of slack and 400 machines in each case:

| Eight wheels, some low | 41eac175 | Repair |
| :--- | :--- | :--- |
| 99.9% / largest cut, anywhere | .336 / .400 m | .204 / .314 m |
| 99.9% / largest cut, on the .1 m grid | .359 / .400 m | .143 / .300 m |
| Machines on the grid with a cut over .15 m | 400 of 400 | 6 of 400 |

- **The worst machine on the grid:** ends (−1.6, .3, .1) and (11.5, −1.4, 0), wheels 1.5 m apart at heights 0, −.3, −.2, −.4, −.3, −.2, −.1 and 0. With .05 m of slack the rope runs .30 m deep through the third wheel. The tight rope does the same: it lies *under* the first wheel and runs from there to the top of the last one, through those between.
- **The cause is the route,** which this repair does not touch. The rope is laid over the first wheel with the second as its neighbour. The wheels between then drop out and the last one becomes the neighbour. Its direction passes beside the one opposite the end, so the plane turns over instead of the way (section 1). The calculated limit for this machine is an end .077 m out of the wheels' plane. Laid with the end 0 to .06 m out, the rope lies over the wheel and cuts nothing; from .1 m on it lies under.
- In all 21 machines with low wheels and a tight rope that cuts more than .1 m, eight wheels, it lies under a wheel. Where the tight rope is clear of the wheels, the loose one cuts .102 m at the most on the grid with eight wheels, .142 m with three or five.
- **A player can build it.** 20,000 random rows for each count of wheels, on the grid, wheels at least .9 m apart, the ones between the ends up to .4 m low: with a Hook and a Weight .9, 1.1, 1.5, 1.8 and 1.8% for two, three, four, five and eight wheels are laid under a wheel and run more than .1 m deep through another. With all points in one plane none is.

**In Chrome, on a local production build of 5ad1cc3a** (31 December 2026; this is not the live playtest): the scenes rowFour, rowFive, orderFour and large, built with a player's controls. In all four the loose rope lies on the wheels it was drawn through before, and is tight again afterwards. Every Run lasted its 30 s, Back to building restored the start with 0.00% of the picture different, and there were no faults and no errors in the console. In orderFour a loose piece still hangs across the face of a wheel that is not between its ends in the rope's order (contract, section Drawing).

## E17. The loose rope over low wheels, after the first review pass (ceccb4ee, 31 December 2026)

**The fault.** Where a piece rests on a low wheel, the way down to that wheel has a slope. The arcs on the neighbouring wheels left it out, so they got shorter at once at the first contact and the rope then cut into them. Now only the slope of the tight rope is left out.

**Which rows the game lays over a low wheel.** The review's row, one middle wheel .7 m low, is not one of them. From .4 m on, the wheel's radius, the rope is laid *under* a single low wheel at the start of a Run, because over it the rope would not touch. Two low wheels beside each other are laid over at .6 m too. The tests use those.

**Tests.** `RopeDrawingTests` has 19 cases. On the reviewed code two fail: two wheels .6 m low with 1 m of slack (.350 m from a centre, not .37 m or more), and the two ropes just clear of and just on them (the picture moves by 3.9 cm, on the repair by 2.2 cm). The row for the order of the wheels passes on both, because that order was right and only had no test.

**Random ropes.** 400 machines of each kind, in one plane, the wheels between the ends of a low row up to 1 m low; .05 to 2.05 m of slack in steps of 2 mm (10.4 million ropes), and the end led across below or beside the last wheel in steps of 5 mm (6.2 million). Every step that moves the picture by more than 2 cm is halved ten times; what then still moves by more than 1 cm is a jump. Rows on the .1 m grid:

| | Wheels | Reviewed code | Repair |
| :--- | :--- | :--- | :--- |
| Machines of 400 with a jump between two slacks, low row / largest jump | 3 | 4 / .029 m | 1 / .020 m |
| | 5 | 56 / .065 m | 21 / .047 m |
| | 8 | 74 / .126 m | 30 / .065 m |
| Largest cut, low row, up to .5 / 1 / 2.05 m of slack | 3 | .045 / .063 / .097 m | .022 / .044 / .080 m |
| | 5 | .073 / .125 / .200 m | .022 / .069 / .148 m |
| | 8 | .086 / .156 / .251 m | .023 / .069 / .167 m |
| The same, even row | 3 | .028 / .050 / .070 m | .028 / .050 / .070 m |

The review then found a deeper cut than this search: .075 m at 1 m of slack, with wheels at (0, 0), (.9, −.7), (1.8, −.7), (2.9, −.4) and (4.4, 0) and ends at (−1, −.6) and (5.5, −.7). So W14 now says less than 8 cm up to 1 m of slack, and less than 16 cm up to 2.05 m.

In even and climbing rows there is no jump between two slacks. Off the grid the repair cuts up to .040, .084 and .141 m with three wheels, some low.

**Between two places of the end** the picture jumps in nearly every machine, on both. That is the older fault of the sag that stands square to the piece ([deferred work](../deferred-work.md#rope-sag-sideways)). The sag straight down was tried: the jumps go from 393 to 52 machines of 400 with one wheel in a row, and from 400 to 0 in climbing rows, but the largest cut with one wheel goes from .116 to .235 m on the grid and from .084 to .289 m off it. It needs more than the direction of the sag, so it is not in this repair.

**In Chrome, on a local production build of the repair** (31 December 2026; this is not the live playtest): the scenes rowFour and rowLow, four Pulleys of which the two in the middle stand .6 m low. In rowLow the loose rope lies on both low wheels and is straight above them when it is tight again. Beside it the loose piece down to the heavy Weight bulges sideways. Both Runs lasted their 30 s, Back to building restored the start with 0.00% of the picture different, and there were no faults and no errors in the console.

## E18. Terminal receipt of the version before E16 (31 December 2026, playtest lane)

- **Approved and published:** SnapshotApproval YES (reported by the coordinator) on commit `27a56ab24a6d8225ff248ee870bf087b4d8ed3c6`, Pages run 52897834751, build mark 639342877695357981.
- **Live playtest: reopened for repair.** Played in the angled view with a player's controls only. No crash and no page or console error. Two faults: a tight rope is drawn slack below the middle wheels, and a rope can change to the other side of a wheel in the first second of a Run.
- **Not a fault (coordinator's decision):** a rope that a Balloon pulls up lifts off an open wheel.

## E19. Terminal receipt of the loose-rope repair (31 December 2026, playtest lane)

- **Approved:** SnapshotApproval by the informed reviewer on `09f38c81`, after the closing check (reported by the coordinator).
- **Published:** commit `09f38c81aefd000cc8fb0cb90aac1ea8131fbb54`, Pages run 52941607007 success. The page showed build mark 639343082524005033 in every scene.
- **Live playtest: pass, with known limits.** Played in the angled view with a player's controls only: looseOverWheel, deepThree, rowFour, rowFive, orderFour, balloonTied, edgeBalloon and large (two Runs). Every Run lasted its 30 s, Back to building restored the start with 0.00% of the picture different, and there were no page or console errors.
- **The first fault of E18 is gone:** in deepThree, rowFour, rowFive and large the loose rope lies on its middle wheels.
- **The second fault of E18 is still there,** as a known limit ([deferred work](../deferred-work.md#rope-side-beside-opposite)): the rope goes from under to over the wheel in looseOverWheel, and in edgeBalloon from over to under and later back.
- **Other known limits seen:** a loose piece down to a heavy Weight bulges sideways (rowFour, rowFive, deepThree, large), and loose pieces cross the faces of two wheels in orderFour.
- **Rope tool:** it lays a rope and lays another over a Pulley after the first was removed in the Weight's panel; three Undos bring the first one back. Clicking or pulling a laid rope does nothing: editing on the rope itself is not built ([player experience](../../../docs/design/player-experience.md)).
