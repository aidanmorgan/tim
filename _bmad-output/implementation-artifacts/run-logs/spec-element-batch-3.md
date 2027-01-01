# Run log: element batch 3

Append-only. Contract: [spec-element-batch-3.md](../spec-element-batch-3.md). Entries are cited by anchor; nobody reads this file in full.

## E1 Measured behaviour

Native runs of the production engine, from `91c5f330`.

- **Ball diverter.** Every ball leaves by the open lane at 1.9 to 2.0 m/s, and at up to 3.2 m/s from a fast ramp. In the middle a Basketball stops and an off-centre Pool ball passes on its own side. At 0.25 m either way a Basketball and the 0.78 m ball stop; smaller ones pass.
- **Powered diverter.** The smallest and largest balls are routed. A swing takes 1.35 s. A ball's centre never comes closer to the blade's middle than its radius plus 0.03 m. With both lanes asked for, or no power, the blade stays where it is.
- **Alternating diverter.** The first ball takes the gold lane. Balls 0.7 and 1.1 m behind the first share its lane; one 1.6 m behind takes the other. It needs 1.5 to 2 s between balls.
- **Pool cue.** A Pool ball leaves at 1.04, 2.78 and 3.69 m/s for Strike speed 1, 3 and 4. A shot at the default costs 4.49 J. A Cannonball leaves at 1.00 m/s at the weakest setting and 1.46 m/s at the strongest (16.71 J). A ball 0.35 m to one side is missed; one 0.15 m to one side is struck away at an angle.
- **Wheel.** It rolls true on a 10° slope. From 1.64 m/s on the level it stops after 7.1 m. A rolling Basketball sets it going at 1.44 m/s, and a Wall stops it. One that leans rights itself.
- **Spiral tube.** A ball entering at about 0.9 m/s takes 6.12 s (Pool ball), 6.03 s (Cannonball), 6.32 s (Bowling ball) or 6.24 s (Basketball); the largest that fits, 1.2 m across, takes 4.90 s. At 2.79 m/s it takes 5.29 s. The same drop in the open takes 0.81 s. Balls leave at 3.6 to 4.4 m/s. A ball 1.4 m across stays outside.
- **Screw slide.** In 2 s at 6 rad/s the block moves 0.299 m at 0.025 m per radian and 0.599 m at the default 0.05. At 0.2 it moves 0.588 m in 0.5 s. Stood on end it lifts by 0.957 m and sinks when the motor is cut. Hung upside down it falls 0.539 m in 0.75 s.

## E2 Adversarial probes

Scratch probes, run on the same engine and then deleted.

- **Dammed lane.** Four Cannonballs at rest against the powered diverter's blade stop it at 7.3°. None is passed through, and it finishes the swing when the gate opens.
- **Command as a ball arrives.** A Basketball met by the blade a quarter of a second after the command rolled back out of the inlet. Commanded at five other moments it left by a lane within 3.4 s.
- **Settled queues, powered diverter.** Eight queues of two to four balls (same and mixed sizes), each from two starting lines, settled against a blade cut at five angles: 80 runs. This found a defect. With a swing of 26° each way the parked blade's end stood 4 cm inside the inlet wall's line, and a Pool ball beside a Cannonball stayed in that corner for good (2 of the first 50 runs). The swing is now 28.5° each way, which puts the end behind that line. After the repair one run of 80 stuck: two Cannonballs side by side across the inlet's mouth, 0.96 m wide, coming from a wider Ramp. That is recorded as a limit.
- **Pairs.** All 36 ordered pairs of six ball sizes, from either side, let go touching in the inlet: 72 runs each for the powered and alternating diverters and for the fixed one at both ends of its setting. None stuck.
- **Supply cuts, alternating diverter.** The same eight queues with the power cut for 2 s at three moments: every ball left.
- **Supply cuts, cue.** Cut at 0.1, 0.3 and 0.5 m of its stroke at speeds 1, 3 and 4 against a Pool ball and a Cannonball, it held its place and finished the stroke when supplied again. On a Battery set to 10 W, the lowest, it still pushes a Cannonball through in 1.4 to 3.9 s.
- **Settled queues, Spiral tube.** Three touching balls on a 12° Ramp before the upper mouth, every order of five ball sizes: 125 runs, 375 balls. All went down inside the coil, and none stuck.
- **Screw slide.** Stood on end, an ordinary Motor at 6 and 20 rad/s lifted the block to the top or within 0.1 m of it in 6 s at each of four settings.
- **Event kinds.** Compiled and declared kinds agree for all seven parts: Passage and MemoryChanged for the alternating diverter, none for the others.

## E3 Changes the tests forced

- **Names.** Three ids were changed because the solver's sources contain the earlier words: `ball_diverter`, `spiral_pipe` and `screw_slide`. `wheel` became `passive_wheel`: a second web build was refused, because the first one's `dotnet.native.js` contains the browser's "wheel" event. After main `27a56ab2` was merged, the bundle build refused `RopeGeometry.OnWheel` because of the package name `Wheel`, so the package became `PassiveWheel`.
- **Spiral tube.** `PutDownTests` found no place for it beside a Wall, a 90° bend, a Funnel or another Spiral tube: it was 4.6 m wide, and the game looks at most 2.5 m aside. The coil's centreline went from 1.6 to 1.1 m, so it is 3.6 m wide, and its way down became about two seconds shorter. It is drawn with 32 chords to each bend and 64 sides, so that the drawn wall lies within 5 mm of the solid one.
- **`CompoundInertiaTests`.** Its sampling step went from 5 to 2.5 mm: at 5 mm a round section counted 1.4% short, which moved the middle of the 1.6 m cue 4 mm. The four parts take 1 to 6 s each.
- **`VisibleSolidColliderTests`.** Chords are grouped by their parent node, so that a part may have several bends.
- **`Machine`.** New `Slope`, `OnSlope` and `Phase` helpers, and an optional turn for `AssertSlider`.
- **Diverter blade.** See the settled queues in E2.

And what the page check forced:

- **Colours.** The bench is drawn nearly white, and cream trays, the Screw slide's cream bed and the cue's cream housing vanished on it. The trays and the bed are slate now, the housing coral.
- **The cue's sockets.** With the sockets 0.75 m apart, a press on the cue's middle joined Strike without asking, because the page takes any press within 24 units of a mark. The base is 2.1 m long now, the sockets stand 0.95 m apart, and Strike is the one at the tip.
- **"Slide rate".** The Screw slide's setting was called "Slide per turn", but its value is per radian, so the name promised 6.3 times less than the block moves.
- **Feeding the Spiral tube.** The description now says to end a ramp a little above the lower rim, because a slow ball cannot climb over it.

And what the first run of the whole project forced (E4):

- **The tube's lowest chords.** The game measured the tube 0.13 m into the bench, because it takes a box around each mesh's turned box ([deferred work](../deferred-work.md#artwork-bounds-too-large)). The seven lowest chords are rolled about their own axis by four of their 64 sides. Only the art changed: from four sides the pictures look the same, and a Basketball, a Cannonball and a Pool ball take the same way through at all 111 sampled points.
- **`TubeMouthSnapTests`.** `spiral_pipe` joined its list of parts with mouths.

## E4 Verification

31 December 2026, on `cf2721e7` (which holds main `41eac175`) with the changes of this commit. After the runs only this run log and `deferred-work.md` changed; no test's result depends on either. Logs are in the lane's git-ignored `.tools/eb3/`.

| Check | Result | Log |
| --- | --- | --- |
| Gate builds with compiler logs; Debug build | 0 warnings, 0 errors | `gate.log`, `toollogs.log`, `build.log` |
| `VerifyPolicy.cs --maintainability` | violations 0, PASS | `maintain.log` |
| `npm ci --ignore-scripts`, `npm run lint:check` | passed; 33 TypeScript files, 0 under the limit | `lint.log` |
| Registration check, four tool projects | 28, 92, 264 and 96 passed, 0 skipped | `reg.log` |
| Whole `CuriousContraptions.tests` | 11,611 of 11,611 passed, 0 skipped | `whole2.log` |
| `tools/Coverage.Tests` | 140 of 140 passed, 0 skipped | `coverage.log` |

- **First whole run:** 11,605 of 11,611 passed (`whole.log`). Five palette placement cases failed on the Spiral tube's measured depth and one on the list of parts with mouths; see E3.
- **Registration check:** its game project first failed 2 of 2,056, both in `CSharpStaticGateTests`. The lane's script had built the two file-based tools incrementally, so their logs held no compile. With `--no-incremental`, as the delivery workflow says, the class passed 133 of 133, and the whole run includes it.
- **Session environment check:** PASS.

## E5 Page check

A local web build of this tree in headless Chrome, with mouse and keyboard only, in the 3D view. No page fault and no console error in any recipe. Every picture was looked at.

**Each part.** Found in the list, placed, set, connected, run and reset; portraits from four sides. The two powered diverters send balls by the lane asked for and in turn; the fixed one by its open lane; the Spiral tube lets a ball out at its lower mouth; the cue strikes a ball away and the Wheel rolls off; the Screw slide pushes a ball along its bed, and on end lifts it.

**The machine of seven.** Positions in metres (x, height, z); "bench" is standing on it.

- Falling side: Spiral tube (−5.2, 2.3, −2.1); a 1.4 m Ramp at 10° whose upper face ends at (−5.32, 3.37, −1.075); a Basketball on it 1 m before its end; Ball diverter (−3.65, −0.2, −1.05); Impact switch (−1.6, bench, −0.5); strike Battery (−2.4, bench, −3.6); Pool cue (0.3, bench, −3); Pool ball (1.6, bench, −3); Wheel (2.6, bench, −3).
- Driven side: Battery (−6.6, bench, 0.4); Motor (−6.4, bench, 2.4); Screw slide (−4.8, 0.58, 2.4) with a Basketball at (−4.6, 1.08, 2.4); Powered diverter (−1.95, 0.35, 2.4); Alternating diverter (1.25, −0.2, 1.85) with a Basketball waiting at (0, 0.4, 1.85); choice Battery (2, bench, 3.6).
- Joins: strike Battery to the switch's Power in and the cue's Power in; the switch's Power out to Strike; Battery to Motor; Belt from Motor to Screw slide; choice Battery to the Powered diverter's Power in and Blue lane and to the Alternating diverter's Power in.

The ball leaves the tube, passes the Ball diverter and lands on the switch at about 10 s; the cue strikes the Pool ball into the Wheel, which rolls on ahead of it. The Screw slide pushes its ball through the Powered diverter's blue lane to the Alternating diverter, where it takes the other lane from the ball before it. After Run, Back to building differs from the picture before by 0.00 %. Saved, loaded and run again, the machine does the same.

**Slips of the page script, not of the parts.** A drag on the Ramp's ring took a ring of the wrong axis, because the rings overlapped in front of the tube, and its ball stayed at the mouth. Turned in the open and moved in with the arrows, the Ramp fed the tube, as it did in 11 of 11 native placements.

## E6 Review repairs

Both reviewers passed all seven parts and dropped none. Their findings, repaired on top of the merge at `71bd2430`:

| Finding | Repair |
|---|---|
| F1 The Screw slide's thread ran against the block | Plates mirrored. `TheThreadTravelsWithTheBlock` failed before the change and passes after it, for both ways of turning |
| F2 A ball can be knocked back by the Alternating diverter's blade | Measured (below), in the description and EL-164 |
| F3 The wheel's spin while the block sinks was not checked | Direction, and block speed over wheel spin within 10 % of the slide |
| F4 The two powered diverters looked alike | A solid coral drum with a gold and blue lid, on the part and in its icon |
| F5 The follower's lane was not checked | 0.7 m gold, 1.6 m blue, 1.1 m either |
| F6 No size limit was told | 0.80, 0.80 and 0.85 m, "one behind another"; the tests use these sizes |
| F7 The lamp stays blue while the blade pushes on a ball | In both descriptions; the general case is [an engine item](../deferred-work.md#drive-blocked-through-a-joined-body) |
| F8 Nothing joined the Screw slide's axle to its screw | A solid gear housing, part of the static bed |
| F9, F10 Ends of the Ball diverter's setting; the cue's reach | In the descriptions |
| F11 A missing space; a slower inertia test | Space added. Only the cue is sampled at 2.5 mm: the class takes 2 s instead of 28 s |

**Close followers at the Alternating diverter, 5° Ramp.** A Basketball 0.7 m behind the first shares its lane; from 0.9 m it takes the other, but up to 1.6 m the blade first knocks it back, at 0.9 m to 0.2 m from the inlet's open end, and it leaves 2.1 to 2.9 s after the first. A Cannonball and a Pool ball share up to 1.3 m. At 12° balls share the lane up to 2.0 m and more.

**Sizes, at 0.35 and 6 kg.** The powered diverters pass 0.82 m and stop 0.86 m; the Ball diverter passes 0.88 m and stops 0.90 m. A stopped ball lies still. Two Cannonballs, Basketballs or Bowling balls side by side stay at the mouth of either inlet; two Pool balls pass.

**Probes.** Three diverters and the cue stood on end, in four turns with three kinds of ball; balls too large for a diverter; one Battery for a diverter, the cue and a Motor; power cut at 0.15, 0.3 and 0.5 m of the cue's stroke. Nothing was flung, stuck inside a solid or stopped the Run. The cue holds within 2 cm of where the power went and finishes when it is back. No probe became a test.

**Descriptions in the panel.** After the merge of `1f0ca479` the panel shows them whole. `TheWordsLeaveTheControlsInSight` found the Powered diverter's one line too long. It, the Alternating diverter's and the Spiral tube's were shortened; all seven now fit.

**Page check** of the repaired parts, as in E5: both powered diverters side by side from four sides, portraits of all seven, the Alternating diverter with and without power, the Screw slide pushing, against a Wall and on end, and 24 pictures in 0.8 s of the turning thread. No page fault, no console error. The crests travel with the block. The page script pressed the words "Turn its wheel" instead of the Turn button at first; that was the script.

**Proof** on `8aa5a683`, which holds the merges of `1f0ca479` and `e018a413`: the classes of the seven parts, the shared and catalogue classes, source-scan and static gates, and the whole registration list, run with `tools/TestRound`. 3,136 passed, 0 failed, 0 skipped, 0 not run (2,656 + 92 + 264 + 28 + 96). Gate builds, lint, maintainability and whitespace are clean. Only this record changed afterwards.

## E7 Terminal receipt of the batch (1 January 2027, playtest lane)

- **Published:** commit `021f595ed033aa0876cb5d8025cf85e28f61f32b`, Pages run 52971574000 success, build mark 639343212239943981.
- **Live playtest: PASS**, 1 January 2027. What was played, and one finding on the Ball diverter for batch 5, is in [the contract's receipt](../spec-element-batch-3.md#terminal-receipt--1-january-2027).

## Close note

- **Recurring finding classes:** a part's id that is a word in the solver's sources or in a built bundle (E3); balls that settle in a corner which falling balls never find (E2); catalogue-walking tests found only by the whole project (E4).
- **Unresolved, not repaired here:** [drawn size measured too large for askew meshes](../deferred-work.md#artwork-bounds-too-large); [three observations on the build page](../deferred-work.md#build-page-observations-batch-3). The parts' own limits are in section 2 of their specs.
- **Capability found missing late:** none.
- **Not taken:** EL-055, EL-065, EL-069, EL-070, EL-073, EL-074 and EL-102 were set aside after reading. Whether they need engine work is unknown, not cleared ([contract](../spec-element-batch-3.md)).
