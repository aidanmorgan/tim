---
title: 'Element batch 1: Soccer ball, Pool ball, Pool pocket, Cannonball, Capture cradle, Weight tray, Size grate, Tipsy platform'
type: 'feature'
created: '2026-12-24'
status: 'in-review'
baseline_revision: 'deee7d6282b2fd4f5afe5365026f61537ea42d7e (origin/main)'
review_loop_iteration: 1
context:
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/_bmad/custom/project-engineering-contract.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
  - '{project-root}/docs/design/architecture-and-isolation.md'
  - '{project-root}/docs/design/visual-and-ux-design.md'
deferred: []
---

## Planning record

- **Dispatched 24 December 2026** by the coordinator, worktree `lane-elements-1`, branch `elements-batch-1`, at `deee7d62`. Owner decisions of the same day: an element is built once its own engine features are delivered, and similar elements may go in batches of 4 to 8 that share one full round, one review and one publication, each element keeping its own tests, evidence and commit. An element that fails and cannot be fixed quickly moves to a later batch. None was dropped.
- **Departure (process).** The coordinator ordered the batch planned and built straight through, so no separate planning audit ran. The independent reviews of the candidate stand in for it.
- **Acceptance** is the acceptance table of each element's own spec, linked below. This contract does not restate it.
- **Review tier.** Engine tier (all six layers), because the batch changes the coverage reader and tests that other parts share.
- **One engine change.** The presentation overlap `HoldFirst` (decision 12), in `CuriousContraptions.Abstractions/ElementPresentation.cs`, `engine/gpu/WorkshopDeclaredPresentation.cs` and `schemas/workshop_wire.fbs`. Nothing else under `engine/`, `CuriousContraptions.Core`, `CuriousContraptions.Simulation` or `CuriousContraptions.Abstractions` changed.

## Commits

| Commit | Content |
| --- | --- |
| `f0909555` | Coverage reader: a named package is bound through its own requirement anchor. Scope-corrections decisions S367, S368, S382, S647, S661, S666, S668 and S669 |
| `5837a59d` | EL-077 Soccer ball |
| `162128b4` | EL-098 Pool ball |
| `2b6ae51a` | EL-099 Pool pocket |
| `f8d84d24` | EL-091 Cannonball |
| `a6c440a1` | EL-216 Capture cradle |
| `09bddb45` | EL-059 Weight tray |
| `466cf83b` | EL-058 Size grate |
| `1a4fdb55` | EL-096 Tipsy platform |
| `4134892e` | Repair: the Pool pocket joins the test list of packages with event cues |
| `d0e527d9` | Repair of a test defect already on main: the supply allocation test's reference window. Candidate of review round 1 |
| `e1c3ba2d` | Review repair, EL-091 |
| `07f12152` | Review repair, EL-077 |
| `483b096e` | Review repair, EL-098 |
| `ee604965` | Review repair, EL-099 |
| `87a8e683` | Review repair, EL-216 |
| `09419c15` | Review repair, EL-059 |
| `a105fb05` | Review repair, EL-058 |
| `0a4f182c` | Review repair, EL-096 |
| `0b4972ba` | Planning: the live playtest rule, ENGINE-SPIN-REST and the split ball family |
| `71def641` | Merge of main `85929552`, with review finding M1 |
| `3ac91fac` | Five parts look like the real thing: EL-077, EL-098, EL-099, EL-091, EL-058 |
| `2b6a89d5` | EL-216 looks like a cradle. The full round ran on this commit |
| `ef306f7b` | The colours of EL-059's gauge and EL-099's rim can be told apart in play. Candidate of review round 2 |
| `b861c82e` | The Pressure plate shows a met load in green |
| `f5e9a49e` | The repairs of review round 2 |
| `1a8c97a0` | A goal that has caught a ball keeps its colour until Reset: overlap `HoldFirst`, used by EL-099 and the Receiver. Both reviewers passed its code and tests |
| `d9e2a28e` | The colour rule separates condition cues from two-state cues; EL-216 row A8 gains a sideways knock |
| `89dafca8` | Merge of main `bed5c2e9`: the Weight tray declares a threshold node; ENGINE-SPIN-REST gets its place |
| `9b6dce7d` | Green for a met condition on the Powered gate and Delay box, ochre for a blocked Linear pusher. The full round ran on this commit |
| `928d6561` | The Powered gate shows supply in cyan and has no green. Both reviewers passed it |
| `11efd48d` | Records of the last full round, the reviews and the Chrome play |
| `d538e5d3` | The Receiver's ring rests in slate, so that its white at the capture is seen |
| `3102c6ac` | Records of the ring's repair |
| `d581e17f` | The lesson test compares the goal's cue with the declared resting colour. The last full round ran on this commit |

## Elements

### EL-077 Soccer ball

[Spec](../../docs/planning/elements/EL-077-soccer-ball.md) · `elements/SoccerBall/` · `SoccerBallTests`. A light, lively ball that fits the Toy cannon. It rebounds higher than the Basketball and rolls further. No parameters.

### EL-098 Pool ball

[Spec](../../docs/planning/elements/EL-098-pool-ball.md) · `elements/PoolBall/` · `PoolBallTests`. A small, hard ball that passes nearly all its speed to the ball it hits, returns fast from a cushion and rolls furthest of the three. Too small to seat in the cannon. No parameters.

### EL-099 Pool pocket

[Spec](../../docs/planning/elements/EL-099-pool-pocket.md) · `elements/PoolPocket/` · `PoolPocketTests`. An open cup set level with a table. It reports a ball only when the ball's centre comes to rest inside. A fast ball crosses the opening; a second ball resting on the first is not reported. Parameters: `capture_speed_limit`, `capture_dwell`, `capture_participation`. A level goal that counts pocketed balls waits for ENGINE-GOALS; no such level is part of this batch.

### EL-091 Cannonball

[Spec](../../docs/planning/elements/EL-091-cannonball.md) · `elements/Cannonball/` · `CannonballTests`. A 6 kg ball that fits the cannon and barely rebounds. The same stored work launches it at about a sixth of the Basketball's speed. No parameters.

### EL-216 Capture cradle

[Spec](../../docs/planning/elements/EL-216-capture-cradle.md) · `elements/Cradle/` · `CradleTests`. A passive holder: two end boards between corner posts, with a low rail along each side and an adjustable doorway in one end. Gentle balls settle, energetic ones leave, and a Basketball perches on the rim. Unlike the Receiver it has no sensor. Parameter: `outlet_width`, 0 to 0.62 m.

### EL-059 Weight tray

[Spec](../../docs/planning/elements/EL-059-weight-tray.md) · `elements/WeightTray/` · `WeightTrayTests`. A rimmed weighing pan whose signal is high while the load on its floor is at least `minimum_mass` (0.1 to 16 kg). Its rim holds a slowly rolling ball that would roll off a Pressure plate.

### EL-058 Size grate

[Spec](../../docs/planning/elements/EL-058-size-grate.md) · `elements/SizeGrate/` · `SizeGrateTests`. Bars that pass a ball narrower than the gap and carry a wider one; pitched, it sorts a stream. Parameter: `opening`, 0.3 to 1.2 m.

### EL-096 Tipsy platform

[Spec](../../docs/planning/elements/EL-096-tipsy-platform.md) · `elements/TipsyPlatform/` · `TipsyPlatformTests`. A deck that stays level under a resting load until mass times offset is large enough; a load that stays past that point carries it to a 20° stop. A falling or passing load turns it as far as its energy allows. It stays wherever it stops until a later load or Reset. A prop under the loaded end prevents it. No parameters.

## Decisions

Each was made on 24 December 2026 by the implementer under coordinator delegation; the reasons are in the element specs.

1. **Ball markings are printed flush with no collider** on the Soccer ball and the Cannonball, replacing the proud bands planned on 21 November (owner, 16 December 2026: ball markings are cosmetic).
2. **The Soccer ball and the Cannonball are delivered here, not in their own Family slice.** [spec-family-ball-presets.md](spec-family-ball-presets.md) is superseded; completion-ledger row DC-22 is closed.
3. **The Pool pocket decides occupancy by the ball's centre**, so a ball resting on a pocketed one is not counted.
4. **The Capture cradle's claim that a nudge removes a perched Basketball was wrong and is corrected.** Knocked towards an end at 4 m/s it settles on the rim again; at 12 m/s it leaves. `CradleTests` proves both. Knocked sideways, it is stopped by the posts.
5. **The Tipsy platform's deck has rolling resistance 0.01**, because without it a Tennis ball the deck should hold crept outward, 0.08 m in 20 s, toward the point where it tips.
6. **The supply allocation test is repaired in this batch**, though its defect is not the batch's: it fails on the baseline, and a round with a failure cannot be accepted.
7. **The Tipsy platform may stop part-way** (coordinator ruling under owner delegation, after the blind review). Its own weight gives at most 0.62 N·m against 2.5 N·m of pivot friction, so only a load moves it.
8. **Neither the Capture cradle nor the Size grate offers a snap socket.** Under sub-slice C3's rule a socket is a round bore that joins another part's bore; the cradle has an open top and a square doorway, and the grate has open slots. Their empty `TubeMouthBindings` lines were deleted in the merge of main `85929552`, with nothing in their place (review finding M1).
9. **Parts were redrawn to look like the real thing** (owner, 24 December 2026). The Pool ball is an 8-ball, the Cannonball plain iron with a seam, the pocket an eight-sided dark hole in green cloth, the grate has iron bars, and the cradle has end boards, posts and low rails. Visible stays solid and markings stay flush.
10. **State colours are chosen as the player sees them.** In the workshop's light gold and ochre look alike and pale green is already white, so a met load on the tray is green, and the pocket's slate rim turns gold.

11. **A met load is green on the Pressure plate too** (coordinator, 24 December 2026), so that one colour means one thing. The rule for all parts is stated once in [visual-and-ux-design.md](../../docs/design/visual-and-ux-design.md#colour-system).
12. **One small general presentation feature is added: `PresentationOverlap.HoldFirst`** (coordinator, 24 December 2026; blind review, L1). The first event of a Run plays the cue, which holds its end value; later events change nothing until Reset. The Pool pocket's rim and the Receiver's halo use it. Before it, a second capture turned both back to their rest colour for 0.5 s.

## Before every merged round and every bundle

`elements/SoccerBall/pentagon.obj` has a new import setting, and Godot does not always notice it. A copy of the tree that imported the old one fails `ItIsOneLightSphereWithPentagonsPrintedOnIt` or draws the old pentagons. Move `.godot/imported/pentagon.obj-*` out of `.godot/imported/` first, so that the mesh is imported again.

## Live playtest

From publication this batch is **published, live playtest pending** ([rule](../../docs/delivery-workflow.md#playtest-lane)); it is complete when each row below has been played on the GitHub Pages version with only a player's controls. In each row, Reset must put everything back and a second Run must do the same again.

| Element | What the player does in free play | What the player sees |
| --- | --- | --- |
| EL-077 Soccer ball | Places a Soccer ball and a Basketball side by side, high above the bench, and runs | Both bounce; the Soccer ball bounces higher. Its pentagons turn as it rolls |
| EL-098 Pool ball | Places a Ramp, a Pool ball on it and a second Pool ball on the bench in its path, and runs | The rolling ball nearly stops at the hit and the other rolls away at almost its speed |
| EL-099 Pool pocket | Places a Pool ball just above the pocket's opening and a Tennis ball just above a second pocket, and runs | The Pool ball drops in and that pocket's rim changes colour. The Tennis ball stays on top and its rim does not change |
| EL-091 Cannonball | Places a Cannonball and a Basketball above two powered, clocked Toy cannons, and runs | Both are fired; the Cannonball leaves far more slowly. Dropped on the bench it barely bounces |
| EL-216 Capture cradle | Places a Bowling ball just above the cradle, runs, then resets, opens the outlet fully and runs again | The ball settles in the cup and stays. With the outlet open it rolls out |
| EL-059 Weight tray | Wires Battery, tray and Powered gate, places a Bowling ball above the pan and runs; then repeats with a Basketball | The Bowling ball turns the tray's gauge green and opens the gate. The Basketball stays in the pan, the gauge does not turn green and the gate stays shut |
| EL-058 Size grate | Places the grate above the bench, a Bowling ball over one slot and a Basketball over another, and runs; then repeats with a wider opening | The Bowling ball drops through and the Basketball rests on the bars. With the opening wide enough both drop |
| EL-096 Tipsy platform | Places a Basketball resting on the plank near its middle, runs, then resets, moves it well out and runs again | Near the middle the plank stays level. Further out it tips to its stop, the ball rolls off and the plank stays tipped until Reset |

## Evidence

[Run log](run-logs/spec-element-batch-1.md): probes E1 to E5, slips E6, rounds E7 and E8, review round 1 and its repairs E9, the merge, looks, last full round and Chrome play E10. Full round on `2b6a89d5`: 10,242 passed, 0 failed, 0 skipped. `ef306f7b` came after it and changes only the declared colours of two parts and the test of one; its affected classes passed (466 passed, 0 failed, 0 skipped). The maintainability check fails on one engine method that came with main and that this batch does not touch (E10). Review round 2 read `ef306f7b` and found no gameplay defect. Both reviewers then read `ef306f7b..1a8c97a0` and passed its code and tests (E11). Main `bed5c2e9` is merged. The full round on `9b6dce7d` passed: 10,412 passed, 0 failed, 0 skipped, and maintainability has 0 violations. `928d6561` changes one part's colours after it; its affected classes, the static guards and the hook passed, and both reviewers passed it (E12). `d538e5d3` changes only the rest colour of the Receiver's ring, a repair from the review of the records, and the capture was seen in Chrome (E13). The classes chosen to test it missed 36 lesson cases that it turned red; `d581e17f` repairs that test. The last full round, on `d581e17f`, passed: 10,415 passed, 0 failed, 0 skipped, and maintainability has 0 violations (E14). Status from the push of this record: published, live playtest pending. The remote build and Pages are unverified.
