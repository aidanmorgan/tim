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
