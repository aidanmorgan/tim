---
title: 'basketball-seam-flush: print the Basketball seam flush and delete its collider'
type: 'bugfix'
created: '2026-12-19'
status: 'done'
baseline_revision: '7fe5f8b4'
review_loop_iteration: 1
followup_review_recommended: false
context:
  - '{project-root}/AGENTS.md'
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/docs/design/visual-and-ux-design.md'
warnings: []
deferred: []
---

<intent-contract>

## Intent

**Problem:** The Basketball (CAT-001, package `ball`) carried its seam as a hollow torus collider (`col_visual_stripe`, inner 0.322 m, outer 0.35 m) standing 10 mm proud of its 0.34 m sphere. The owner ruled on 16 December 2026: "the basketball shouldnt have an external seam, its a cosmetic thing only, not a phyiscal property of the ball". The proud seam made the ball hop twice a turn on a belt, overlap a plate 2 mm away at admission, and widen every clearance by 1 cm.

**Approach:** Delete the seam collider and its node. Draw the seam as a flush printed band on the sphere, using the convention of owner decision 24i (Tennis ball) and `spec-face-markings-flush.md`. Then bring every current test and document that relied on the proud seam to the sphere-only ball. Scope: [deferred-work.md#basketball-seam-flush](deferred-work.md#basketball-seam-flush).

## Boundaries & Constraints

**Always:**
- The ball's only solid is its 0.34 m sphere.
- The seam art keeps its colour (0.576, 0.294, 0.132) and its tilt (quaternion (0, 0, −0.3007058, 0.95371695)).
- The seam art lies within the 0.5 mm print bound of the sphere and shows no facet gaps.
- The declared mass and inertia stay as they are: 1 kg and 0.4·m·0.34². The seam never entered them.
- Tests run real Runs and derive their tolerances from the defect each one excludes.
- docs/design states the rule.

**Never:**
- No collider, alias, mode or second rule for the seam.
- No engine or extractor change. The generic extractor already bakes only `col_` and `CollisionShape3D` nodes.
- Do not rewrite historical done specs or audits. They stay as evidence; the specs the scope names get a dated pointer line only.
- Do not change the Baseball band. See decision 3.

## I/O & Edge-Case Matrix

| Scenario | Input / State | Expected Output / Behavior | Error Handling |
|----------|--------------|---------------------------|----------------|
| Printed seam | `ball.tscn` loaded through the registry | `Visual_Stripe` vertices lie in [0.34, 0.3405] m. The band is uncapped. Each facet clears the sphere. Width 0.024 ± 0.0005 m on the tilted great circle | — |
| Compiled ball | one ball compiled | one collider: Sphere, 0.34 m | — |
| Rearm line | detector, ball returning from x upstream | Basketball (line 0.36 m): 0.355 and 0.35998 m count one pass; 0.36002, 0.365 (the seam control) and 0.4 m count two. Baseball (band reach 0.27 m, line 0.29 m): 0.285 (the sphere-only control) and 0.28998 m count one; 0.29002 and 0.3 m count two | — |
| Belt after a power cut | Conveyor coasting with the ball on it | every tick until the ball leaves the belt it rolls (slip < 0.02 m/s). The coupled law holds over 0.25 s windows | — |
| Bend impact | Basketball dropped into a 45° or 90° bend | rebound within the lift derived from the impact over the derived settle window, then on the wall; sinks ≤ 5 mm; §7 Island Energy holds; exit speed within the drop bounds | — |
| Banded Baseball in a pipe | Baseball rolling down a pipe tilted 10° | the union of sphere and band stays within the bore's 5 mm rolling allowance; it leaves the lower mouth; the band holds the sphere off the wall | — |
| Hollow-enclosure guard | a moving torus with its enclosing solid removed or shrunk | still refused, now shown on the Baseball band | typed guard failure message |

</intent-contract>

## Code Map

- **Review tier: engine.** The art change is data-only. The slice also edits shared test helpers and harness-driven tests across 20 test files, so the Element-Free and Forward-Only layers apply. Single-element repair; no engine source changes.
- **Capability probe:** every capability is present.
  - The generic scene extractor (`tools/BundleElements/SceneGeometryExtractor.cs`) bakes colliders only from `col_` and `CollisionShape3D` nodes.
  - The sphere collider and the speculative sphere contact.
  - The printed-art convention, as proven by `TennisArtTests` and `FaceMarkingTests`.
- **Baseline:** `7fe5f8b4`. Implementer: the lane's implementation subagent (Claude Opus 5.5).
- **Owned scope:**
  - `elements/Ball/ball.tscn`: the stripe changes from a TorusMesh to an uncapped CylinderMesh band (r 0.3402 m, h 0.024 m, 128 segments); the `col_visual_stripe` node is deleted.
  - `CuriousContraptions.tests/BasketballResourceTests.cs`: adds the printed-seam test and removes the torus assertions.
  - `CuriousContraptions.tests/VisibleSolidColliderTests.cs`: the ball row now classes the stripe as a printed marking; the panel and rail cases use the sphere's reach.
  - `CuriousContraptions.tests/CompoundMassAndRollingTests.cs`: drops the `BasketballSeam` feature row; the rearm theory moves to the sphere's 0.36 m line, with a seam control, and gains Baseball rows on its band's 0.29 m line, with a sphere-only control.
  - `CuriousContraptions.tests/HollowElementTests.cs`: one path on the real Run; the LawWorld sphere-control duplicate is deleted; energy through `IslandEnergyEnvelope`; bend bounds derived from the impact; the torus-union oracle moves to a banded-Baseball pipe case.
  - `CuriousContraptions.tests/ConveyorTests.cs`: drops the hop-exclusion oracle; every tick rolls; the law is checked over windows.
  - `CuriousContraptions.tests/TrampolineTests.cs`: the near-rail drop asserts mirror symmetry.
  - `CuriousContraptions.tests/CatalogueIntegrationTests.cs`: the guard's negative controls move to the Baseball band.
  - `CuriousContraptions.tests/DeviceDiscardRetryTests.cs`: r_b is 0.34 m.
  - `CuriousContraptions.tests/JoinedPipeTests.cs`: the clearance uses the sphere radius.
  - Collider counts: `ClearPipeLevelTests`, `PipeBend45Tests`, `PipeBend90Tests`, `PoweredGateTests`, `WorkbenchCapacityTests`, `WorkshopWallTests`, `WorkshopWireTests` and `WorkshopBowlingTests`.
  - Comments: `LampDetectorGuardTests`, `PressurePlateTests` and `LinearPusherTests`.
  - Docs:
    - `docs/design/visual-and-ux-design.md` (§Technical Art Pipeline item 2: surface markings are printed flush with no collider);
    - `docs/design/hollow-sdf-geometry.md` (the dynamic rings/bands row);
    - `docs/planning/elements/CAT-001-ball.md` and `EL-187-basketball.md`;
    - clearance figures in CAT-002, CAT-004, CAT-023, CAT-054, CAT-066, EL-058, EL-071, EL-080, EL-190 and EL-191;
    - round-1 stale planning lines in CAT-016, EL-069, EL-070, EL-072, EL-217, EL-223 and EL-242;
    - the capability citations in EL-077 and EL-091, which now point to the Baseball band.
  - Records: this slice's rows in `sprint-status.yaml`, `TODO.md` and `deferred-work.md`, plus the closing sentence of the airflow self-shadowing note.
  - Historical specs the scope names: a dated "superseded" pointer only, at `spec-10-5-trampoline.md:993` and `spec-engine-hollow-shapes.md:70`, `:81` and `:254`. `_bmad-output/planning-artifacts/epics.md` was grepped for the seam: no line keeps it as a required collider (`:159` is a published record that names no seam), so it is unchanged.

## Tasks & Acceptance

**Acceptance (scope row → test, on real Runs or the real bundle):**

| # | Scope row | Test | Control / boundary |
|---|-----------|------|--------------------|
| A1 | Seam collider removed | `BasketballResourceTests.TheSeamIsPrintedFlushOnTheSphereAndTheBallHasOnlyItsSphereCollider` (single Sphere 0.34 m); `VisibleSolidColliderTests.EverySolidArtPartHasItsColliderAndNoColliderReachesBeyondTheArt(ball)` | a collider without art fails the theory |
| A2 | Seam printed flush, as art only | same `BasketballResourceTests` test: vertices in [r, r + 0.5 mm], facets clear r, uncapped, colour, width, on the tilted great circle | a proud band (> r + 0.5 mm) or a capped band fails |
| A3 | Mass and inertia | unchanged declaration; `WorkshopBowlingTests.BothBallsCompileAsDynamicSpheresWithTheirDeclaredMaterialsAndSolidInertia` (1 kg, one sphere) | — |
| A4 | Seam-dependent tests updated | the rearm theory (0.36 m line, 0.365 m seam control); `ConveyorTests.MidRunPowerCut_…` (rolls every tick); `TrampolineTests.ANearRailDrop…`; `HollowElementTests` (5 cases on the real Run); `VisibleSolidColliderTests` panel and rail cases; `JoinedPipeTests`; collider counts | each keeps its own negative or boundary row; seam controls where the seam changed the outcome |
| A5 | CAT-001 and docs/design | the document edits listed above | — |
| A6 | Baseball band checked | decision 3; the band is unchanged; its collider is exercised by the Baseball rearm rows and `HollowElementTests.ABandedBaseballRollsThroughAPipeWithItsBandInsideTheWall` | the 0.285 m rearm row and the band-carried control fail a sphere-only reach |

## Spec Change Log

All entries: Decided 19 Dec 2026 by implementer under owner delegation.

1. **Seam art.** The seam is an uncapped CylinderMesh band, r 0.3402 m, h 0.024 m, 128 segments, with the old colour and tilt. Rationale: it draws the stripe CAT-001 asserts, 24 mm wide in colour (0.576, 0.294, 0.132) (CAT-001 is the contract for that width and colour, and `BasketballResourceTests` asserts both), while its vertices stay at 0.34041 m, inside the 0.5 mm print bound, and each facet clears the sphere by 0.1 mm (0.3402·cos(π/128) = 0.340098).
2. **Mass and inertia unchanged.** Rationale: the declaration is a constant 1 kg with I = 0.4·m·0.34². The seam never contributed to either.
3. **Baseball band kept as a proud physical band.** Rationale: the owner chose it explicitly, 21–22 November 2026 (`spec-repair-baseball-el-239.md:137`, "one proud band with its own collider"; coordinator decision 36). Its geometry and pose are that contract's decision 4. A declared-physical raised band is not a surface marking, so the flush rule does not reach it (`docs/design/hollow-sdf-geometry.md`, Dynamic rings/bands). Ratified by the coordinator on 19 December 2026 under owner delegation; no owner question is open.
4. **DeviceDiscardRetry warm-store test stays on the Bowling ball.** Only the seam rationale is removed. Rationale: the rig and its tolerances were derived for the Bowling ball. Moving it would be churn outside this ruling.
5. **Historical done specs and audits are not rewritten.** The four spec lines the scope names (`spec-10-5-trampoline.md:993`, `spec-engine-hollow-shapes.md:70/81/254`) each get a dated pointer to this slice; the readiness audits are unchanged. Rationale: AGENTS.md treats historical artifacts as unchanged evidence. The current authorities (docs/design, CAT-001, EL-187 and the tests) state the rule.
6. **HollowElementTests uses one path for the Basketball.** The LawWorld sphere-control duplicate is deleted, and the real harness Run carries the sphere bounds. Rationale: the compiled ball now is that sphere, so the duplicate would be a second path for the same behaviour. The 8,192-sample torus-union oracle moves to the Baseball (review round 1), the remaining ball with a band collider, in `ABandedBaseballRollsThroughAPipeWithItsBandInsideTheWall`.
7. **The bend's bounds are derived from its impact and Physics Core §7 (review round 1).** Energy: the bend and the straight bores read §7 Island Energy through the shared `IslandEnergyEnvelope`, contact from geometry (centre at least Low from the centreline). Sink: no farther than 0.31 m + 5 mm (§7 Temporary Penetration) + the surface error; a dip or slot lets it sink further. Lift-off: the test derives the rebound from the committed state before the impact, with the approach grown by at most v² ÷ 2.4 + g over that tick, pair restitution 0.55 × 0.15 (CAT-001, CAT-050), tangential loss at most 0.3·(1 + e)·approach, and a return pull of at least v_t² ÷ (2.4 + 0.315). The lift v_r² ÷ (2·pull) bounds the ball over the settle window. The solver gates restitution on the approach speed (`SubstepPasses.cs:168`), and the landing at about v_r is above the 0.1 m/s threshold, so the ball bounces once more at e·v_r; the window therefore covers both flights, 2·(1 + e)·v_r ÷ pull. After it, `nearest ≥ Low` (a step, ridge or lost contact lifts it). The test also asserts that e·v_r stays under the threshold, so the third contact does not bounce and the window does settle. The exit-speed bounds are unchanged. Observation, not justification: the bend Run passes the envelope, and its one-tick 0.0089 J/kg rise after the impact is about 7.4 J below the pre-contact reference, the transient §7 permits.
8. **CatalogueIntegration hollow-enclosure negative controls move to the Baseball band**, the remaining moving torus on a ball. Rationale: the guard keeps a real negative case.
9. **Withdrawn (review round 1).** The Trampoline wall mount keeps its base 2.5 cm gap. The base `.04` offset was never refused, so the change and its comment were not needed.

## Review Triage Log

Review is run by the coordinator (independent).

### Round 1 (on `4033e956`, 19 December 2026)

Both reviewers confirmed the product change and its forward-only shape. Every item was accepted and fixed in this batch; "Decided" items were decided by the coordinator under owner delegation.

| # | Finding | Verdict | Action |
|---|---------|---------|--------|
| 1 | Private per-tick energy rule in `HollowElementTests` (bend and straight bores) | Accepted, blocking | `AssertDissipative` deleted. Both read §7 Island Energy through the shared `IslandEnergyEnvelope`, contact from geometry (centre distance ≥ Low). Exit-speed bounds kept. The bend Run passes the envelope: the reference is the pre-contact energy (71.14 J), and the impact drops it to about 63.76 J, so the 0.0089 J/kg one-tick rise after the impact sits about 7.4 J below the reference. It is the transient §7 permits, not an engine defect. |
| 2 | Bend sink bound at 5 % of the radius | Accepted | `farthest ≤ OnWall + 5 mm + SurfaceError` (§7 Temporary Penetration). |
| 3 | Bend lift-off bound and wording | Accepted | The rebound is derived in the test from the committed state before impact: pair restitution 0.55 × 0.15 × the approach speed, against the turn's pull. Its lift bounds the derived settle window; after the window `nearest ≥ Low` (a step, ridge or lost contact). The failure note now names `farthest` for a dip or slot. "Continuous wall attachment" is gone from the docstring. |
| 4 | LawWorld/device divergence (1.7 mm) | Accepted, explained | Probe of the sphere-only bend on both paths: both rebound about 1.7 mm (device min 0.308276 m, LawWorld 0.308343 m). The old control's first post-impact sample fell below Low, so its `touched` flag began after the rebound. It also omitted the ambient loads (no drag). No harness/device mismatch, so no deferred entry. |
| 5 | Multi-collider passage-sensor reach lost its only test | Accepted | Baseball rows in the rearm theory (line 0.29 m; the 0.285 m row fails a sphere-only reach). New `ABandedBaseballRollsThroughAPipeWithItsBandInsideTheWall` restores the union-bore oracle on the Baseball. |
| 6 | Trampoline wall-mount gap change not needed | Accepted | Reverted to `.04f`; false comment removed; decision 9 withdrawn; the historical pointer in `spec-10-5-trampoline.md:993` corrected. |
| 7 | Design rule must state the criterion | Accepted, blocking | `hollow-sdf-geometry.md` (Dynamic rings/bands) and `visual-and-ux-design.md` (§Technical Art Pipeline 2) state it: markings flush with no collider (16 December ruling; 24i); a declared-physical raised band keeps its collider (the Baseball, 21–22 November 2026). |
| 8 | Stale planning lines | Accepted | EL-223 re-derived from the doc: entry centre −0.61 (deck top −0.95 + 0.34), perch 0.442 m; the 0.431 m measured rest is marked as taken on the seam torus, for EL-223's slice to re-measure. CAT-016, EL-069, EL-070, EL-071, EL-072, EL-242, EL-191, EL-217 and CAT-066 updated. CAT-066: the edge clearance is 0.11 m. The face clearance is 0.26 m (0.725 − 0.125 face − 0.34); the review's "about 0.385 m" is measured from the centre plane, not the face. So 0.05 m is under a fifth of 0.26 m. |
| 9 | Baseball rationale | Decided: keep the band | Decision 3 now cites the owner's choice (`spec-repair-baseball-el-239.md:137`, coordinator decision 36) and decision 4 for geometry. The false R6 claim is removed here and from deferred-work. Ratification recorded; owner question closed. |
| 10 | Seam width in decision 1 | Accepted | 24 mm, with CAT-001 named as the width and colour contract. |

### Round 2 (on merged `fd2d5e6b`, 19 December 2026)

The coordinator chose to fix before approval. Fixed in one normal commit on top of the merge.

| # | Finding | Verdict | Action |
|---|---------|---------|--------|
| B1 | `EL-191-wall.md:75` still described the seam | Accepted, blocking | Now the sphere, 0.34 m from its centre: x = 1.61 m, 0.11 m clear of the edge; overlap 1.5 − (1.0 − 0.34) = 0.84 m. EL-191 has no other seam figure. The same sweep found `EL-058-size-grate.md:71` still judging against "the Basketball's band 0.70 m"; it now says both balls' seams are printed, so each one's widest collider is its sphere (its 0.03 m carry interference is unchanged, (0.68 − 0.62) ÷ 2). The remaining band mentions are in readiness audits, which stay unchanged as historical evidence (decision 5). |
| N1 | The bend's impact window starts at the first sample ≥ Low, which clears Low by only about 0.2 mm; a late `touch` would blind the lift and window checks | Accepted | The test asserts that the state before `touch` approaches the wall above the 0.1 m/s threshold and at least as fast as every earlier state. A `touch` that missed the impact lands on the rebound's landing, whose prior state moves outward at about 0.2 m/s while the earlier pre-impact state moved at 2–3 m/s, so the check fails there. A threshold-only guard would not: that landing's prior state (0.19 m/s on the 90° Run) is itself above 0.1 m/s. |
| N2 | Run-log round-1 item 4 said LawWorld's first wall sample was 0.2 µm under Low | Accepted | Corrected to 0.19 mm (0.30999 − 0.309796). |
| — | Records | Accepted | Code Map lists the round-1 docs; `review_loop_iteration: 1`; the sprint-status row states that the coordinator's token published this slice ahead of `engine-drive-source-settlement`. |

### Round 3 (on `e1a1d23f`, 19 December 2026; follow-up commit after publication)

The blind reviewer closed N1 and N2 and rated these two Low with no silent-pass risk. SnapshotApproval was granted on `e1a1d23f`, which was published (Publication receipt below); these fixes follow in one normal commit on it.

| # | Finding | Verdict | Action |
|---|---------|---------|--------|
| G1 | The bend's `touch` was still the first sample at distance ≥ Low, so where the impact fell within a tick decided it: a committed impact state already lifted more than the 10 µm surface error would fail a correct engine (LawWorld shows such a state) | Accepted, Low | `touch` is now defined by velocity: `before` is the committed state with the largest outward speed (the free fall's approach, which every later landing is slower than) and `touch` the sample after it, where the outward velocity reverses. The round-2 guard is deleted as redundant. The lift and settle-window derivation still read that pre-impact state. The third-bounce precondition stays; the derivation needs no separate approach-above-threshold check, because e·approach is a conservative rebound whether or not the approach bounces. |
| G2 | Stale `ball.tscn` citations | Accepted, Low | `EL-058-size-grate.md:71` cites the sphere at `:25`; `EL-077-soccer-ball.md:28` and `EL-091-cannonball.md:30` cite the stripe pose at `:35`. This also closes the informed reviewer's C1. |
| H1 | The peak search ran over the whole sweep, so a fast later landing could move it (blind reviewer on `d22df1f4`, Low; the coordinator closes the loop with it) | Accepted, Low | The search stops at the first sample at the wall line (distance ≥ Low), inclusive, and the test fails with a clear message if no sample reaches it. The search window still holds the impact whatever the tick phase: the device peak stays at read 73 and the LawWorld peak at read 72. Comment corrected: a later landing approaches at about its rebound speed e·v, far slower than the impact. Amended into the round-3 commit. |

## Publication receipt — 19 December 2026

- SnapshotApproval: independent Pass on `e1a1d23f43c5ba5d80d2a32304c9ec8ca0b72a79` (the coordinator, after the informed reviewer's approval and the blind reviewer's closure of N1 and N2; G1 and G2 rated Low with no silent-pass risk and fixed in a follow-up commit).
- Checks on `e1a1d23f` (run log, "Merge with main and review round 2"): compiler proof 0 warnings and errors; full round WorkerAotGuard 17, Coverage 131, BundleElements 332, E2eRunner 374, CuriousContraptions.tests 8,302 = 9,156 passed, 0 failed, `Skipped: 0`; maintainability gate "Coupling dependencies: contract=4673, model=4, intrusive=0; violations=0", PASS; `git diff --check origin/main` clean. Hook 151/151.
- `git ls-remote origin refs/heads/main` before the push returned `4334a00149cdb0367d7cf096a2afcc5fbab35c2a`; `git push origin e1a1d23f…:refs/heads/main` fast-forwarded `4334a001..e1a1d23f`; `git ls-remote origin refs/heads/main` then returned `e1a1d23f43c5ba5d80d2a32304c9ec8ca0b72a79`.
- Remote CI, Pages artifact and deployment unverified (owner, 29 October). Browser qualification stays pending until the post-catalogue E2E phase.
- Follow-up: the round-3 commit (G1, G2, H1) merged with main `5286d0ab` once at the coordinator's publication token; the full round and a narrow approval run on that merged SHA. The slice is done.

## Follow-up publication receipt

- SnapshotApproval: independent Pass on `3490ff09b00d3148a810926007237f6b51a59a83` (the coordinator; no blockers), the merge of the round-3 follow-up `1dbf3e10` (G1, G2, H1) with main `5286d0ab`.
- Checks on `3490ff09` (run log, "Follow-up merge"): compiler proof 0 warnings and errors; full round WorkerAotGuard 17, Coverage 131, BundleElements 332, E2eRunner 374, CuriousContraptions.tests 8,158 = 9,012 passed, 0 failed, `Skipped: 0`; maintainability gate "Coupling dependencies: contract=4673, model=4, intrusive=0; violations=0", PASS; `git diff --check origin/main` clean. Hook 151/151.
- `git ls-remote origin refs/heads/main` before the push returned `5286d0ab6d84201466c0bc5a3233efa330215b1a`; `git push origin 3490ff09…:refs/heads/main` fast-forwarded `5286d0ab..3490ff09`; `git ls-remote origin refs/heads/main` then returned `3490ff09b00d3148a810926007237f6b51a59a83`.
- Remote CI, Pages artifact and deployment unverified (owner, 29 October). Browser qualification stays pending until the post-catalogue E2E phase.

## Verification

**Commands:**
- The compiler-proof capture of `docs/delivery-workflow.md#reproducible-local-verification` (five binlogs). Expected: 0 warnings, 0 errors.
- `dotnet run --file tools/anvil/VerifyPolicy.cs -- --maintainability --project-root .`. Expected: the Coupling summary and both canary PASS lines.
- `git diff --check 7fe5f8b4`. Expected: clean.
- The full solution round with `CSHARP_STATIC_GATE_BINLOGS` and the deferred filter. Expected: 0 failed, Skipped 0. CuriousContraptions.tests drops from 8,288 at baseline by the deleted rows (see the run log).

Results, predictions and identities are in [run-logs/spec-basketball-seam-flush.md](run-logs/spec-basketball-seam-flush.md).
