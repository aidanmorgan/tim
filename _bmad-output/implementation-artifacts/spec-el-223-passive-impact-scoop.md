---
title: 'EL-223 Passive impact scoop: a ball carried up on its own momentum and left on a perch'
type: 'feature'
created: '2026-12-19'
status: 'done'
baseline_revision: 'ff7ccb63'
review_loop_iteration: 0
followup_review_recommended: false
context:
  - '{project-root}/AGENTS.md'
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/docs/planning/elements/EL-223-passive-impact-scoop.md'
warnings: []
deferred: []
---

<intent-contract>

## Intent

**Problem:** [todo-412](../../docs/planning/requirements.md#todo-412) asks for a part where an arriving ball's momentum rotates a shallow hinged cup that carries the same ball upward before release, with no counterweight or boost. No package delivers it, and the coverage reader cannot admit a named package whose ledger entry has no S owner, as EL-223's has none.

**Approach:**
- Deliver `passive_impact_scoop` as declaration data, art and bindings only. A static frame carries a curved guide and two perch rails. One passive limited hinge carries a slick fingered cup.
- The adopted design is card §6's C1 geometry with a slick cup and frame (C2). The card's design probe passed it on this engine.
- Widen the coverage reader by exactly the card's [coverage-reader change](../../docs/planning/elements/EL-223-passive-impact-scoop.md#el-223-coverage-reader). Tests go red first.

## Boundaries & Constraints

**Always:**
- Element-free: no engine, solver, kernel or harness code knows this part. All behaviour comes from its scene colliders, materials, mass frame and hinge data.
- Visible means solid. Every art box has its collider.
- Approved palette: the frame is navy and cream, the guide plates and lips gold, the cup's cyan the Motion colour. Palette order 130 is under Motion.
- Tests run the real production Run through `WorkshopIntegrationHarness`, one test per acceptance row with its control or boundary inline. Each assertion compares a relation or a contract number. Each tolerance names its defect and stays within half the defect gap.
- Forward-only. The reader admits the no-owner case by one rule and refuses each mismatch with a distinct fixed message, as its other refusals do.

**Never:**
- Tuning after the probe. Parameters on the part (the release is fixed, card OD1).
- A Receiver-and-tip release (OD8 moves the release to the perch). P7's elevated-Pipe continuation (it moves to EL-215).
- Changes to 24x's floor (about 0.4 m) or to its arrival (5.5 m/s).
- Hash or byte assertions, skipped tests, mutation runs or browser runs.
- The own-anchor reader case. `todo-412` is co-anchored with `sequence-task-377`, so the rule's first own-anchor slice owns it.

## I/O & Edge-Case Matrix

Scoop pivot at world (0, 3, 0). The rig is card §6's probe rig: a level 1 m Ramp deck whose top is at the lip top, then a 12° Ramp of 3 m and two 25° Ramps of 3.8 m. Speeds are deck speeds. "Entry" is the ball's centre height on the deck. "Rise" is the ball's highest point above entry after the deck read. "Perched" means at rest, with its centre on the rails at least 0.40 m above entry and x in [−0.13, 0.34] in the pivot frame.

| Row | Input / State | Expected | Control / boundary |
|---|---|---|---|
| A1 carry (P1) | Basketball at 5.5 ± 0.2 m/s; a Tennis ball (1 kg, r 0.34) at the same speed | The same body is perched by 8 s after the deck read with its spin at rest (under 0.1 rad/s), and the empty swing is back below 10° | Control: about 0.8 m/s gains no free lift; its rise stays within its arrival kinetic energy ÷ (m g) + 0.05 m (0.097 m), below the perch |
| A2 stall (P2) | Basketball at about 3 m/s | The ball is not carried: its rise stays below 0.30 m | A1's 5.5 m/s is the pair's other bracket. The minimum is not pinned. |
| A3 wrong side (P3) | Arrival into the back, into the side, and 0.5 m off centre in depth, each at 5.5 m/s | Not carried: the rise stays below 0.2 m | Control: a centred front arrival is perched |
| A3b alignment (P3b) | A front arrival at 5.5 m/s, 0.03 m off centre in depth, either side | Perched: inside the ±0.03 m alignment tolerance | Boundary: A3c |
| A3c beyond tolerance (P3c) | A front arrival at 5.5 m/s, 0.05 m off centre in depth, either side | Not perched; the ball at rest wholly in front of the sweep (centre x + r below −0.540 m); the swing settled in its hang at rest; every position finite; no move between ticks over 0.15 m | Boundary row: pins the defined refusal |
| A4 cargo band (P4, OD9) | Tennis ball r 0.425 (wider than the arms' 0.79 m) at 5.5 m/s; r 0.27 | The oversize ball is not carried (rise below 0.2 m); the undersize ball is lifted to the perch height, falls back below its entry and ends clear | Boundary: the supported r 0.34 ball is perched (A1) |
| A5 two balls (P5) | Two Basketballs started 1.5 m apart along the run-up, so they reach the deck about 0.2 s apart | Both bodies keep their identities and are read at every tick; no move between ticks exceeds 0.15 m; every value is finite; the first ball is perched and the trailing ball ends clear | Fixture: the deck reads are 0.1 to 0.6 s apart |
| A6 no energy created (P6, Island Energy) | A Basketball launched in free flight at the cup at 5.5 m/s with its rolling spin | Over 8 s the ball and the swing never hold net energy above their pre-contact state beyond the shared `IslandEnergyEnvelope` | Fixture: the launch ends on the perch |
| A7 lifecycle (P8) | A1's Basketball run, Reset, then a second Run; save and load; a forged save giving the scoop a parameter | After Reset the swing and the ball are back at their authored poses. The second Run perches the ball again. Save and load preserve the instances; the forged save is refused with a typed reason. | — |
| A8 offset centre of mass | An empty scoop, Run for 2 s | The swing hangs in [−4.72°, −1.20°] (the centre-of-mass angle −2.96° ± the friction band 1.76°) and is at rest (under 0.02 rad/s over the last 0.5 s) | Defect: a centre of mass at the pivot or on its axis stays at 0° |
| A9 stall clearing (ruling 1) | Basketball at about 0.8, 2 and 3 m/s | The ball ends clear (farther than 1.142 m + r from the hinge axis, in the hinge plane) and the swing settles in its hang at rest | — |
| A10 stops | A1's 5.5 m/s carry | The swing's peak is 80 ± 0.5° and its least angle −5 ± 0.5° | Defect: a stop removed or moved by a degree |
| C1 reader: no owner | A binding with no Decision line; a ledger with no `Owner **S###**` | Admitted with a null Decision; the decision document is not read | Refused: a Decision line with no owner, an owner with no Decision line, two owners, or a mismatch, each with its own message |

</intent-contract>

## Code Map

- **Review tier: engine.** The slice changes a coverage tool (`tools/Coverage/NamedPackageSources.cs`) and is the first Run to exercise an offset hinge centre of mass. Element-Free and Forward-Only layers apply.
- **Capability probe** (run log, "Planning scout"): every capability is present.
  - Limited passive hinge with stops: `ImpactLeverTests`.
  - Hinge friction torque: `RevoluteHingeFrictionTests`.
  - Moving-body colliders from the scene: `VisibleSolidColliderTests`.
  - Constant mass with a principal frame: the Motor and Clutch hinge bodies.
  - Offset hinge centre of mass: `WorkshopPhysicsCompiler.cs:20` and `RevoluteRows.cs:67-68`. This was present but untested. The probe's empty swing hung at −2.39°, inside the derived band, and A8 now covers it.
  - Zero ports: present.
  - The reader's no-owner admission: missing, and owned by this slice (C1).
- **Baseline:** `ff7ccb63`. Implementer: the lane's implementation subagent (Claude Opus 5.5). Review is run by the coordinator.
- **Owned scope:**
  - `elements/PassiveImpactScoop/`:
    - `PassiveImpactScoop.csproj`;
    - `PassiveImpactScoopElementDeclaration.cs` and its `.uid`;
    - `passive_impact_scoop.tscn` (34 frame colliders, 13 swing colliders, a matching mesh for each);
    - `icon.svg` and `icon.svg.import`.
  - `CuriousContraptions.slnx`: one project line.
  - `CuriousContraptions.tests/ImpactScoopTests.cs`: rows A1–A8.
  - `CuriousContraptions.tests/VisibleSolidColliderTests.cs`: the package's Specs row.
  - Two shared guards the first full round failed on the new package (run log, "Full round 1"):
    - `CuriousContraptions.tests/PackageRuntimeParityTests.cs`, `EveryDerivedCompiledLaneIsItsF32ClosedForm`: a named compound branch beside the Windmill's. The swing's expected tensor is the uniform-density sum of its own compiled boxes about the declared centre of mass, not its first arm box. The boxes' volume-weighted centroid must also match the declared centre of mass.
      - Bounds: 2e-4 kg·m² for the tensor (a dropped principal frame moves an element 4.5e-4) and 1 mm for the centroid. The four-figure declaration rounds within 1e-5 and 5e-5 m.
    - `docs/delivery-workflow.md`, the registration filter: it adds `WorkshopPhysicsLawTests`, the guard round 1 showed a new package Id can trip. The doc's rule is that a guard the filter missed joins it in the same slice.
    - `CuriousContraptions.tests/WorkshopPhysicsLawTests.cs`, the solver-name scan: the package's Id adds the catalogue word "passive", which the solver's generic `ContactWorkEffect.Passive` contains. That exact qualified form becomes a reviewed generic name, as `CaptureLatchPhase.Clear` is, with theory rows on both sides: the qualified form is generic, and a bare `Passive` is still found. No solver code changes.
  - `tools/Coverage/NamedPackageSources.cs` and `tools/Coverage.Tests/CurrentCatalogueTests.cs`: C1.
  - `docs/planning/elements/EL-223-passive-impact-scoop.md`:
    - §1 Status and Related;
    - §2 and §5 rewritten;
    - §3 rows;
    - §6 probe record;
    - the Package source binding section.
  - Records: `named-elements.md` element-223 Backlog, `sprint-status.yaml` `named-el-223`, and `TODO.md` Next.

### Design answers (Decided 19 Dec 2026 by implementer under owner delegation, unless the card fixes them)

1. **Release design:** C3 (review round 1, card §6 [C3](../../docs/planning/elements/EL-223-passive-impact-scoop.md#el-223-c3)): C2's swing and guide, with an open floor (two feet) and a perch of rails whose inner edges stand at |z| 0.29, sloped 5° towards the end plates. A grippy cup locks the ball's opposing spin and keeps 6.4 J; a slick cup keeps the orbit's 11.0 J. A frictionless frame stops a perched ball's spin rolling it back towards the swing.
2. **Perch height:** 0.440 m measured (C3); the floor is 0.40 m (24x).
3. **Hinge initial angle:** 0, as in the card. The swing settles inside its friction band at Run start, so there is no single rest angle to author.
4. **Palette:** ImpactLever's material set; Metadata colour is the Motion cyan. The stale §2 colours are dropped.
5. **Cargo boundary:** the supported r 0.34 ball, as the card's P4 paragraph says. The oversize row is r 0.425 (struck by the arms). The undersize row is r 0.27: with the rails 0.58 m apart, an r 0.30 ball would rest on them, low.
6. **P5 observable:** identity, presence, step and finiteness, plus the first ball perched. "Not moved without contact" has no observable.
7. **Coverage refusals:** distinct fixed `InvalidDataException` messages. "Missing or ambiguous…" becomes "Ambiguous named ledger decision owner.", because absence is now its own case.
8. **Probe drops:** Basketball 2.83 m; Tennis ball 2.49 m (C1's run put it out of band at 5.87 m/s).
9. **A stalled ball leaves the sweep** (replaces C2's answer, Coordinator decision 20 Dec 2026 under owner delegation, ruling 1). It slides out through the gap between the deck's end and the tilting lip and falls through C3's open floor; A9 asserts it ends clear and the swing settles.
10. **Frame material** (ruling 2, decided by implementer): friction 0 on every frame surface, because the catalogue's 0.3 failed the carry and the perch (run log, probe 1). Rolling resistance 0.035, the catalogue Ball's, so a perched Tennis ball (0 of its own) also spins down.
11. **Swing mass** (ruling 8): 0.2 kg, fixed by the card's adopted design ("Swing (0.2 kg, uniform)") and its probe input "exactly as recorded".
12. **Undersize observable** (ruling 3; the deviation was accepted by the coordinator's ruling of 20 Dec 2026, Review Triage Log): the r 0.27 ball never reaches the rails' span. A4 asserts it is lifted to the perch height, falls back below its entry and ends clear, not that it fell between the rails.

### Element-free record (the eight questions of `_bmad/custom/element-free-engine-design.md`)

| Question | Answer |
| --- | --- |
| What behaviour is delivered? | todo-412 (`sequence-task-377`): an arriving ball's momentum swings a passive cup that carries the same ball up onto a fixed perch (A1–A10). |
| What is reusable? | Existing primitives only: a limited passive hinge with friction torque and stops, box colliders on a static and a hinged body, a constant mass frame, contact materials. No new primitive. |
| What is declared? | `PassiveImpactScoopElementDeclaration`: two scene bodies with their materials, one `HingeDeclaration` (−5° to 80°, 0.05 N·m), the swing's constant mass frame; colliders from `passive_impact_scoop.tscn`. |
| How does it execute? | Declaration → `WorkshopPhysicsCompiler` admission → the existing revolute, stop, friction and contact rows → the one kernel → committed body state → the swing binding. No element-specific path. |
| Who owns changes? | The engine's committed state alone; Run/Reset and save/load through the existing generic paths (A7). |
| What proves generality? | The package is declaration data run by the unchanged engine. The engine scans (`TheShippedSolverNamesNoElement`) and A1–A10 on real Runs; no engine file is touched. |
| What is deleted? | Legacy deleted: none. The element is new, with no legacy (card §4). |
| What remains uncertain? | Nothing in the slice. A frame with separate guide and perch materials, which would widen the ±0.03 m alignment tolerance, is deferred to the engine queue ([`#static-frame-per-surface-material`](deferred-work.md#static-frame-per-surface-material)). |

## Tasks & Acceptance

**Execution:**
- `tools/Coverage.Tests/CurrentCatalogueTests.cs`: no-owner admission and the new refusal rows, red first.
- `tools/Coverage/NamedPackageSources.cs`: an optional Decision line, with `Decision` nullable and its body in provenance only when present.
- `docs/planning/elements/EL-223-passive-impact-scoop.md`: the binding section (after C1 is green), the section rewrites and the probe record.
- `elements/PassiveImpactScoop/*` and `CuriousContraptions.slnx`: the package (written).
- `CuriousContraptions.tests/ImpactScoopTests.cs` and the Specs row: A1–A10.
- Records.

**Acceptance (row → test, on real Runs):**

| # | Test | Control / boundary inline |
|---|---|---|
| A1 | `ImpactScoopTests.AFastBallIsCarriedUpOntoThePerch(ball)` | 0.8 m/s control with the arrival-energy lift bound (0.097 m); perched spin at rest |
| A2 | `ImpactScoopTests.BelowTheMinimumEnergyTheBallIsNotCarried` | rise under 0.30 |
| A3 | `ImpactScoopTests.WrongSideAndOffCentreEntriesAreNotCarried(entry)` | A1 is the centred control |
| A3b | `ImpactScoopTests.ASlightlyOffCentreArrivalIsStillPerched(depth)` | ±0.03, the alignment tolerance; A3c is its boundary |
| A3c | `ImpactScoopTests.BeyondTheAlignmentToleranceTheBallIsRefusedClearOfTheSweep(depth)` | ±0.05 boundary row: not perched, at rest in front of the sweep, the swing settled, finite |
| A4 | `ImpactScoopTests.OnlyTheSupportedBallSizeIsPerched` | A1's r 0.34 is the boundary |
| A5 | `ImpactScoopTests.TwoBallsInQuickSuccessionStayPhysical` | — |
| A6 | `ImpactScoopTests.TheCarryCreatesNoEnergy` | free-flight launch; the shared `IslandEnergyEnvelope`; perched fixture guard |
| A7 | `ImpactScoopTests.ResetAndReloadRestoreTheScoop` | forged parameter refused |
| A8 | `ImpactScoopTests.AnEmptySwingHangsWithItsCentreOfMassUnderThePivot` | 0° defect excluded; at rest under 0.02 rad/s |
| A9 | `ImpactScoopTests.AStalledBallLeavesTheSweepAndTheSwingReturnsToItsHang(drop, speed)` | 0.8, 2 and 3 m/s |
| A10 | `ImpactScoopTests.TheHingeStopsBoundTheSwing` | 80 ± 0.5° and −5 ± 0.5° |
| C1 | `CurrentCatalogueTests.NamedDecisionFollowsTheLedgerOwner(mismatch)` and `…ANoOwnerLedgerAdmitsABindingWithoutADecision` | each refusal has its own message, including the missing no-owner marker and a malformed owner token |
| Art | `VisibleSolidColliderTests.EverySolidArtPartHasItsColliderAndNoColliderReachesBeyondTheArt(passive_impact_scoop)` | — |
| Guards | `PackageRuntimeParityTests.EveryDerivedCompiledLaneIsItsF32ClosedForm` (compound branch); `WorkshopPhysicsLawTests.TheGeneralScanFindsElementNamesInsideIdentifiersButNotTheReviewedGenericWords` (`ContactWorkEffect.Passive` / `Passive`) and `TheShippedSolverNamesNoElement` | the bare-word row is the scan's positive control |

## Spec Change Log

- **19 Dec 2026, implementation evidence (run log, "First run" and "Rerun"); no gameplay defect in any case.**
  - A2: the stall's observable is the ball's rise, not the swing's peak. A slick cup lets the swing rise alone (71.9°) once the ball separates.
  - A4: "inside the cup" also caught a ball rolling on the base under a raised cup, and r 0.38 is not carried. The row now asserts not-carried for the oversize ball and takes A1 as its boundary.
  - A5: 0.75 m spacing let the trailing ball push the first. It is now 1.5 m, measured 0.200 s apart.
  - Back arrival: the scoop moves 0.5 m along x so that the deck read precedes the guide.
  - One rise measure: the over-the-scoop rise was −∞ for arrivals that never pass the deck's end.
  - KEEP: thresholds are contract numbers (the 0.40 floor, half of it), none fitted to an observation.
- **20 Dec 2026, review round 1 (Review Triage Log).** Design C2 → C3 (open floor, narrower sloped perch, frame rolling resistance 0.035). A2 renamed, threshold 0.30. A3's front row removed. A3b added. A4's undersize ball is r 0.27, asserted as lifted then fell. A5 asserts the trailing ball's end. A6 replaced by the Island Energy row. A9 and A10 added. A8 asserts rest. Coverage reader: the no-owner marker and the malformed-token refusal. Parity bounds tied to the declaration's rounding.
- **20 Dec 2026, coordinator ruling on the STOP.** A3b keeps ±0.03 m, the alignment tolerance. A3c is added at ±0.05 m as a boundary row with the in-front-of-the-sweep criterion. The I/O matrix now states the current rows. The deferred entry `#static-frame-per-surface-material` is added.

## Review Triage Log

Review round 1 on `eb20e35f`: blind (B) and informed (I) reviewers both Fail; no engine code issue. Rulings are Coordinator decision 20 Dec 2026 under owner delegation.

| Finding | Ruling | Resolution |
| --- | --- | --- |
| B-F1, I-F2: a slow ball jams the scoop open | Change the design by declaration and geometry; a stalled ball leaves the sweep and the swing returns to its hang | Fixed: C3's open floor. A9 at 0.8, 2 and 3 m/s; A5's trailing ball ends clear |
| B-F4: frame friction 0 unexplained | Cup 0; frame 0.3 unless the carry or perch fails, then 0 with per-surface reasons; perched spin reaches rest | Fixed: 0.3 failed both (run log, probe 1); frame 0 with reasons in the declaration and card §2; rolling resistance 0.035; A1 asserts the spin at rest |
| B-F5, B-F3: insecure perch (76° normals); undersize row asserts only `!Perched` | Secure perch with normals well below 76°; off-centre rows at ±0.03 and ±0.05; undersize lifted then fell between the rails | **Fixed by the coordinator's ruling of 20 Dec 2026** (STOP, below). Normals 58.5°. Alignment tolerance ±0.03 m: A3b perches. ±0.05 is the A3c boundary row. Separate guide and perch materials are deferred to [`#static-frame-per-surface-material`](deferred-work.md#static-frame-per-surface-material). Undersize: deviation accepted, as the r 0.27 ball never reaches the rails' span; A4 asserts lifted, fell below entry, ended clear |
| B-F2, I-F5: A6 could not fail | Island Energy row at 5.5 m/s; the arrival-energy bound folds into A1's control | Fixed: A6 `TheCarryCreatesNoEnergy` on a free-flight launch (the Ramp rig counts the ball in contact from tick 1). Its defect is energy created by the carry; A1's 0.8 m/s control bounds the lift by the arrival's energy (0.097 m) |
| B-F6: stops untested | A row that fails if a stop is removed or moved | Fixed: A10 |
| B-F7: A8 samples a moving swing | At rest, with the card's 0.05 N·m cited | Fixed |
| B-F8, I-F9: coverage reader | Zero owners need the marker; malformed token refused; a row for each | Fixed: two new refusals and rows |
| B-F9: 0.2 kg unjustified | Keep if the card fixes it, citing where | Kept: card §6 adopted design, cited in card §2 |
| I-F1 | A2 under 0.33, rename | Fixed: under 0.30, `BelowTheMinimumEnergyTheBallIsNotCarried` |
| I-F3 | Card current | Fixed: history marked; C1 materials annotated; §2 states C3; the side arrival corrected |
| I-F4 | Delete A3's front row | Fixed |
| I-F6 | A4 deck band ±0.2 | Fixed |
| I-F7 | Parity defect statement | Fixed: restated as the defined-interface invariant; bounds from the declaration's rounding (1e-4 m, 3e-5 kg·m²) |
| I-F8 | env.log records HEAD and status | Fixed: the full round's `env.log` records HEAD and `git status` (Verification) |
| I-F10 | Process slips; legacy line; element-free record | Recorded: the element-free record above; legacy deleted: none. Slips: a python3 heredoc wrote a scratch file in round 0 (no project file); Anvil ordering slips: the card's run-log link and the run log's "Full round 2" text in round 0, and in this round the A9 comment written with wording different from the validated text |
| Recheck N1, R2 (Low) | The `PerchFloor` comment says 0.51 up | Fixed: C3's rails rest the ball 0.44 up |
| Recheck N2 (Low) | `Reach` is the in-plane reach, but `Clear` took the 3D distance | Fixed: `Clear` takes the hinge-plane distance √(x² + y²); the test comment and card §5 say the reach is in the hinge plane (3D corners reach about 1.185 m) |
| Recheck N3, R1 (Low) | Card §2 credits depth interleaving for the perch, which C3 moved into the outer fingers' band; OD9's prop | Fixed: §2 states C3's distance clearances (rails within 0.44 m against fingers at 0.72 m or more; end plates above y −0.395 against fingers at x ≈ −0.145 only at y −0.99 or lower; beams above the swing's highest point, 0.339 m); the depth-band line is marked as the C1 and C2 layout; OD9 annotated that the open floor rules the prop out |

**STOP (cut to acceptance, ruling 3's ±0.05 rows), resolved by the coordinator's ruling of 20 Dec 2026.** Three perch geometries were probed (run log):

| Probe | Change | Result |
| --- | --- | --- |
| 1 | Frame friction 0.3 | Centred carry jammed |
| 2 | Friction 0, low 0.38 m rails | All rows pass except ±0.05 |
| 3 | Rails raised and shortened | ±0.03 and ±0.05 both fail |

The tree holds probe 2's geometry, the best of the three.
- **Cause.** The ±0.05 ball fails to crest the guide's top. It rocks from side to side on the guide's two strips (friction 0 never damps it), peaks at (0.43, −0.134), turns back at x 0.378 (the top is at x 0.345), and falls back through the guide and out of the cup's front. No perch can catch a ball that never reaches the perch side.
- **The carry itself is reliable across its band** (probe 5): 5.28 and 5.70 m/s both perch, crossing the top at 1.18 and 1.35 m/s.
- **Routes left:**
  - An upstream change that restores the ±0.05 ball's crest speed:
    - the guide (for example a groove that damps the rocking);
    - the cup, which reopens the swing's mass frame, the parity guard and A8.
  - Guide friction is the measured lever. At 0.3 the centred crest speed was about 2.3 m/s, against 1.3 at 0, but perch friction rolled the perched ball back onto the swing. One static body takes one material (`SceneBodyGeometry`), so separate guide and perch materials need an engine or schema change.
  - A coordinator decision on the ±0.05 rows.
- **Ruling (coordinator, 20 Dec 2026, under owner delegation).**
  - C3 is accepted.
  - The alignment tolerance is ±0.03 m, stated in card §2 and §5: arrivals within ±3 cm of the centre line perch.
  - The ±0.05 rows become the A3c boundary row, which pins the refusal: not perched, the ball at rest in front of the sweep, the swing settled, finite. "In front of the sweep" is a second sufficient no-contact condition, derived from the swing boxes, because the radial Clear cannot hold for a ball resting on the deck 1.115 m from the pivot (run log).
  - Separate guide and perch materials are deferred to [`#static-frame-per-surface-material`](deferred-work.md#static-frame-per-surface-material).
  - The undersize deviation is accepted.
- A3c passes in the scoped run (run log).

## Verification

**Commands:**
- The compiler-proof capture of `docs/delivery-workflow.md#reproducible-local-verification` (five binlogs). Expected: 0 warnings, 0 errors.
- `dotnet run --file tools/anvil/VerifyPolicy.cs -- --maintainability --project-root .`. Expected: the Coupling summary and both canary PASS lines.
- The new-package registration filter (delivery workflow). Expected: all pass.
- `git diff --check ff7ccb63`, with new files intent-added. Expected: clean.
- The full solution round with `CSHARP_STATIC_GATE_BINLOGS`. Expected: 0 failed, Skipped 0, with counts above the baseline (CuriousContraptions.tests 8,177; total 9,031) by the new rows.

Results, predictions and identities are in [run-logs/spec-el-223-passive-impact-scoop.md](run-logs/spec-el-223-passive-impact-scoop.md).

**Results (20 December 2026, full round 5 on `a819b309`: the merge `a9917323` with main `fd8bd173`, plus the recheck Lows; raw output in the worktree's `.tools/el-223-evidence/`):**
- **Identity:** `env5.log` records HEAD `a819b309cd089bb97f8d5b2206a6ae9c21d8d4ba` and an empty `git status --short`. The merge and the recheck commit each ran through the pre-commit hook (`merge-hook.log`, `recheck-hook.log`).
- **Compiler-proof capture:** five binlogs, 0 warnings and 0 errors (`round5.log`).
- **Maintainability gate:** violations 0 and both canaries PASS. Coupling dependencies: contract 4705, model 4, intrusive 0.
- **Registration filter:** 1,060 passed, 0 failed, Skipped 0. By project: WorkerAotGuard 17, Coverage 87, BundleElements 208, E2eRunner 97, CuriousContraptions 651.
- **`git diff --check origin/main`:** clean (`diff-check-main.log`).
- **Full round 5:** 9,056 passed, 0 failed, Skipped 0, as predicted from main's 8,172 and 9,026 plus this slice's +24 and +30. By project: WorkerAotGuard 17, Coverage 135, BundleElements 334, E2eRunner 374, CuriousContraptions 8,196. Every test from main passes on the merged tree.
- These results were added after the round by a documents-only commit.

**Results (20 December 2026, full round 4 on `895263c0`; raw output in the worktree's `.tools/el-223-evidence/`):**
- **Identity:** `env4.log` records HEAD `895263c0ce081c75c29397594123e7908e1ba5a5` and an empty `git status --short`. The amend ran through the pre-commit hook (`commit-hook3.log`).
- **Compiler-proof capture:** five binlogs (`playtest`, `solution`, `web`, `check-staged-tests`, `verify-policy`) in one `CSHARP_STATIC_GATE_BINLOGS` directory. 0 warnings and 0 errors (`round4.log`).
- **Maintainability gate:** violations 0 and both canaries PASS. Coupling dependencies: contract 4705, model 4, intrusive 0.
- **Registration filter, with `WorkshopPhysicsLawTests`:** 1,060 passed, 0 failed, Skipped 0. By project: WorkerAotGuard 17, Coverage 87, BundleElements 208, E2eRunner 97, CuriousContraptions 651.
- **`git diff --check ff7ccb63`:** clean (`diff-check3.log`).
- **Full round 4:** 9,061 passed, 0 failed, Skipped 0, each project's count as predicted in the run log. By project: WorkerAotGuard 17, Coverage 135, BundleElements 334, E2eRunner 374, CuriousContraptions 8,201. Against the baseline of 9,031 total and 8,177 CuriousContraptions, that is +30 and +24.
- **Earlier rounds.** Round 1 failed two shared guards on the new package. Round 2 passed with a parity branch that compared the declaration with itself, since replaced by the compound oracle. Round 3 passed 9,052 on `eb20e35f`, before review round 1. The run log records each.
- These results and the run log's round 4 section were added after the round by a documents-only amend.

## Publication receipt — 20 December 2026

- SnapshotApproval Pass on `8dffd37c19d84c91128f03901cefe25dce664cc7` (independent informed reviewer, relayed by the coordinator, 20 December 2026). It is the records commit on `a819b309` (the recheck Lows) on merge `a9917323` (parents `7b160f0e` and origin/main `fd8bd173`).
- `git ls-remote origin main` before the push: `fd8bd1734d1532b5fccf2f248b125711d5c55ff3`; `git merge-base --is-ancestor fd8bd173 8dffd37c`: true. `git push origin 8dffd37c19d84c91128f03901cefe25dce664cc7:refs/heads/main`: `fd8bd173..8dffd37c`, a fast-forward. `git ls-remote origin main` after: `8dffd37c19d84c91128f03901cefe25dce664cc7`.
- Full local round 5 on `a819b309`, recorded on `8dffd37c` (evidence `.tools/el-223-evidence/round5.log`; `env5.log` HEAD `a819b309`, `git status --short` empty): WorkerAotGuard 17, Coverage 135, BundleElements 334, E2eRunner 374, `CuriousContraptions.tests` 8,196 = 9,056; 0 failed, `Skipped: 0` in every project. The five compiler-log builds 0 warnings, 0 errors; maintainability gate PASS, violations 0; registration filter 1,060 passed; `git diff --check origin/main` clean.
- Hook totals: the merge `a9917323`, the recheck commit `a819b309` and the records commit `8dffd37c` each passed the hook's scoped tests, 151/151, `Skipped: 0`.
- Remote build, Pages artifact and deployment are unverified (owner instruction, 29 October 2026: no CI wait). Browser and release qualification are pending until the post-catalogue E2E phase.
