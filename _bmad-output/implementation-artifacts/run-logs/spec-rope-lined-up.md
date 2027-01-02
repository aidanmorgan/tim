# Run log: ROPE-LINED-UP

Append-only run log of [the contract](../spec-rope-lined-up.md).

## E1. What was measured (1 January 2027)

68 machines, 15 s of Run each, on main `1a60888e` and on the slice. The table says where the rope is at the end.

| Machines | Main | Slice |
| :--- | :--- | :--- |
| 2 and 2 kg level with the axis, and .1, .2, .3, .6 m under it | over, off, off, off, over | over at all |
| 2 and 2 kg .05 m under the axis, and .1, .3, .6 m over it | not measured | over at all |
| 1 and 3 kg level, and .1, .2, .3, .6 m under | over, off, off, off, off | off, off, over, off, off; the light Weight comes to the wheel within .7 s, and its later knocks throw the rope off after 2.9 to 14 s. On main the rope slid off within .5 s at .1 to .3 m |
| 1 and 3 kg .05 m under, and .1, .3, .6 m over | not measured | over, off, off, over |
| Hook, Pulley, Weight by eye (11) | 4 over, 7 off | 11 over |
| Weight beside the groove by .1, .2, .28 m, .9 m high | over | over |
| the same, .3 m high | off, off, over | off, over, over |
| the same, at the height of the wheel | off | off |
| Pulley turned 46 degrees | off | over |
| two level wheels, 1 and 2 kg | off both | over both |
| loose rope over the wheel (looseOverWheel) | over | off, as accepted |
| Balloon tied to the other end | off | as main |
| the other 25: drawn up from the side, steep, balloon in the wind, Weight on a ramp, rows, tackles, other orders | | as main, each of them |

What held on main and is lost: looseOverWheel, and 1 and 3 kg level with the wheel, by the knock of the light Weight after 11 s; and the Hooks that stand higher than the wheel, in E6.

In no machine do the Weights gain energy or does a rope run deeper than 0 into a wheel, except the two in E4. Into the Pulley's mount it runs no deeper than on main, .07 m, but for longer: in `steep` for 1,192 of 1,800 ticks against 737, in `drawnUp` 302 against 15, in `edgeBalloon` 196 against 6. The rope now runs in the middle of the mount's depth and no longer at its front.

## E2. The mount behind the rope: tried and taken back

Moved back so that the rope never meets it, the mount pushed a light Weight that was drawn up out to the front. Weight and rope came off at 281 to 395 ticks in 7 of the 9 lifts with 1 and 3 kg, and the two level wheels lost their second rope. In its old place it stops the Weight in line with the rope.

## E3. What was dropped before this slice, and why

- **A rope that the groove holds** kept more machines over the wheel, but a rope at an angle changed its length by up to a metre at once.
- **A rope that stays in the plane of its groove** does not reach a load that stands beside that plane, so it was wrong for every machine out of line.
- **The start rule for a rope with a fixed end** lost the Weight on the ramp and five of nine Weights that stood beside the groove. So it counts only where both ends fall.

## E4. A rope through a wheel that it passes

Wheels threaded in another order than they stand (orderThree, orderFour): the straight piece between two wheels runs .09 m into the one between them. It did so before as well; the rope's plane was .12 m in front and showed .02 to .03 m. [Recorded](../deferred-work.md#rope-through-a-wheel-passed), not cured: it needs a general meeting of rope and wheel.

## E5. Tests and Chrome (1 January 2027)

`RopeLinedUpTests`, 25 cases, Skipped 0 each time:

| Parts' data | Start rule | Result |
| :--- | :--- | :--- |
| main | main | 11 red: lifts, Hook cases, one plane, turned Pulley, two wheels, drag, bench side. Run before the drag test was lengthened |
| slice | main | 7 red: the lifts level and above, the drag, bench side |
| slice | slice | 25 green |

- The drag test first ended at .6 m and was green with main's start rule, so it did not prove that rule. It now goes to 1 m and is red there.
- The 72 affected classes: 4,115 passed and 11 failed, all 11 in `CSharpStaticGateTests` for want of the compiler logs; with the logs those pass. The other four test projects: 506 passed, none failed.
- Chrome, release build, a scripted player with the page's own controls: two level Weights, and a level Hook with a Weight, hang over the wheel after 30 s, seen at an angle, from the front and from the side. No console errors.
- Main `b1b121d7` was merged after these runs. It changes the page's TypeScript and the code check, and in C# only the tests of that check (`CSharpStaticGateTests.OneCheck.cs` and two files of `E2eRunner.Tests`). The game classes above are not run again for it. The Chrome check ran before the merge, so not with main's new page code.

## E6. A Hook higher than the wheel: partly lost

Chrome first played a Hook that stood .2 m too high, and the rope came off. None of the 68 machines had that, so 18 more were measured, with a 4 kg Weight, 15 s each. "Under" is the side that the bench draws.

| Hook over the wheel's axis | Weight level, main | slice | Weight .5 m lower, main | slice | 1 m lower, main | slice |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| .05, .1 m | off | over | off | over | over | over |
| .2, .3, .5 m | under, ends over | under, ends off | off | over | over | over |
| 1 m | under, ends over | under, ends off | under, ends over | under, ends off | off | over |

Eight are won and five are lost. Both builds draw the rope under the wheel in the five. On main the parts stood out of line, and the falling Weight carried the rope round the front of the wheel to its top within .5 s. In one plane it stays under and comes off within .7 s. So main held them by the same crookedness that lost the others.

Cause: where the straight line between Hook and Weight clears the top of the wheel, `RopeGeometry.Laid` lays the rope the far way, under it. E7 tried two cures, E8 cures it.

## E7. Two cures of the higher Hook, tried and not kept

- **A, either side:** where the line clears the wheel, above or below, the rope is laid on the side where the line passes.
- **B, the mark's side:** the same, but only where the line passes on the side of the mark, the top. A line that clears the wheel below still goes over.

| Machines, 15 s | Slice | A | B |
| :--- | :--- | :--- | :--- |
| 18 higher Hooks, over | 13 | 18 | 18 |
| 18 lifts | 12 over | none over | as the slice |
| Hook and Weight 1 m lower | over | off | over |
| Hook below and the line under the wheel, 5 machines | 5 over | 5 off | 5 over |
| Weight beside the groove, 9 machines | 5 over | none over | none over |
| Weight on the ramp | over | not measured | off |
| Loose over the wheel | off | not measured | over |
| `flatThree`, `tackle`, `large-tackle` | under their lower wheels | not measured | laid past the lower wheels |
| Drag of a Weight or Hook, steps of 1 cm, largest step of the length | .28 to .34 m in 11 of 12 | .30 to .34 m in 7 of 12 | .008 m, none |

With A the bench refused `flatTwo`, a Weight over two level wheels ("These are too close for a rope."), which ended the run, so that machine and the 28 after it were not measured. It loses the ordinary machine: with both loads below the wheel the line always passes under it. B cures the Hook and the drag. But with a Weight beside the groove the rope, laid past the top, comes off as the falling Weight pulls it taut; laid under, the same crookedness carried it round to the top. And it takes ropes off the lower wheels of a tackle, which hang between two higher wheels. The order was to stop if the ramp or the groove was lost, so neither was kept.

## E8. The higher Hook cured next to a falling load (1 January 2027)

The coordinator lifted the limits of the ramp and the groove, and took B for the wheels next to a load that falls.

| Machines, 15 s | Before E8 | Now |
| :--- | :--- | :--- |
| 18 higher Hooks, over | 13 | 18 |
| Hook below and the line under the wheel, 5 machines, over | 5 | 5 |
| 18 lifts, over | 12 | 12, the same ones |
| Loose over the wheel | off | over |
| Weight beside the groove, over | 5 of 9 | 0 of 9, [recorded](../deferred-work.md#rope-off-the-side-from-beside-the-groove) |
| Weight on the ramp, as the scene stood | over | off |
| the other machines of the 68, tackles with them | | the same, line for line |
| Drag of a Weight or Hook against the other, 12 drags in steps of 1 cm, largest step of the length | .28 to .34 m in 11 | .008 m |

**Why the ramp loses it.** In that scene Hook and Weight stand both on one side of the wheel, more than 2.5 m away from it. The rope is now laid straight from one to the other, 1.4 m long, and never meets the wheel. Before, it was laid round the wheel's far side and so had the length to reach it. Being out of the plane is not the cause: with the Hook and the wheel moved into the Weight's plane it is the same, and the Weight comes to rest on the slope on its short rope. With the wheel over the upper end of the slope, between Hook and Weight, the rope stays over it. The test has that ramp now.

`RopeLinedUpTests`, 30 cases: with the old rule 6 red (the two higher Hooks, the two drags against a fixed end, the bench against a Hook and a Balloon), with the new one all green.

**Two older tests changed with the rule.** The affected classes on main e83b7724 had 3 red, 4,769 green, 0 skipped.

- `RopeWheelRunTests.ARopeLeavesAWheelAndLiesOnItAgainWithoutAJerk`: the Weight began to the lower right of an anchor 2 m above the wheel's left rim. That is a higher Hook: the rope now goes straight down on the right, so all of its lies were on the right. The Weight now begins on the left at the same height, where the rope hangs free. The side, the counts and the limit on the jerk are as they were.
- `RopeStartTests.AWeightThatNothingPullsStaysOnTheBench(1, .5, wheel)`: laid straight, the rope has a leg that the test's halving took below 5 cm, which the game refuses. The test's builder now stops at 5 cm, as the bench does. In this row the rope no longer lies on the wheel.
- `WireEnumMirrorTests`: `RopeLoads`, new in this slice, had no wire role. It has one now: no record carries it.

**On main 79bf418b**, with compiler logs: the three classes above, `RopeLinedUpTests`, the static gate and the Node harness classes, 556 green, 1 red, 0 skipped. The red one, `EventRingConsumerTests.GuardOnlyTheEventRingMemoryViewsTheRingAndEveryAccessorIsAtomic`, is main's own: 79bf418b renamed `animationControl` to `control` in `workshop-client.ts`, and the test's list still has the old name. This slice changes neither file.

**Chrome, local Release build:** a Hook .3 m and one 1 m above the wheel each keep their Weight over it for a 30 s Run, and after it the bench shows the rope straight again. A Weight pulled from 2.6 to 4.2 m beside that wheel takes the rope from lying on the wheel to straight above it, on one side. No faults, nothing in the console. Laid straight at some heights the rope crosses the Pulley's mount (E2).

## E9. Both reviews failed the rule of E8; the one that replaces it (1 January 2027)

**The fault.** E8 asked where the Pulley has its socket. With the Pulley turned, the rope next to a falling load was laid past the wheel on the wrong side and fell off, and with both ends on one side of the wheel the drawn rope jumped.

**Three rules, measured on the same machines**, 15 s each, the number that end with the rope over the wheel. R0 drops "laid straight on the socket's side" again. R1 is the rule that is in now: on a wheel next to an end that falls, the rope is laid as it will lie once that end hangs.

| Machines | Main 79bf418b | R0 | R1 |
| :--- | :--- | :--- | :--- |
| 18 higher Hooks; the same mirrored | 10 | 13 | 18 |
| 9 lifts of 2 and 2 kg | 5 | 5 | 9 |
| 9 lifts of 1 and 3 kg | 3 | 2 | 3, others than main |
| 9 Hook machines, Pulley turned by 180, 135 or -135 degrees | 6 each | 1 each | 9 each |
| by 90 and by -90 degrees | 4 and 7 | 5 and 4 | 9 and 9 |
| by 45 and by -45 degrees | 5 each | 8 each | 9 each |
| 3 lifts, Pulley turned by 180 degrees | 2 | 0 | 3 |
| 30 pairs of Weights on one side, both tying orders | 30 | 30 | 30 |
| 11 machines put down by eye | 4 | 11 | 11 |
| 9 Weights beside the groove | 4 | 5 | 0 |
| 99 drags, those with a jump over .05 m; the largest | 28; .80 m | 27; .80 m | 21; 3.29 m |
| 12 drags of E8, the largest jump | .34 m | .34 m | .008 m |

A piece of rope runs at most .03, .09 and .09 m into a wheel, in the machines of `rope-through-a-wheel-passed`. No machine gained energy. The other machines of the 68 end as on main. Cleaned of what only the earlier rules needed, R1 gives the same figures, line for line.

**Decision (coordinator).** R1. The condition had been "loses no machine and no drag jumps more than on main". No rule can meet its second half: an end led once round the wheel must meet a place where the way changes. It was dropped on that ground and not because of the figures. The limits below are accepted.

**The limits, looked at.**

- **a. The Weight beside the groove:** 0 of 9. The taut rope stands at an angle to the wheel and slides off over the side.
- **b. 1 against 3 kg:** the light Weight does not throw the rope off when it arrives. Within 1.5 s it lies still against the wheel, its eye .47 m from the axis, and the heavy one swings below. Level with the wheel it starts to slide at 11.1 s, over the edge to the left, and the rope is off at 11.4 s. Put down .3 m above, it starts at 13.2 s, forwards off the rim, and the rope is off at 13.7 s. Put down .05 m below, it lies still to the end. Until the slide the rope lies over the wheel in all three. The informed reviewer pointed out the rows from below, which were then watched too. From -.6 m the light Weight also lies still first, but starts to slide at 2.7 s, forwards off the rim, as the heavy one ends its first long swing to the right; the rope is off at 3.0 s. From -.3 m it starts at 8.5 s and is off at 8.8 s, from -.1 m at 13.7 and 14.1 s, from +.1 m at 11.2 and 11.5 s, each over the edge to the left. Why it lets go when it does is not known.
- **c. The sideways drag:** the jump lies where [the deferred entry](../deferred-work.md#rope-way-jumps-above-the-wheel) says, found in steps of 2 mm at ten heights and with the other end in four places. The largest is 3.46 m: a Hook 3 m above the wheel against a Weight 1 m above and 1.2 m beside it. Those drags were all at the wheel's own depth. The blind reviewer found that an end dragged 1.3 m in front of the wheel also jumps up, down and sideways under it, by up to 1.69 m, and that a Hook dragged straight up at the wheel's depth can jump; the entry names the places.
- **The Hook straight above, 1.5 and 3 m, the rope against the wheel's side:** no limit. In 30 s the Weight swings beside the wheel, never more than .05 m lower than it began, and gains no energy; from 3 m the rope leaves the wheel at the outer end of each swing and lies on it again.

**Deleted:** `RopeLoads`, `RopeLoad`, the hanging of both ends as a case of its own, and the wire role. `FallingEnds` says of each end whether it falls. It is no enum and has no wire role.

**Tests.** With the rule of E8 the new rows were red: the 8 of the turned Pulley, the 4 drags on one side, and the 6 of the Weight on the bench, whose rope never lay on the wheel there, so that they had proved nothing. Of those 6, the two with the Weight's new places, (-1.5, .3) and (-2.5, 0), would also pass under the rule of E8, by the blind reviewer's reading: four rows tell the two rules apart, and all six stay. The pairs on one side and the Hook straight above were green on main and guard that they stay so. `RopeWheelRunTests.ARopeLeavesAWheelAndLiesOnItAgainWithoutAJerk` stands again as on main: the change that E8 made to it is not needed with this rule. Two rows of the bench test have a new place for the Weight, on the wheel's other side, because in front of the middle the rope rightly runs clear of the wheel.

The affected classes with compiler logs: 4,790 green, 0 red, 0 skipped.

**Chrome, local Release build:** a Pulley turned by 180 degrees and an upright one with the Hook .3 m above it each keep their Weight over the wheel for a 30 s Run. Then a Weight above the wheel was pulled sideways over it. To the left of the middle the rope goes from the Hook under the wheel and up its right side to the Weight, and its piece to the Weight runs through the Pulley's mount; .15 m to the right of the middle it runs straight from the Hook to the Weight. The change is sudden and clean: no broken or doubled rope. No faults, nothing in the console.

## E10. The live playtest lost the rope; the groove (1 January 2027)

**The fault.** With the Hook about 1 m over the axis the rope came off sideways, parts at one depth. The law laid the rope in the plane through the wheel's centre and its two neighbours. In line no such plane is given, and the wheel held the rope sideways no better than a ball.

**Sizes of groove**, 30 s each, half width 8 cm unless named:

| Height | 102 machines, over the wheel at the end | live list of 60, hold | `steep` at 0 and 5 cm either side |
| :--- | :--- | :--- | :--- |
| 1.5 cm | 94 | 60 | 3 of 3 |
| 2 cm | 98 | 60 | 3 of 3 |
| 3 cm | 102 | 60 | 3 of 3 |
| 4 cm, taken | 102 | 60 | 3 of 3 |
| 6 and 8 cm | 102 each | 60 each | 3 of 3 each |
| 6 cm, half width 12 cm | 102 | 60 | 0 of 3 |

The 102 are the playtest's twelve machines, offsets up to 5 cm, and Hooks .3 to 1.5 m over. Among the 60 are 16 lifts of 1 and 3 kg.

**With 8 and 4 cm:**

- The Pulley turned in its own plane by 135 degrees either way, the rope laid before or after: all hold.
- 18 lifts hold; 1 against 3 kg holds from all nine heights for 15 s. A Weight .1 to .28 m beside the groove: 3 of 9.
- A wheel turned across its rope, four machines: all hold at 5 to 10 degrees. From 15 degrees some come off. A 4 kg Weight 1.5 m under the wheel holds at every angle.
- `drawnUp` comes off after 1.12 to 1.15 s, `edgeSlide` comes off too; both are intended.
- Where the rope comes off, the energy of the whole machine, the Weight's turning counted, does not rise by more than .004 J. Without the turning the count is wrong: one machine has up to 5.5 J in it.
- The 81 sideways drags: 18 have a jump over .05 m, the largest 3.29 m, as before.

**A Weight that starts far out, level with the wheel.** 60 machines: .5 to 8 kg at 1.2 to 1.8 m, the Hook level at -2.4 or -1.2 m, 30 s. Number that keep the rope:

| Weight aside | Main 4e553d76 | With the groove |
| :--- | :--- | :--- |
| in line | 60 | 58 |
| 2 cm | 0 | 53 |
| 5 cm | 0 | 55 |

Neither of the two lost in line gets its first sideways push from the law of the groove; until then the Weight hangs exactly in the plane.

- 8 kg at 1.8 m, Hook at -1.2 m: at tick 139 it swings up against the Hook, touches it .22 m out of the middle and leaves with .914 m/s sideways. On main the same hit has the same figures, but the rope stays on. Here it is off at 8.1 s. Why the two differ after the hit was not traced.
- 1 kg at 1.5 m, Hook at -2.4 m: at tick 111 it touches both flanks at once, with .908 and .911 N·s, and leaves with .022 m/s sideways. The rope is off at 20.7 s. On main, which has no flanks, it got no sideways speed in the 1,000 ticks traced.

The wider classes on 9a794f55 (run `20270101T140053.7360390Z-9ef721ac`) had 4,813 passes and two failures. `RopeSectionTests` still expected the rope of an end 2 m before the wheel in the slanted plane through both ends; with the groove it is laid in the groove, 6 cm longer, and the test now says so. `WireEnumMirrorTests` refuses `RopeWay` outside the file that declares it and the Simulation worker, so `SlidOver` and `Turned` stand in `RopeGeometry.Route.cs`, unchanged.

Picture in Chrome, local Release build of 9a794f55, two Weights over the Pulley, as close as a player can go. From the side it is a grooved wheel: two cream flanks with the rope between them. In the angled 3D view it is so only in part. The far flank is hardly seen, and the rope, half sunk in the groove, stands as a brown band outside the near one, as if it lay round the wheel's edge.

The shared C# compiler wrote broken assemblies between 21:01 and 21:17. This series was measured again after that on a full rebuild without it; the other figures of E10 come from assemblies built before.

## E11. The repair after the two reviews of d45016b4 (1 January 2027)

Each finding was first looked for with a test on the code of d45016b4.

| Finding | On d45016b4 | After the repair |
| :--- | :--- | :--- |
| 1. An end inside the rope's circle: the pull is not the change of the length | red: at (.39, 0, .04) the pull is -.264 and the length changes by -.466; at (.3, .05, .03) .254 and .051 | green |
| 2. An end just outside the circle is pulled too hard | red: up to 5.37 times the tension in steps of 1 mm, where the test allows 4.7. The reviewer's 126, 41 and 24 were not met | green; by derivation at most 4.5 |
| 3. The section test passes with the rope over the flank | its scene 2 m before the wheel does lie over the flank; the old test did not notice | two rows, .2 m and 2 m before the wheel, that tell groove and flank apart; both pass on the old law too |
| 4. A groove wider than its wheel | red: accepted by the bundle's check | refused with its reason; one rule for all four checks |
| 5. Two grooved wheels out of line | green | green, the test stays as a guard |
| 6. The drawing test allows 4 cm of air in the plane | the limit was too wide | the old limit for that row |
| 9. Over the edge of the groove and back | green: no jump but the intended one | green, the test stays as a guard |

**The law.** An end nearer than the radius no longer holds the plane, and the angle that the askew piece takes off the turning is rounded near the circle. The first form of it softened that angle at every distance; it kept both lists, but lost a 1 kg Weight level with its Hook (`AMachineOutOfLineKeepsItsRopeOverTheWheels`, the turned Pulley). The second form rounds near the circle only, and is the one that stays.

**The flanks** now end at .44 m, where the law lets the rope go over; before they ended at .39 m.

**What holds for 30 s:**

| Series | d45016b4, flanks .39 | The same law, flanks .44 | Repaired law, flanks .44 |
| :--- | :--- | :--- | :--- |
| Live list | 60 of 60 | 60 | 60 |
| Longer list | 102 of 102 | 102 | 102 |
| Level with the Hook: in line, 2 cm, 5 cm aside | 58, 53, 55 of 60 | 56, 50, 52 | 56, 51, 52 |
| `steep` at 0 and 5 cm either side | 3 of 3 | not run | 3 of 3 |
| The Pulley turned in its own plane, 6 machines | 6 | not run | 6 |
| The wheel askew, four machines at 15 angles | 42 of 60 | not run | 42 |
| of these at 5 to 10 degrees | 16 of 16 | not run | 15 |

The one lost at 10 degrees is 1 kg level with its Hook, after 7.7 s. In line that same machine came off at 20.7 s before and holds now. `drawnUp` comes off after 1.13 to 1.17 s, as intended; `edgeSlide` was not run again.

**Tests.** The rope, Pulley, bundle, wire and static-gate classes with matching compiler logs: 1,592 passed, 0 failed, 0 skipped (23 classes, one process). They ran on the working tree that was then committed as e1c349d4, before that commit existed.

**Pictures in Chrome**, local Release build, no faults and nothing in the console. Two Weights over the Pulley: in the angled view the near ring now stands in front of the rope, where in E10 the rope looked laid round the wheel's edge; from the side the rope runs between the two rings. The rings no longer touch the rim: sky is seen through the 3 cm between them, so they look a little like hoops of their own. The Pulley turned by 30 degrees on the bench: the rope lies over the flanks and its top reaches .49 m, where the mount's underside is at .475 m. By these sizes it goes 1.5 cm into the mount; in the pictures it meets the mount's underside, and no gap or broken end is seen.

**`pulley_depth`**, measured with its Switch and its Weight .2 m lower: the rope stays on both wheels for 30 s ([deferred](../deferred-work.md#pulley-lesson-weight-start)). A first run without the Switch lost it, in one plane too, and so said nothing about the lesson.

## E12. Cheeks between the wheel and its rings (2 January 2027)

The coordinator refused the loose look of the rings: a real pulley's cheeks are one piece with its wheel. Two cream discs, radius .41 m and 2.8 cm thick at z = ±.068, now run from the wheel into the rings. They lie 3 mm behind the wheel's faces, so the yellow face, the bar and the marker stay in front of them, and 4 mm outside the rope in the groove. The Pulley is drawn with 10 pieces, before 8.

**Solid.** Each disc has a cylinder of its own size. The balls do not need it: the smallest, the Pool ball of .2 m, rests on the wheel's edge and the ring 2 mm clear of the disc. The corner of a box does reach it.

**Checks.** 15 scene and rope classes with matching compiler logs and the bundle tool's 2: 1,213 passed, 0 failed, 0 skipped. The cylinders change no series: live list 60 of 60, longer list 102 of 102, level Hook 56, 51 and 52 of 60, turned wheel 42 of 60, the same as in E11. Pictures in Chrome, angled and from the side, no faults and nothing in the console: no sky between wheel and ring, and the rope runs between the cheeks.

## E13. The closing repair after the two reviews of 7dd37028 (2 January 2027)

The blind review gave four places where the law breaks. They were measured again in the game's code, with the two ends led there in steps of 2 mm.

| Row | On 7dd37028 | Now |
| :--- | :--- | :--- |
| 1. Both ends pass the axle's height in front of the wheel | the rope gains a whole turn at once, 1.732 to 4.244 m and 1.543 to 4.037 m | no jump |
| 2 and 3. An end inside the circle, in front of the hub | pull up to 12.9 times the tension if laid there, 4.8 if led there | as before, [recorded](../deferred-work.md#rope-end-before-the-hub) |
| 4. The same | 11 cm longer in one step of 2 mm | as before, recorded with them |

**Row 1.** The turning was read from the angle that the ends show in space. In the groove it is now the angle in the rope's own plane, with the full turns from the way round that it had. The new test of `RopeWheelPlaneTests` is red on the old code: two pulls of 2.05 times the tension where the gain begins.

**Random steps,** 1,980,848 of 2 mm. Both ends outside .44 m: the length grows at once 2 times before and 3 times now, by at most 9 mm, and the greatest pull is 2.6 both times. With an end nearer: 140 times before, the worst 2.372 m, 27 over .3 m; now 122 times, the worst .453 m, 2 over .3 m.

**Row 4, its cause and two dropped attempts.** The rope leaves the groove without counting what the end inside the circle takes off the turning. It is then laid on the circle of .44 m, where it does lie on: 1.304 m becomes 1.413 m.

- Comparing the lengths before it goes over: row 4 is unchanged, and the jumps with both ends outside go from 3 to 10, the worst 12 cm.
- Asking first whether the flank would hold it: row 4 is cured, but the worst random step becomes .870 m, and 9 are over .3 m.

**The start in the groove, tried and taken back.** A rope laid more than half round with its ends' plane more than 11.5 degrees off starts over the flank; one led there stays in the groove. Starting it in the groove turned three accepted tests red, so the work stopped for a decision. The coordinator allowed the change if no series got worse. The turned wheel did, 41 against 42, so the start stays as it was ([recorded](../deferred-work.md#rope-laid-over-the-flank)).

**Play.** 52 machines of 30 s with Weights before the hub, beside it, against it from above and below and drawn up to it: none is thrown, and none gains more than .08 J. The exception is one 1 kg Weight jammed between rope and wheel, which is moved 12 cm in one tick and so gains 1.49 J, the same as before the repair ([recorded](../deferred-work.md#weight-moved-at-once-in-a-jam)).

**Series on the final law:** live list 60 of 60, longer list 102 of 102, level Hook 56, 51 and 52 of 60, turned wheel 42 of 60, the same as in E12.

**Tests.** The same 23 classes as in E11 with matching compiler logs: on 77a17530, 1,595 passed and one failed. `WireEnumMirrorTests` refuses `RopeWay` outside the file that declares it, as in E10, so `TurningInPlane` moved to `RopeGeometry.Route.cs`, unchanged. After that 1,596 passed, 0 failed, 0 skipped. The series ran before the move. Maintainability gate after the move: 0 violations.

**Film.** The Pulley's set-up in `tools/e2e/playtest-films.ts` is now a Weight of 4 kg and one of 3 kg, .3 m nearer to the player, on a rope over the wheel. The first run, on a local Release build, failed at the mass: the player looked for it without opening Settings. Corrected, the set-up passed on the live game, which does not have this slice's groove yet: the 4 kg Weight sinks and draws up the other, and the wheel turns until it lands; after that the rope lies across the front of the wheel. On Release builds with this slice's groove, 7a6055c0 and then 3a4db660 (the merge of 74edcf9e, with the blue cheeks of E15), the rope stays in the groove for the whole clip, 6.9 s on 3a4db660.

## E14. The dotted brown lines on the Pulley (2 January 2027)

The film of 7a6055c0 showed broken brown lines where the cheek meets its ring, and short dark dashes at the right edge of the yellow disc. The live wheel has the dashes too.

**Cause.** Not a seam and not two faces at one depth: with every mesh in a flat colour of its own the surfaces are closed and the lines are gone, and they are there without a rope. They are real faces, narrower than a pixel and in shade: the ring's steep inner wall, and the wheel's side wall, which stands 3 mm out of the cheek. In the light the cream is drawn white and the wheel yellow; in shade both are brown. A brown face narrower than a pixel shows as dots.

**First repair, 2a1216a3, replaced by E15.** The materials of the ring and of the wheel gave light of their own, just enough that a shaded face is drawn in the colour of a lit one. No mesh, place or collider changes, so what is seen is still what is solid. The price: the rings no longer show a shaded side. The cheeks keep their shade, and with it the inside of the groove, so the groove still reads as a hollow. The same light on the cheeks too, and a weaker one, were tried: with the first the groove was lost, and with the second the lines stayed.

**Seen** in a small Godot scene with the game's camera and lights: angled, near, with the wheel turned, from the front, from the left and from low. On the front of the wheel the lines and the dashes are gone in all six. Inside the groove a thin dotted edge is left where only a sliver of the shaded cheek shows, in the view from the left.

**Tests.** The seven classes that read the scene (`VisibleSolidColliderTests`, `PalettePlacementTests`, `DeclaredPresentationTests`, `PresentationRouteTests`, `RopeArtworkTests`, `ElementIsolationTests`, `CatalogueIntegrationTests`): 1,772 passed, 2 failed, 0 skipped. The two, in `PresentationRouteTests`, took the wheel's disc as their mesh whose material gives no light. They took the marker on the same wheel then, with every assertion as it was. That class again: 244 passed, 0 failed, 0 skipped.

## E15. Blue cheeks (2 January 2027)

In Chrome the lines of E14 were gone, but the white ring could hardly be told from the lit bench, and from the left not at all. The coordinator asked for another colour: slate blue or brick red.

**Tried** in the same small scene, now with a rope over the wheel, before the sky and before the lit bench, in the six views:

- One colour for cheek and ring: clear of the bench, but dots came back where the two meet, and the red was glaring in the light.
- The ring darker than the cheek, as its edge: both colours read well. The navy ring has a contrast of 5.5 to 7.3 with the bench and 3.2 to 4.2 with the sky, the dark red one 7.1 to 9.3 and 4.1 to 5.4, at four places of the front ring in five views. From the left two of the four gave less, down to 2.2 and 1.3 for navy. Their colours are paler than the ring is anywhere in the picture, so they are read as pixels of its outer edge, mixed with the ground; the outline is clear there to the eye.

**Chosen: slate blue `#334a73` cheeks with navy rings.** Both read as a pulley. The blue belongs to the part, sets the brown rope off better than the red, and does not look like a warning. It needs no light of its own: beside blue the disc's shaded edge does not show as dashes, so the light of E14 is gone from the ring and the disc, and the two tests are as they were before E14. Left over: a few single dark pixels at the lower right of the ring, when near.

**Tests.** The seven classes of E14 on this state: 0 failed, 0 skipped.

**In Chrome,** on the Release build of 3a4db660 in the angled view: disc, cheeks and rings show on the lit bench and before the sky. With the pointer on the rope on top of the wheel, from 8 pixels over its middle to 6 under it, the page marks the rope and says "Rope: Weight to Weight. Click to choose it."; a click there chooses the rope. A click low on the near cheek chooses the Pulley. The page's console stayed empty.
