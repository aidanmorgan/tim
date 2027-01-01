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

Likely cause, read from `RopeGeometry.Laid` and not tried: where the straight line between Hook and Weight clears the top of the wheel, the rope is laid the far way, under it. [Recorded](../deferred-work.md#rope-under-from-a-higher-hook) for a decision.
