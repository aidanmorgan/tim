# Run log: element batch 1

Append-only. Contract: [spec-element-batch-1.md](../spec-element-batch-1.md). Entries are cited by anchor; nobody reads this file in full.

The probes in E1 to E5 ran on 24 December 2026 on the real compiled solver, before the element commits. They are observations, not acceptance: the committed tests carry the acceptance. The probe source was scratch and is not in the tree. "Leaves" and "holds" describe the ball at the end of the probe.

## E1 Balls

| Quantity | Soccer | Pool | Cannonball | Basketball | Bowling |
| --- | --- | --- | --- | --- | --- |
| Rebound after a 3 m drop, fraction of the height | 0.404 | 0.770 | 0.006 | 0.290 | 0.019 |
| Time to rest from 3 m/s on the bench | 11.9 s | 27.9 s | 16.7 s | 10.5 s | 11.9 s |
| Distance in that time | 16.9 m | 36.4 m | 23.1 m | 15.0 m | 16.9 m |
| Speed off a 10° Ramp, then 4 s later (m/s) | 2.39, 0.68 | 2.09, 1.34 | 2.37, 1.01 | 2.43, 0.51 | 2.22, 0.68 |
| Toy cannon, 114 J: speed and work charged | 11.94 m/s, 64.9 J | never seats | 1.50 m/s, 14.9 J | 9.42 m/s, 90.1 J | never seats |
| Default Bumper, speed leaving (m/s) | 7.9 | 7.9 | 1.74 | 7.9 | 2.78 |

- Every ball slept about 0.5 s after coming to rest. The Tennis ball never seats in the cannon either.
- Head-on, struck and striker speeds as fractions of the incoming speed: Pool 0.85 to 0.87 and 0.095, Soccer 0.65 to 0.67 and 0.29, Basketball 0.60 and 0.35. No hit gained energy.
- A rack of 15 Pool balls broken at 8 m/s gained no energy, hopped at most 0.26 m and was at rest within 30 s.
- Shots at thin walls at 12 to 60 m/s did not tunnel. Drops from 60 m did not sink into the bench.
- A Bumper of strength 0 returned the Cannonball at 0.40 m/s.

**Engine behaviour seen here that is older than this batch.**
- A ball spinning in place about the vertical axis never slows. Every ball does this, delivered ones included: contacts have no torsional friction.
- Balls piled in a Receiver keep small residual spins and stay awake. Basketballs do too.

## E2 Pool pocket and Capture cradle

- *Pocket, one ball.* A centred Pool ball is captured up to 2.13 m/s and crosses at 2.78 m/s and above; 0.1 m off centre it is captured up to 1.6 m/s. Falls of 1, 5 and 20 m are captured.
- *Pocket, other balls.* A second Pool ball rolled onto an occupied pocket rests on the first and is not captured; dropped from 0.4 m above it, it bounces out. A Tennis ball rests 0.097 m and a Basketball 0.250 m above the opening; neither is captured.
- *Pocket, turned.* It captures at a 20° tilt and at 45° of yaw, and not at a tilt of 45°, 90° or 180°.
- *Cradle, arrivals.* Every ball probed stays when it arrives at 1 m/s or less. At 2 m/s all leave except the Basketball, which leaves at 3 m/s.
- *Cradle, knocks.* A perched Soccer ball, Cannonball or Basketball stays when knocked at up to 8 m/s. Struck by a Cannonball at up to 25 m/s, nothing penetrated.
- *Cradle, outlet.* A Powered gate holds the ball in the outlet and releases it when supplied. Width 0 keeps it.

## E3 Weight tray and Size grate

- *Tray.* It holds balls arriving at up to about 1.6 m/s (Pool to 2.17; the Tennis ball was lost at 1.82). At about 2 m/s balls cross it.
- *Tray, turned.* At pitches of 0 to 10° it still weighs; at 90° and 180° it reads empty. A Bowling ball dropped from 8 m does not trip a 16 kg threshold.
- *Grate.* A Bowling ball (0.56 m) passes at an opening of 0.56 and above and is carried at 0.52. A Basketball (0.68 m) is carried up to 0.64 and passes at 0.68. A Basketball, Soccer ball or Cannonball arriving at up to 30 m/s does not pass between the tines.
- *Grate, pitched.* At 10° the wide ball leaves beyond the tips. At 5° a Soccer ball was still rolling after 15 s.

## E4 Tipsy platform

| Load | Holds at (m from centre) | Tips at |
| --- | --- | --- |
| Basketball | 0.20 and less | 0.30 |
| Tennis ball | 0.60 | 0.90 |
| Pool ball | 0.60 | 0.90 |
| Soccer ball | 0.20 | 0.60 |
| Bowling ball | 0.05 | 0.10 |
| Cannonball | centred only | 0.05, the smallest offset probed |

Struck at 20 m/s, the deck stopped at its 0.3491 rad stop. With the deck's delivered rolling resistance every held load slept; before it, a Tennis ball at 0.60 m crept 0.08 m outward and stayed awake.

## E5 Placement

Placing a part 100 m or 1000 m away is refused as out of range. Near the origin and at a yaw of 35° each part does its job. On a part placed upside down, balls rest or roll off; none sank.

## E6 Slips, all repaired before the commit concerned unless stated

- The first run of the five classes written first gave 264 passed and 5 failed of 269; all five were fixed. Slips found in that run or the probes around it: stacked dominoes that overlapped, a grate test that expected the ball to cross too far out, a Basketball shot too short to reach the pocket, the wrong cradle claim (contract decision 4) and the creeping Tennis ball (contract decision 5).
- The Size grate's head rail was scaled twice; its mesh is now authored at full length.
- A probe reported a fault after tick 3600. That was the probe running past the 30 s Run limit.
- The first Soccer ball commit was refused by the hook because later elements' source files were untracked. Each element was then staged with the later ones moved aside.
- The Pool pocket was not added to `EventRingConsumerTests`' list of packages with event cues. The full round found it (E7). The commit message of `4134892e` says the pocket's cup flashes; it is the rim.

## E7 First full round, on `1a4fdb55`: failed

24 December 2026, logs in `.tools/eb1/round-1a4fdb55/` (git-ignored). Builds, static guards, registration filter, maintainability, diff-check and tsc passed. Full round: 10,097 passed, 2 failed, 0 skipped.

1. `EventRingConsumerTests.TheBundleRefusesEveryMalformedEventBinding`: the list above. Repaired in `4134892e`.
2. `SupplyLogicNodeTests.ASteadySupplySolveAllocatesNothingPerLogicInput`: expected 1344 B, got 1152 B. **Not caused by this batch, and the solver is correct.**
   - It failed alone on an untouched build of `deee7d62`, 3 times of 3, with the same numbers. It also failed with tiered compilation, PGO, quick JIT and object stack allocation each turned off.
   - Measured there: Junction solve 1096 B, gate solve 1152 B, one-row array 248 B in the first window and 56 B in a second one. 1096 + 56 = 1152.
   - The extra 192 B equals the test class's six static arrays at 32 B each. The array's window stored into a static field, so when no other test of the class had touched the statics, their initialiser ran inside it.
   - The test therefore passes or fails by which test of its class runs first. That explains a pass in earlier rounds; those runs' orders were not inspected.
   - Repaired in `d0e527d9`: the sink is a captured local. Run alone, the test now passes. No other allocation window stores into a static field.

## E8 Full round on `d0e527d9`

24 December 2026, `.tools/eb1/round.sh` into `.tools/eb1/round/` (git-ignored), HEAD `d0e527d9` and a clean tree before and after; origin/main `9ac2ebc0`, which this branch has not merged.
- Five builds (playtest, solution, web, CheckStagedTests, VerifyPolicy): 0 warnings, 0 errors.
- Static guards first (HalfPrecisionGuard, CSharpStaticGate with this round's binlogs, WireEnumMirror): 256 passed, 0 failed, 0 skipped.
- Full round: 10,099 passed, 0 failed, 0 skipped (CuriousContraptions.tests 9,203; E2eRunner.Tests 375; BundleElements.Tests 364; Coverage.Tests 140; WorkerAotGuard.Tests 17).
- Registration filter, with the eight new classes: 1,210 passed, 0 failed, 0 skipped (768, 97, 236, 92, 17).
- Maintainability: 0 violations. `git diff --check` against origin/main and against `deee7d62`: exit 0. `tsc --noEmit -p tools/e2e/tsconfig.json` (5.9.3): exit 0.

Every commit used the normal hook. Independent review has not run. Browser qualification is pending until post-catalogue E2E.

## E9 Review round 1 and its repairs

24 December 2026. The informed review of `a5759ab7` was a Fail: no gameplay defect, engine change or forward-only fault, but a finding on each element. The blind review of `d0e527d9` passed six elements and the coverage reader, and found one Medium (Tipsy platform) and one Low (Pool pocket). Everything is repaired except M1, which can only be done at the merge.

- **Correction to E2.** "Stays when knocked at up to 8 m/s" holds for knocks straight at a wall. At 45° the Basketball knocked at 8 m/s left; the Soccer ball and Cannonball stayed.
- **Correction to E4.** The table is for resting loads. Dropped loads differ (blind review, on the host): a Tennis ball dropped 1 m at 0.3 m leaves the plank at 14.96°, a Soccer ball dropped 0.1 m leaves it at 0.95°, and a Basketball dropped 1 m at 0.1 m tips it fully.
- **Tray against Pressure plate.** Six balls dropped 1, 3 and 6 m switched both at the same ticks. From 3 m the Pool ball and Tennis ball gave on, off, on (Pool: ticks 95, 107, 111); the Bowling ball and Cannonball stayed on from every height. This is the plate's delivered 0.1 s hold, not a fault of the tray.
- **Checks.** Eight element classes, `EventRingConsumerTests`, `VisibleSolidColliderTests`, `PackageRuntimeParityTests`, the half-precision guard and the coverage reader's tests: all passed. Ten `CSharpStaticGateTests` need the full round's five compiler logs, so they failed at that check without testing anything. Every commit used the normal hook. **No full round has run on the repairs**; it follows the merge.
- **Slips.** The first version of the lively-drop test expected a Bowling ball to bounce clear; it does not, so the test uses the Pool ball with the Bowling ball as control.

## E10 Merge, looks, last full round and Chrome play

24 December 2026. Pictures and logs are in `.tools/eb1/` (git-ignored).

- **Merge.** Main `85929552` merged once as `71def641`, with M1: the two empty `TubeMouthBindings` lines deleted.
- **Looks, judged in Chrome in the angled view at the size a player sees.** Before: the Soccer ball's pentagons showed only as outlines, the Pool ball was a two-tone bead, the Cannonball a bauble, the pocket a crate, the grate's cream bars vanished on the cream bench and the cradle was a planter. All six are changed. The Weight tray and Tipsy platform kept their shape. Still open to mistake: the grate can look like a rake (its front stays open so that large balls roll off), and the pocket standing alone can look like a post.
- **The pentagon fault.** The mesh importer simplifies a small mesh. Without its inner points a pentagon is flat and the ball hides it. Simplification is off for these prints, and the print check failed on the old import before it passed on the new one.
- **The print check read rounded points.** `GetFaces` rounds to 0.1 mm, which put a correct Pool ball mark out of bounds. The check now reads the mesh's own points.
- **Cradle.** The end boards keep the old rim height and the doorway its width. Every row passed; the lookup of the sliding panel now excludes the posts. New case: a gentle ball sent towards a low rail stays. The knock measurements in E2 and E9 at 8 m/s and towards a corner were made on the old shape and were not repeated; the tests at 4 and 12 m/s were.
- **Full round on `2b6a89d5`**, clean tree before and after: 10,242 passed, 0 failed, 0 skipped (CuriousContraptions.tests 9,325; BundleElements.Tests 382; E2eRunner.Tests 378; Coverage.Tests 140; WorkerAotGuard.Tests 17). Static guards 264 passed. Registration filter 1,258 passed. Five builds: 0 warnings, 0 errors. `git diff --check` and `tsc`: exit 0.
- **Maintainability failed:** complexity 29 against 25 in `MachineWorld.PresentWorkshopRead`. It came with main (drag-clock-hotfix); this batch does not touch the file. The signal-nodes lane has split the method in `3abfcf52`, so it is not repaired twice here.
- **Half-precision guard.** It failed on the merged tree on a comment in `native-clock.ts` that came with main. Reworded as on the signal-nodes branch, in `3ac91fac`.
- **Chrome play**, player's controls only, angled view, production bundles built locally. The bundle of `2b6a89d5` ran every scene; the pocket and tray scenes were repeated on the bundle of `ef306f7b`. Each scene ran twice. After every Reset the picture of the bench was the same as before the run. No fault and no console problem.
  - Balls dropped 3 m beside a Basketball: the Cannonball barely bounced, the others bounced. All four stayed on the bench.
  - Pool pocket: the Pool ball dropped in and the rim turned gold. The Tennis ball stayed on top and its rim stayed slate.
  - Capture cradle: a Bowling ball settled and stayed; with the doorway at 0.62 m it rolled out.
  - Weight tray: the Bowling ball turned the gauge green; the Basketball did not.
  - Size grate: the Bowling ball fell through; the Basketball stayed on the bars.
  - Tipsy platform: a Basketball dropped on the middle stayed and the plank stayed level; one dropped 0.8 m out tipped it and rolled off, and the plank stayed tipped.
- **Found by that play, repaired in `ef306f7b`:** the tray's ochre and gold looked the same, and the pocket's pale rim was already white, so its capture did not show. The Pressure plate uses the same ochre and gold on its studs; it is not part of this batch and was not looked at.
- **Not played in Chrome:** the Pool ball's head-on hit, the Cannonball fired from the Toy cannon, the tray wired to a gate, the grate with a wider opening, and a phone. The native tests cover the first four except as seen on screen.

## E11 Pressure plate colours and review round 2

24 December 2026. The informed and the blind review of `ef306f7b` found no gameplay defect.

- **Pressure plate, seen in Chrome** on the bundle of `ef306f7b`, angled view, two runs, each Reset back to the same picture: a Pool ball (0.4 kg, below the plate's 0.5 kg) and a Bowling ball both turned the studs yellow, sampled `#ffff8c` and `#ffff70`; empty studs are grey. A met load is now green, as on the tray. Not yet seen in Chrome: that needs the bundle after the merge.
- **F1, Pool pocket.** The ball beside the opening stood 0.17 m from it after the hole became eight-sided. It now stands on a wall's top, 0.055 m from the edge. The control ball starts in the hole's mouth, because at the old height the two would overlap.
- **F2 and L2, Capture cradle.** The 8 m/s figures of E2 and E9 were measured on the old shape. They are deleted from the element page and the contract, not measured again. The page now says that the posts are the doorway's edges, that the side rails are 0.12 m high and that the posts stop a sideways knock (blind review).
- **F3, Weight tray.** The page's last "gold loaded" is corrected.
- **L1, Pool pocket.** A later capture replayed the rim from slate to gold, and the declarations could not say "stay gold". Repaired after `f5e9a49e` with the general overlap `HoldFirst`. The tests ran first on the unrepaired code: the pocket's rim, the Receiver's halo and a run with two real balls in one pocket all went back to the rest colour; the control, the Impact switch, restarted as it should.
- **Slip.** The first run after the plate change failed one test, `PlateCubicRateEightAndResetUseCommittedSimulation`, which also named the old gold. Corrected, then 249 passed, 0 failed.
- **Reading of `ef306f7b..1a8c97a0`, 25 December 2026.** Both reviewers passed the code and tests (1,216 passed, 0 failed, 0 skipped in the review's run). Their document findings are repaired. A green rim for the Pool pocket was considered and dropped: the cloth beside it is the same `#4aab94`. The design guide now separates cues with a "not enough", "not yet" or "blocked" state from two-state cues, which stay slate to gold.
- **Capture cradle.** A8 has a third case: a perched Basketball knocked sideways at 4 m/s, which the page stated without a test.

## E12 Merge of `bed5c2e9`, last full round, the gate's colour and Chrome

24 and 25 December 2026. Pictures and logs are in `.tools/eb1/` (git-ignored).

- **Merge.** Main `bed5c2e9` merged as `89dafca8`. Conflicts in planning text only. Not marked by git: main had replaced the contact-load node with threshold rows, so the Weight tray now declares one.
- **Full round on `9b6dce7d`**, clean tree before and after: 10,412 passed, 0 failed, 0 skipped (CuriousContraptions.tests 9,495; BundleElements.Tests 382; E2eRunner.Tests 378; Coverage.Tests 140; WorkerAotGuard.Tests 17). Static guards 264 passed. Registration filter 1,258 passed. Five builds: 0 warnings, 0 errors. Maintainability: 0 violations. `git diff --check` and `tsc`: exit 0.
- **Reviews of `9b6dce7d`.** The informed review passed it with five text repairs, R1 to R5. The blind review failed it on one Medium: the gate's lamp turned green on a battery of 10 W, which never lifts the blade.
- **Repair, `928d6561`.** The gate shows power in cyan and blocked in ochre, and has no green. Green at the open stop alone would need another driver, which shows an unpowered blade held by a ball as idle. R2 and the CAT-007 part of R3 are in this commit; the rest of R1 to R5 is in the records commit after it.
- **Weak battery.** A drive pays only for work done. A 10 W, 60 J battery did not run empty in 10 s under a blade it cannot lift, so the lamp stays cyan and the gate stays shut. The first version of the new test expected slate and failed; slate is now tested with a battery that starts empty.
- **Checks on `928d6561`.** Affected classes in one run: 640 passed, 0 failed, 0 skipped. Static guards on five fresh builds of the same content, made just before the commit: 264 passed, 0 warnings. Hook: 162 passed. No second full round. Both reviewers passed it; the informed reviewer's own run had 1,658 passed, 0 failed, 0 skipped.
- **Chrome play on the bundle of `928d6561`**, player's controls only, angled view, production bundle built locally with the pentagon import cleared first. Each free-play scene ran twice, and after every Reset the bench looked the same as before the run. No fault and no console problem.
  - Powered gate: slate and shut on an empty battery, cyan and open on a full one, ochre under a Wall that stops the blade, cyan and shut on a 10 W battery.
  - Linear pusher: slate without supply; ochre with its head against a Wall, against another pusher, and with both commands at once.
  - Delay box: ochre while it counts, green when finished.
  - Pressure plate: a Bowling ball turned the studs green, a Pool ball ochre.
  - Weight tray wired to a gate: the Bowling ball turned the gauge green and the gate opened; under the Basketball the gate stayed shut.
  - Pool pocket: the rim turned gold and stayed gold when a second ball dropped in.
  - Lesson "Wait for it": solved.
  - Pool ball rolled at two others: the scene ran without a fault. Its pictures were looked at from the bundle of `9b6dce7d`: the 8 can be read while it rolls. The rolling ball went on past both, so this is not the head-on hit.
- **Receiver, not confirmed on screen.** Two balls stayed in it, but its ring is white (`#ffffff`) before the run, at the capture and after the second ball: the pale green rest colour washes out in the workshop's light. That the colour holds is shown by the native test only. The two colours are main's and are not changed here.
- **First pusher scene.** On the bundle of `9b6dce7d` the script stacked the pushers and stopped while wiring them. The scene was laid out again for this run.
- **Not seen in Chrome:** the pusher's cyan while it moves (it had stopped before the first picture), a gate going dark as its battery runs empty, the Pool ball's head-on hit, the Cannonball fired from the Toy cannon, the grate with a wider opening, and a phone.

## E13 The Receiver's ring

25 December 2026. The informed review held its approval of the records `11efd48d`: a player could not see the Receiver's capture (E12).

- **Repair, `d538e5d3`.** The ring rests in slate `#556573`, as the other two-state cues do, and still turns white at the capture. The scene's material and the binding table in `PresentationBindingGoldenTests` follow. EL-164's planned flash from slate to pale green was checked and stays, because it starts from slate.
- **Test.** `ReceiverHaloFollowsTheDeclaredCaptureBlendAndRestsOnItsNeutralPalette` now also requires the captured ring to have more than twice the luminance of the resting one. The old pale green had nine tenths of it.
- **Checks.** Affected classes 1,203 passed, 0 failed, 0 skipped; among them all 140 of Coverage.Tests and 382 of BundleElements.Tests. The first guard run failed on the word "Half" in the new test comment. After rewording that comment only: static guards 264 passed on five fresh builds, 0 warnings; hook 162 passed. These classes were not enough: 36 lesson cases were red on this commit (E14). A full round followed on `d581e17f`.
- **Chrome, bundle of `d538e5d3`**, angled view, two runs. The ring was grey before the run (sampled `#9caeaf` where lit), white (`#ffffff`) after the first ball's capture, still white when the second ball had settled, and grey again after Reset. No fault and no console problem.
- **Correction to E12, Pool pocket.** In that play the second ball reached the pocket before the rim had turned gold, so it did not show that the colour holds. Repeated here with the second ball dropped from 8 m: the rim was gold before the ball arrived and stayed gold.
- **Script slip.** In the first Receiver scene a ball was left at 3 m, where a new part appears; placing the second ball picked it up and no ball went in. The scene was laid out again.
- **Documentation tests.** The review named "documentation consistency tests"; no tests of that name exist. The run made for the records was Coverage.Tests: 140 passed, 0 failed, 0 skipped.

## E14 The missed lesson test and the last full round

25 December 2026.

- **Miss.** The blind review failed `3102c6ac`. `LaunchLessonSolveTests.AssertGoalCue` still expected the pale green ring (red .7 to .8), so 36 cases of `AuthoredLessonSolvesAndOneMissingCausePreventsTheGoal` were red from `d538e5d3` on, before their lesson ran. The implementer had chosen the affected classes by the ring's name and colour code; this helper holds only a number range. The game was not at fault.
- **Repair, `d581e17f`.** At rest the cue must equal the value that its part declares, for the Receiver's ring and the lamp. Lit, it must be above .9 as before and more than twice the resting value, so a pale resting colour fails. CAT-004 and EL-192 now say "slate ring". No shipped file changed, so the Chrome results of E13 stand.
- **Full round on `d581e17f`**, clean tree before and after, origin/main `bed5c2e9`: 10,415 passed, 0 failed, 0 skipped (CuriousContraptions.tests 9,498; BundleElements.Tests 382; E2eRunner.Tests 378; Coverage.Tests 140; WorkerAotGuard.Tests 17). Static guards 264 passed. Registration filter 1,258 passed. Five builds: 0 warnings, 0 errors. Maintainability: 0 violations. `git diff --check` and `tsc`: exit 0. Hook: 162 passed.
