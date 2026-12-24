---
title: 'Element batch 1: Soccer ball, Pool ball, Pool pocket, Cannonball, Capture cradle, Weight tray, Size grate, Tipsy platform'
type: 'feature'
created: '2026-12-24'
status: 'in-review'
baseline_revision: 'deee7d6282b2fd4f5afe5365026f61537ea42d7e (origin/main)'
review_loop_iteration: 0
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
- **No engine change.** Nothing under `engine/`, `CuriousContraptions.Core`, `CuriousContraptions.Simulation` or `CuriousContraptions.Abstractions` changed.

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
| `d0e527d9` | Repair of a test defect already on main: the supply allocation test's reference window. Last code commit |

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

[Spec](../../docs/planning/elements/EL-216-capture-cradle.md) · `elements/Cradle/` · `CradleTests`. A passive cup with an adjustable outlet. Gentle balls settle, energetic ones leave, and a Basketball perches on the rim. Unlike the Receiver it has no sensor. Parameter: `outlet_width`, 0 to 0.62 m.

### EL-059 Weight tray

[Spec](../../docs/planning/elements/EL-059-weight-tray.md) · `elements/WeightTray/` · `WeightTrayTests`. A rimmed weighing pan whose signal is high while the load on its floor is at least `minimum_mass` (0.1 to 16 kg). Its rim holds a slowly rolling ball that would roll off a Pressure plate.

### EL-058 Size grate

[Spec](../../docs/planning/elements/EL-058-size-grate.md) · `elements/SizeGrate/` · `SizeGrateTests`. Bars that pass a ball narrower than the gap and carry a wider one; pitched, it sorts a stream. Parameter: `opening`, 0.3 to 1.2 m.

### EL-096 Tipsy platform

[Spec](../../docs/planning/elements/EL-096-tipsy-platform.md) · `elements/TipsyPlatform/` · `TipsyPlatformTests`. A deck that stays level until mass times offset is large enough, then tips to a 20° stop and stays there. A prop under the loaded end prevents it. No parameters.

## Decisions

Each was made on 24 December 2026 by the implementer under coordinator delegation; the reasons are in the element specs.

1. **Ball markings are printed flush with no collider** on the Soccer ball and the Cannonball, replacing the proud bands planned on 21 November (owner, 16 December 2026: ball markings are cosmetic).
2. **The Soccer ball and the Cannonball are delivered here, not in their own Family slice.** [spec-family-ball-presets.md](spec-family-ball-presets.md) is superseded; completion-ledger row DC-22 is closed.
3. **The Pool pocket decides occupancy by the ball's centre**, so a ball resting on a pocketed one is not counted.
4. **The Capture cradle's claim that a nudge removes a perched Basketball was wrong and is corrected.** The rim turns an 8 m/s knock into a 0.23 m hop and the ball drops back; it leaves at 12 m/s.
5. **The Tipsy platform's deck has rolling resistance 0.01**, because without it a Tennis ball the deck should hold crept outward, 0.08 m in 20 s, toward the point where it tips.
6. **The supply allocation test is repaired in this batch**, though its defect is not the batch's: it fails on the baseline, and a round with a failure cannot be accepted.

## Evidence

[Run log](run-logs/spec-element-batch-1.md): probes E1 to E5, slips E6, rounds E7 and E8. Full round on `d0e527d9`: 10,099 passed, 0 failed, 0 skipped. Independent review has not run. Browser qualification is pending until post-catalogue E2E.
