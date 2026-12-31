# Run log: element batch 2

Append-only. Contract: [spec-element-batch-2.md](../spec-element-batch-2.md). Entries are cited by anchor; nobody reads this file in full.

## E1 Measured behaviour

24 December 2026. Figures printed by the committed tests on the production Run.

| Element | Figures |
| --- | --- |
| Generator | Gate opens 1.550 m. A Motor and Generator turning each other, kicked to 9.11 rad/s, run down at efficiencies .8 and .95; from rest they never start. At a 240 W rating the Battery paid 591.5 J and the generator delivered 467.0 J; at 10 W, 79.0 J and 57.5 J |
| Boxing glove | Ball leaves at 2.43 m/s, or 4.31 m/s on a 480 W Battery. Blocked, the glove stops at .2002 m |
| Flipper | Ball leaves at 3.49 m/s for 20.96 J. Blocked, the paddle stops at .375 rad and 0 J more is paid |
| Mouse motor | Fed for 359 or 360 ticks at 6 rad/s, 1.349 J unloaded. A 20 J mouse paid exactly 20 J. Under a 3 m/s threshold a .4 m drop does nothing and a .522 m drop runs it |
| Trap door | Opens .894 rad at 1 kg and .992 rad at 6 kg, and is shut within 1 s. Clearance over the plate below: .280 m |
| Reload shuttle | 4.94 J for two Balls. A supply cut holds the pocket at .407 m. A blocked outlet leaves the first ball at rest on the pad and the pocket home for 8 s. A Counter target of 2 feeds 2, of 3 feeds 3 |

## E2 Adversarial probes

24 December 2026. Run from scratch test files that were deleted afterwards and never committed.

**Generator**, loaded by a Motor winding a Wound spring, efficiency .95. Each pair is Battery energy in, generator energy out.

| Crank | In | Out |
| --- | --- | --- |
| .1 N·m | 0 J (never turns) | 0 J |
| .5 rad/s, 1 N·m | 5.99 J | 4.93 J |
| 6 rad/s, .5 N·m | 2.99 J | 2.14 J |
| 2 rad/s | 26.58 J | 22.39 J |
| 20 rad/s, 1 N·m | 59.50 J | 47.77 J |
| 20 rad/s, 100 N·m | 86.84 J | 48.58 J |

The supply switched at most once. Two generators in a chain gave 25.75 J, then 15.00 J, then 13.20 J, and both shafts stood still 12 s after the cut. The Signal lamp takes a signal, not a supply, so no lamp could load the generator; the Powered gate and Motor stand in for it.

**Boxing glove.** Turned 0, 90 and 180° it returns home. Straight down it reaches .8 m but hangs .164 m out afterwards. Up at 2 m/s and 1.2 m reach it gets to .587 m. At 8 m/s and .3 m reach it gets to 3.54 m/s. Supply lost in mid-punch: it springs home and stays there when the supply returns. A ball trapped against a wall blocks it at .116 m for 4.88 J, then it goes home.

**Flipper.** Turned 90, −90 and 180° it reaches .873 rad. A command flickering at 10 Hz stays bounded (78 J in 8 s). A 6 kg ball on the paddle is not lifted (.008 rad, .23 J). A ball rolled under the raised paddle stops its return at .414 rad, at rest, with no more energy paid.

**Mouse motor.** .5 s at 12 rad/s ran 59 ticks. 12 s at 10 W and 20 J ran 1439 ticks with 11.28 J left. Speed 0 gives no motion and costs nothing. Three knocks together give one run. Turned about Y it works; on its side nothing happens. Dragging a held 8 kg Weight left 398.28 J of 400 J.

**Trap door.** Upside down it hangs open 1.400 rad at rest. Every other turn, and ±20°, stays shut at 0 rad/s with 1 and 12 kg. Two 1 kg balls together cross. A stream of three 6 kg balls opens it 1.217 rad at most. A 6 kg ball on the front weight moves nothing. 6 kg dropped 6 m onto the free edge gives 1.400 rad and 8.04 rad/s with no fault. A Bowling ball on a shelf under the plate stops the door at .219 rad, and all come to rest.

**Reload shuttle.** Turned 90, 180 and 270° about Y it feeds at 1.80 s and 4.52 s. Tilted −10° it works; tilted +10° the balls stay on the uphill pad and the interlock holds. On its side or upside down nothing moves and 0 J is paid. A .1 kg ball and a .25 m radius ball feed. Supply and command flickering at 4 Hz lost no ball. With walls of .79 m a Bowling ball, and a second ball of 4 kg or more, jammed it. With walls of .58 m, 1 and 4 kg feed at 10 N; 6 kg stalls at 10 N and feeds at 20 and 40 N. The Bowling ball was not retried after that change.

**Far corners.** At (18, 1, 8) and (−18, 14, −8), turned 90°, all six run and Reset exactly.

## E3 Changes the tests forced

24 December 2026.
- Generator: package renamed from `generator` to `dynamo` after ISOLATION001. The loop tests stop at 15 s.
- Boxing glove: effort 40 to 80 N.
- Mouse motor: the contact node fired once per Run, so the knock became an `EveryStrike` integrity observer.
- Trap door: weights moved to arms outside the rails.
- Reload shuttle: frame friction .08 and rolling .035, and a .6 s pad release hold, after a ball rocked on the frictionless chute; walls lowered to .58 m.
- Five declarations: `Coverage.Tests` failed 2 of 135 after the EL-217 commit, because the declarations passed `Id` and `ScenePath` by position. Fixed in `dfb1ade0`; 135 of 135 then passed.

## E4 Verification

24 December 2026.

| Check | Result |
| --- | --- |
| Static guards (`HalfPrecisionGuardTests`, `CSharpStaticGateTests`, `WireEnumMirrorTests`) with this worktree's compiler logs | 256/0/0, on the working text of `dfb1ade0` before five spaces were restored |
| Commit hook on `dfb1ade0` | exit 0, 154/0/0 |
| Builds on `dfb1ade0` | 5 builds, 0 warnings |
| Affected and guard classes on `dfb1ade0`, `--no-build` | `CuriousContraptions.tests` 512/0/0; `Coverage.Tests` 79/0/0; HEAD and clean tree the same before and after |
| `git diff --check origin/main...HEAD` | exit 0 |
| Full local round | **Not run.** Started on `dfb1ade0` and stopped during its tests, at the coordinator's instruction, to free the machine for a live hotfix. It produced no test totals |
| Maintainability, registration filter and TypeScript check | Not run; they belong to the full round |

## E5 Slips

24 December 2026.
- Coverage was run only after the last element commit, so five element commits fail it on their own.
- Some written text differed slightly from the text the write gate had checked: the first Boxing glove declaration and tests, parts of `FlipperTests`, small edits to the EL-237 and EL-222 specs, scratch probes, and five missing spaces restored before `dfb1ade0`.
- The Flipper's icon import file was not checked separately. A few edits were sent together with their check, before its answer was read; the answer was always to allow.
- The first Flipper commit was refused for an untracked scratch file. One EL-238 commit job was stopped and restarted to add its spec.

## E6 On the new main

31 December 2026. Merged main at `9fb885f3` (`4af3636d`), then at `634e90b7` (`71045a1e`). The strike figures are in the contract.

**Changes.** The Boxing glove, Flipper and Mouse motor were reshaped after the real things, with matching mass and inertia. The Reload shuttle's walls went from .58 to .48 m so that Bowling balls feed one by one, and its sockets were moved twice: half a metre apart the page still pushed three marks off their sockets, and a metre apart it does not.

**Limits measured.**

| Part | Result |
| --- | --- |
| Boxing glove | Hangs 0.000 m out in every direction, pointing down included (.16 m before) |
| Flipper | At rest 0° upright and at −90°, 1.2° at 90°, 10.1° upside down |
| Trap door | Shut at 0° and 90°; open 80.2° upside down, as its description says |
| Reload shuttle | Bowling balls: one at 1.82 s; two at 1.86 and 4.68 s; three at 1.95, 4.77 and 7.63 s. It needs to stand upright, as its description says |
| Mouse motor | 6.000 rad/s for 360 ticks, 2.169 J |

**Played on a local web build, headless Chrome, mouse only.** No console problem in any session. The five other parts were played on the build of `9f6a5263`, the shuttle and the machine of six on `cf3adaf2`; between the two only the shuttle's sockets and lamps moved.

| Machine | Seen |
| --- | --- |
| Boxing glove | A ball hits the switch, the glove punches, the Basketball flies off, the glove returns |
| Flipper | The Basketball is thrown up. Both wires first went to Power in, because the page spreads two close marks; the name shows on hover |
| Mouse motor | A Bowling ball on the roof starts it; the belt carries the Ball off |
| Generator | Battery, motor, belt, Generator; the Powered gate opens |
| Trap door | The Basketball crosses; the Bowling ball tips the door and drops through |
| Reload shuttle | Two Balls fed, one per stroke; every mark on its own socket |
| All six | The full chain, the glove and Flipper striking at about 5 s |

**Checks**, on the code of `cf3adaf2`.

| Check | Result |
| --- | --- |
| Gate builds with compiler logs, solution build | 0 warnings, 0 errors |
| Own, affected, guard and registration classes | 2,637 passed of 2,638. The float guard failed on the word "Half" that opened a comment in `CompoundInertiaTests`. After rewording it, that guard's class and `CompoundInertiaTests` passed 34 of 34; a comment cannot affect the other results |
| `Coverage.Tests`, whole project | 140/0/0 |
| Maintainability and coupling | 0 violations, canaries reported. Lowest index in the six packages: 67 |
| Lint | Passed |
| Web build and pack check | Passed |

**Not measured:** the coming cognitive-complexity rule (S3776), which this tree does not have. The packages add no loop and almost no branch.

## E7 Repair of the first review

31 December 2026. One repair of both reviews, on `e2d0c678`. `origin/main` had not moved from `634e90b7`.

| Commit | Repair |
| --- | --- |
| `239b73ac` | The Mouse motor's lamp follows its drive, so it is dark over a still wheel; the empty-stamina test asserts it. The trigger is tested just outside its range |
| `8a1a1cea` | Boxing glove: "Time held out" names the setting; the description says that a faster punch needs a stronger Battery, with a test; the joint's authored values are tested |
| `8508e43b` | Flipper: the same sentence and test; the throw floors are .75 m, about midway between a carried ball (.65) and the measured throws (.84 and .86) |
| `97dfebb9` | Trap door: the description names the entry; a light and a heavy ball are tested from the wrong end; the second ball is shown to meet the door while it opens and while it swings back |
| `66fca41d` | Reload shuttle: walls and shutter .43 m high, the collar brought down to them on three sides, new mass and inertia, Force 40 to 120 N with 60 as default, the ball sizes in the description, tests of leaning queues |

**The Bowling ball stays outside the shuttle's range.** The review asked for queues of Bowling balls that never jam. Three shapes and forces up to 160 N did not achieve it: a ball .56 m across wedges between the rear wall's top and the collar's outlet side. The work stopped there and the shuttle keeps the owner's range, .62 to .78 m, which its description names.

| Queue of three, 12 leans each | Clean |
| --- | --- |
| Bowling balls, 1 m/s | 1 at 20 N, 3 at 40 N, 8 at 80 N, 11 at 100, 120 and 160 N |
| Cannonballs, 1 m/s | 8 at 20 N, 12 from 40 N |
| Balls in the range, .1 to 6 kg, at the lowest, default and highest settings | 504 of 504, one ball at a time, the slowest in 7.8 s |

**Slips.** The first Trap door heights for the second ball never met the turning door (2 failures of 348). The heights were measured again and the class passed.

**Played on a local web build of `66fca41d`, headless Chrome, mouse only.** No console problem.

| Machine | Seen |
| --- | --- |
| Shuttle, two leaning Cannonballs | Both fed, one per stroke |
| Shuttle, two leaning Bowling balls | Both fed, one per stroke. This lean is a kind one; see the table above |
| Settings panels | Glove: Reach, Punch speed, Time held out. Shuttle: Speed, Force (40 to 120 N, at 60), Lightest ball |
| All six, now with a Cannonball in the shuttle | The full chain, the glove and Flipper striking at about 4.5 s |

**Checks**, on the code of `66fca41d`, run before its parts were committed.

| Check | Result |
| --- | --- |
| Gate builds with compiler logs, solution build | 0 warnings, 0 errors |
| Own, affected, guard and registration classes | 2,652/0/0 |
| `Coverage.Tests`, whole project | 140/0/0 |
| Maintainability and coupling | 0 violations, canaries reported |
| Lint, `git diff --check` | Passed |
| Web build and pack check | Passed |
| The five commit hooks | 180/0/0 each |

S3776 is still not measured.

## E8 Second repair of the Reload shuttle

31 December 2026, on `67d28c0a`, commit `cbf357c5`. The blind review found that a ball falling straight down the open hole cleared "a ball aboard" for the ball in the pocket, which was then never fed. `origin/main` was still `634e90b7`.

**Repair.** The deck now weighs what lies on it, as the outlet pad does. A ball is aboard while it lies on the deck, or while the memory that it sets there has not been cleared by a ball through the hole. Declaration data only.

**Tried first.**

| Attempt | Result |
| --- | --- |
| Passages that travel with the pocket | Refused at compile: `WorkshopCompiledScene.ValidateActivationReferences` admits a passage only on a part's root body, though the [sensor design](../../../docs/design/sensors-controllers-and-events.md) allows any body. Lifting that is engine work, so it was left |
| The deck's weight alone, without a memory | One wedge: a Cannonball at 1 m/s and 60 N, with the supply cut for 3 s at .9 m of travel. The pocket reversed and jammed the tipped ball. Hence the memory, and row A4b |

**Probes** on the repaired part, removed afterwards.

| Case | Runs | Result |
| --- | --- | --- |
| Loosely dropped queues of three, 32 at each of the review's three settings and one more | 128 | The pocket never stopped. In 5 runs the third ball came to rest on top of the collar's rim, with the pocket empty at home |
| Supply or Send cut for 3 s at six points from .7 to 1.18 m, and no cut; three settings, three balls | 117 | Both balls fed in all |
| A stray down the hole while a queue of two waits; three settings, three balls | 9 | Both balls fed in all, and the pocket at home afterwards |
| One ball dropped from 1 to 6 m with bounce .3 to .9 | 15 | Fed in all, and the pocket at home afterwards |

**Remaining case, not tried.** A stray clears the memory while the ball waits, and the supply is then cut for longer than .8 s just as that ball tips over the edge. A heavy ball can then wedge as above, until Reset.

**Played on a local web build of this code, headless Chrome, mouse only.** A Cannonball over the collar and a Ball over the hole, all three inputs on: the Ball fell through and rolled off, then the pocket fed the Cannonball and went home. No console problem.

| Check | Result |
| --- | --- |
| Gate builds with compiler logs, solution build | 0 warnings, 0 errors |
| Own, affected, guard and registration classes | 2,656/0/0 |
| `Coverage.Tests`, whole project | 140/0/0 |
| Maintainability and coupling | 0 violations, canaries reported |
| Lint, `git diff --check` | Passed |
| Web build and pack check | Passed |
| The commit hook | 180/0/0 |

## E9 Closing repair of the Reload shuttle

31 December 2026, on `5202b1b3`, commit `db6c94a5`. The blind review found that three heavy balls that settle before Send comes on could stop the pocket for good at the default Force. `origin/main` was still `634e90b7`.

**Repair.** Force runs from 160 to 240 N and starts at 180 N; it was 40 to 120 N, starting at 60 N. The description now says that the shuttle wants a Battery of its own, and how many balls the collar holds. Declaration data only.

**Settled queues.** Send off for 4 s, then on, with the ordinary Battery; 32 starts for each ball, queue and speed. The balls were Cannonballs, .62 m of 6 kg and .78 m of 6 kg. Runs in which the pocket stopped for good:

| Force | Queues, speeds | Runs | Stopped |
| --- | --- | --- | --- |
| 40 N | 3; 1 m/s | 96 | 11: Cannonball 7, .62 m 4 |
| 60 N | 3; 1 m/s | 96 | 10: Cannonball 6, .62 m 4 |
| 80 N | 2 to 5; .5, 1 and 2 m/s | 1,152 | 53: Cannonball 18, .62 m 35; two of them with .62 m queues of three at .5 and 1 m/s |
| 100 N | 3 to 5, without .78 m; .5, 1 and 2 m/s | 576 | 5, all at 2 m/s |
| 120, 160, 180 and 240 N | 2 to 5; .5, 1 and 2 m/s | 1,152 each | 0 |

120 N held in 576 further starts of three. The lowest setting is 160 N, a third above that.

**The other side, at the new forces.**

| Case | Result |
| --- | --- |
| Settled queues | No ball thrown over the collar, and never two in a stroke. At most 82 J for three balls |
| Loose queues of three, Send on from the start | None stopped; 60 N stopped once. Balls spilling as they fall, and an odd two in a stroke, are as common at 60 N as at 240 N |
| Supply cut for 3 s at eleven points of travel; three balls, three speeds; 120, 160 and 240 N | 297 runs, none stopped |
| Generator turned by a Motor, two Cannonballs | Both fed in 5.1 s at 180 N, 5.2 s at 60 N |
| Generator turned by a Mouse motor | The first ball fed at 2.25 s; the mouse runs down before a second |
| Battery shared with a Powered gate, 180 N | The gate opens .52 m, against 1.55 m alone |

**Remaining case.** At any Force, a ball that never got into the collar can rest on its rim with the pocket empty at home: 3 of 32 for three balls of .62 m, 2 of 32 for four Cannonballs, 8 of 32 for five. The description says so.

**Played on a local web build of this code, headless Chrome, mouse and keyboard only.** Three Cannonballs settled in the collar with the Send Battery off. "Enable supply" was then pressed: all three were fed one at a time in about 9 s, and the pocket went home. No console problem.

| Check | Result |
| --- | --- |
| Gate builds with compiler logs, solution build | 0 warnings, 0 errors |
| Own, affected, guard and registration classes | 2,659/0/0 |
| `Coverage.Tests`, whole project | 140/0/0 |
| Maintainability and coupling | 0 violations, canaries reported |
| Lint, `git diff --check` | Passed |
| Web build and pack check | Passed |
| The commit hook | 180/0/0 |

## E10 Three catalogue-wide tests after publication

On main at `91c5f330` three classes that walk the whole catalogue failed because of this batch. The registration filter in `docs/delivery-workflow.md` did not select them, so E9's 2,659 tests did not include them. The filter now names every such class.

| Class | Cause | Repair |
| --- | --- | --- |
| `EventRingProducerTests` | The Generator and the Mouse motor produce `ElectricalPowered` from their supply source but did not declare it. A player noticed nothing: the engine sends the event from the compiled source, and only the bundle check and tests read the declared list | Both declare it |
| `PutDownTests` | The Reload shuttle's collar end walls were 0.1 m thick, one step of the put-down search, with their faces on its steps. Every ray met an edge and missed the top | The collar's outer faces are 2 cm further out, art and collider alike. The opening is unchanged, and so is the shared search |
| `SourceStoreInstanceTests` | Its last line held that only the Battery has a supply source, which was true only of the parts of that time | It holds that a synthetic store and a synthetic shaft-fed source each compile their own keys and values, and that every part compiles as many sources as it declares |

The settled-queue grid of E9 was repeated on the new shape: Cannonball, and .62 m and .78 m balls of 6 kg; two to five balls; .5, 1 and 2 m/s; 160, 180 and 240 N; 32 starts each. No stroke jammed and none fed two balls. Queues of two to four are as in E9. With five Cannonballs, one run of 32 at .5 m/s and two at 1 and 2 m/s had a ball roll off the outside, where E9 had none, and 8 or 9 rested on the rim, where E9 had 8. The part's description already says that extra balls may roll off or stop on its rim.

The whole `CuriousContraptions.tests` project ran once with the first two repairs: 11,375 passed, 3 failed, 0 skipped. One was `SourceStoreInstanceTests`, above. The other two were static-gate cases that found no compile in the logs of the two tool scripts, which that run had built without `--no-incremental`. The new shape was not looked at in Chrome.

## E11 Terminal receipt of the repair in E10 (31 December 2026, playtest lane)

- **Approved and published:** SnapshotApproval on commit `b44e07742e029e7fb603ebf19b642e2d7ac7f0d5` (reported by the coordinator), Pages run 52891637135 success, build mark 639342841931006403 on every page load of the playtest.
- **Live playtest: PASS**, 31 December 2026, in Chrome through Playwright with a player's controls only, in the angled view. No crash and no page or console error. Every whole Run ended by itself at about 30 s, and Back to building restored the bench.

| Played | Result | Seen on the live page |
| --- | --- | --- |
| Reload shuttle put on an occupied place | PASS | On a Wall, a Battery and another Reload shuttle it goes to a free place right beside. That this is the nearest one was judged by eye |
| A Domino and a Basketball put on the collar | PASS | Each stands on all four rims |
| The collar from near | PASS | Closed, without gaps or flicker. From the far side the white part hardly stands out from the bench, as noted for the batch |
| Balls through the shuttle | PASS | Three settled Cannonballs are fed one at a time; two Basketballs too, also after Save, reload and Load at 240 N and 2 m/s |
| Generator | PASS | Opens the gate, not without its belt, and again after Load |
| Mouse motor | PASS | A knock drives the belt; with a high trigger speed or no stamina it stays still; it works again after Load |

## E12 Terminal receipt of the batch (31 December 2026, playtest lane)

- **Published before the repair in E10:** commit `91c5f33067260cb054fb7c1f5d4be3ad2c604c87`, Pages run 52862512077 success, build mark 639342716814340648. SnapshotApproval: not recorded.
- **Live playtest: PASS**, 31 December 2026. What was played is in [the contract's receipt](../spec-element-batch-2.md#terminal-receipt--31-december-2026).
