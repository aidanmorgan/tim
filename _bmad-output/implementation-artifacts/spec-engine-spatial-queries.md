---
title: 'Persistent trees and one query interface for every phase (ENGINE-SPATIAL-QUERIES)'
type: 'refactor'
created: '2026-12-20'
status: 'review'
baseline_revision: 'ebf5d77316795aaef098ee4b0ac8683c0be11553'
review_loop_iteration: 0
followup_review_recommended: false
context:
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
  - '{project-root}/docs/design/physics-core-and-soa.md'
  - '{project-root}/_bmad-output/implementation-artifacts/spec-s6f-shape-pair-tables.md'
warnings: []
deferred: []
---

<a id="spatial-queries-first-planning-step"></a>
## Planning record

- **Planned 20 December 2026** by the implementation owner (launched by the coordinator in worktree `lane-tqc-b`, branch `engine-spatial-queries`) on main `ebf5d773` (S6e published). S6f (shape-pair tables) publishes next, then S6g (mechanical kind tables), then this story. Source: [epics.md, Story ENGINE-SPATIAL-QUERIES](../planning-artifacts/epics.md#story-engine-spatial-queries-persistent-trees-and-one-query-interface-for-every-phase) (its contract, acceptance and deletes are this contract's, not restated); [engine-stories-index](../../docs/planning/elements/readiness/engine-stories-index.md) row 2; batch C rows 1 and the two story texts (`batch-c.md:81`, `:86`), batch H `:87`, `:68`; DOC §3.3, §5.1, canonical pair order (§5.3); requirements PERF-03, PERF-03b, PERF-03d and PERF-18 (spatial-index clauses only).
- **Planning Scoped Pass:** the coordinator's, 20 December 2026, under owner delegation (rulings in the Spec Change Log, entry 2).
- **Preflight:** `VerifyPolicy --bmad-check --route Auto` structural findings 0 (semantic layers: engine tier). Review tier: **engine**.
- **Planning self-check (implementer):** every symbol below was re-read on `ebf5d773`; S6f's file list was read from `design-solver-docs` (`fd8bd173..304c741b`) and S6g's from `git status` in `lane-basketball-seam-flush`. No test is named for `AirflowLineClear` on `ebf5d773` (searched `LineClear`, `LineOfSight`, `Occlud`), so the story's "and its own test" deletes nothing; recorded. Line numbers are anchors on `ebf5d773` only; the Code Map is keyed by symbol because S6f moves the bounds ladder. The engine-stories-index (`:126`) puts guides with story 4, while the story text moves guides here; the story text governs. A rotated plane collider is admitted on `ebf5d773` (`ColliderDeclaration.ValidatePlane` checks only zero lanes; no pose refusal found); re-confirmed on the merged tree because S6f edits the shape rows. Capability probe in the [run log](run-logs/spec-engine-spatial-queries.md#capability-probe).

<intent-contract>

## Intent

**Problem:** One scalar binary tree (`SIM/WorkshopDynamicBvh.cs`) is cleared and refilled with every collider each substep (`PrepareBroadphase`), every dynamic collider fattened by the integration's speed clamp (64 m/s · h + 128 rad/s · reach · h + 0.05 m) whatever its actual speed, with plane bounds that assume +Y, pairs in tree order and a joint scan per pair (`AddCandidatePair`). Every other spatial question scans the scene: guides (dynamic bodies × guides × colliders), compliant surfaces (surfaces × dynamic bodies × colliders, twice a substep), airflow receivers and line of sight (sources × receivers × samples × colliders), chambers (regions × dynamic bodies × colliders, exit clearance colliders²) and gas mass (inventory rows × stores).

**Approach:** A static and a dynamic 4-wide Quad-BVH persist for the admitted world. Candidate pairs have one exact definition (velocity-swept tight boxes) that the trees only accelerate, sorted into the canonical pair order. One internal batched query service (box overlap, region, point containment, ordered segment cast) answers every capability, which consumes only its candidates. Compiled body→collider ranges, a jointed-pair set, a collider→receiver index and a body→gas-store index replace the per-item scans. Every listed scan and the old tree are deleted.

## Boundaries & Constraints

**Always:**
- Every result is independent of tree shape and history: pairs sorted by (min, max) collider handle; box, region and point results by collider handle; crossings by (t entry, collider, feature). Discard, Reset and Load cannot change an answer.
- A candidate is never missed: each cull uses a box that provably contains the exact predicate's support (Decisions D3, D8). Exact predicates are the existing ones (narrowphase, `MaterialQueryWorkspace`, guide test, `OverBed`, `ConicalAirflow.Contains`), unchanged except the line-of-sight grazing band (D11).
- Element-free: every query names geometry, collider handles and body slots only; capability rows (guide, surface, source, receiver, region) are declared data read by their existing code.
- Closed sets are enums (`QueryUser`, `RegionKind`, `CrossingKind`); tables sized from the compiled world; result buffers grow geometrically and are reused; no delegate, closure, LINQ or allocation per query or hit once warm.
- No wire, schema, TypeScript, package or ABI change: the compiled indices are built by the engine from the admitted world it already decodes.

**Never:**
- Residence sensors (`CommitResidence`, ENGINE-SENSOR-VOLUMES); contact-work target lists (`LoadContactWorks`) and trigger, load and integrity rows (ENGINE-CONTACT-OBSERVATIONS); the dense surface × dynamic-body engagement layout (ENGINE-CAPABILITY-INSTANCES); islands or sleeping (ENGINE-ISLANDS-SLEEP); SoA columns (ENGINE-SOA-SIMD).
- A fallback, a second broadphase, a retained scan beside its query, a flag selecting old or new, a test-only member on a production type, hashes, mutants, skips or browser runs.

## I/O & Edge-Case Matrix

E1, E2, E3 and E3b–c call `SpatialIndex` and `SpatialQueries` directly (internal types, visible to the test project), built from a real admitted world and stepped by the production engine; the other rows run Runs. **Oracle note:** the E1–E3 references enumerate every collider with the production tight box and exact predicates, because the defect under test is culling and order, so the reference differs in exactly that cause; E3b's literal surfaces and E4–E10's Runs prove the geometry and behaviour independently.

| Row | Input / State | Expected Output / Behavior | Control / Boundary |
|-----|--------------|---------------------------|----------------|
| E1 | Seeded scenes of all 7 kinds (two parameterisations: 48 colliders in a 2 m cube; 160 colliders in a 6 m × 1 m slab; static and dynamic bodies with random velocities and spins, compound bodies, one disabled collider), stepped one substep | The index's candidate pairs equal, as an ordered list of collider-handle pairs, an all-pairs enumeration of the D3 definition | A pair 0.5 mm inside m_A + m_B is included; 1 mm beyond it, excluded (failure: a narrowphase-reachable pair culled, or the margin inflated) |
| E1b | The same scenes, through a Run | Every contact the production narrowphase makes over all pairs within the margin comes from a candidate pair (no contact is lost to culling) | Control: a static-static and a same-body pair produce nothing |
| E1c | Two jointed boxes overlapping, `Collision` 0 and 1 (prismatic; revolute) | 0: no candidate pair; 1: the pair is a candidate and they contact | Unjointed third box against either is a candidate in both |
| E2 | Seeded scenes; 32 query boxes, 16 box and 16 cylinder regions, 64 points | Each result equals the all-collider reference of its predicate, by handle; region hits carry `Intersecting` or `Unresolved` | A collider 0.3 mm from a region (outside the 0.2 mm separation) is absent; 0.1 mm, present |
| E3 | Seeded scenes; 64 segments | Each cast's crossings (collider, feature, kind, order) equal the all-collider reference sorted by t | A segment starting inside a collider reports entry t = 0 with `StartsInside`; a segment grazing a tube wall 5 µm outside finishes within the step budget |
| E3b | One collider per kind, literal segment | Crossings at the analytic surfaces: sphere r 0.5, x from −1 to 1: [0.25, 0.75]; box; plane (half-space from its point); cylinder; tube radial: two crossings (outer→inner wall each side), axial through the bore: none; frustum wall; torus: two crossings through the ring | Entry within 0.1 mm of the literal: under half the thinnest solid (1/256 m), so a crossing on the wrong wall fails |
| E3c | A batch of 64 casts and each cast alone, then 100 repeated batches | Identical crossings per input; managed bytes allocated over the repeats 0 | Control: the first batch grows the buffer (non-zero) |
| E4 | A static plane tilted 15° about z through the origin; a 0.2 m box (μ 0.5) placed where the surface is 0.5 m above the plane's point; a 0.1 m ball on the same side | Box at rest stays supported: every contact under δ_rest = 1/512 m deep, centre above the plane by its half height ± δ_rest; ball rolls down, centre at r from the plane within 5 mm (Temporary Penetration) | Control: the same box on the +Y bench. On `ebf5d773` the old box (top at the point's height + 0.05 m) excludes the box, which falls |
| E5 | A mixed scene: advance; discard a candidate tick and advance again; and Reset then the same ticks | Discarded-then-advanced equals advanced-alone, and Reset equals a fresh Run: same events in the same order, positions within 1 mm (failure: tree state leaking into pairs, which diverges the motion by centimetres) | Boundary: discard after a tick that reinserted several leaves |
| E5b | R1's 8 × 8 resting grid after 1 s; a ball rolling at 1 m/s | Resting boxes: 0 reinsertions per tick; the ball is reinserted at least once per 0.05 m travelled and never misses its floor pair | A box nudged out of its fat box is reinserted on that substep |
| E6 | A guide over a body whose origin lies 0.15 m outside its only collider; a body outside the guide | First is guided (centring acceleration as today); second untouched | Origin exactly on the guide boundary is guided (closed box, as today) |
| E7 | A ball leaves the bed footprint sideways 0.1 m above it, then re-enters it from the side deeper than the arrival depth; a ball dropped from 1 m over the bed | First stays `Under` and is never pushed; second arrives `OnTop` and rebounds | Control: entering from the side within the arrival depth is `OnTop` |
| E8 | A fan stream: a tube across it (bore along the stream), a wall across it; a receiver ball whose own collider and declared exclusions lie on its segment | Bore: samples reached; wall: blocked; own collider and exclusions do not shadow | Wall moved 0.01 m off the segment: reached |
| E8b | A receiver sample whose segment passes 0.1 mm outside a wall face (inside the old 0.2 mm band), and one whose segment enters the wall 0.1 mm | Intended change (D11): the first is reached (on `ebf5d773` it was blocked); the second is blocked | The receiver's demand counts the first sample and not the second |
| E9 | A seated cannon payload with an obstacle in the muzzle exit path; the obstacle beside the path | `Obstructed`; `Clear` | Obstacle on the frame (excluded as today): `Clear` |
| E10 | A body carrying two gas stores, one venting | Its mass is dry + both stores each tick | Control: a body with one store |
| E11 | R4 (committed here): each capability (guides, compliant surfaces, airflow sources, chambers) at 1 and 4 instances, and residence sensors placed for ENGINE-SENSOR-VOLUMES (present, not asserted: no `QueryUser` of this story counts them); 8 then 64 bodies beside every volume, outside every cull box (outside each cone's box and beside, never above or below, each bed's whole-height prism) | Per-substep collider visits of each counted capability are equal for 8 and 64 outside bodies | Positive control: one body added inside a volume raises that capability's visits by its colliders |
| E12 | R1 8 × 8 after 1 s; R2 over its window, in the same run as the existing R2 guard | R1: exactly 64 box–floor candidate pairs per L3 pass (neighbours stand 0.05 m apart, beyond 2 × 0.004 m); R2: candidate pairs per tick at most the before value measured on the replaced engine | Contacts produced on R1 stay 256 per tick |
| E13 | Every lesson and law scene (full round) | Goals, event kinds, owners and causal order unchanged; positions within the envelope | Predicted difference to check first if a lesson moves: D6's pair order changes which manifold leads a `GroupRigidSupports` group |

</intent-contract>

## Code Map

Baseline `ebf5d773`; S6f's tables are a prerequisite (merge rule under Concurrency). Review tier **engine**. One slice in three task groups that each build and pass; pre-authorised split if review finds it too large: G1 | G2 + G3.

- `CuriousContraptions.Simulation/QuadBvh.cs` (new) -- one 4-wide tree: nodes hold six `Vector128<float>` child bound lanes (min/max x, y, z) and four child links; overlap of four children per node by compare and `ExtractMostSignificantBits`; `Build` (binned SAH), `Insert` (SAH descent, free slot or split of the cheapest child), `Remove` (collapse a one-child node), `Refit`, `Query(box, result buffer)` (D1). Static and dynamic instances.
- `CuriousContraptions.Simulation/SpatialIndex.cs` (new) -- per-collider tight box T, margin m, fat box F and tree membership (D2); `Sync` (D4, D5); per-tick invalidation; candidate pairs into the engine's pair list, sorted; jointed-pair set; body→collider CSR; origin reach R (D10); counters.
- `CuriousContraptions.Simulation/SpatialQueries.cs` (new) -- the batched service (D8): `BoxOverlap`, `Region` (`RegionKind.Box` oriented, `RegionKind.Cylinder`), `Contains`, `SegmentCast`; `QueryResults<T>` (items, per-input start and count); exact tests through `MaterialQueryWorkspace` and the crossing column.
- `CuriousContraptions.Simulation/SegmentCrossings.cs` (new) -- each kind's crossing function of one collider by one segment (D9) and the signed distances, held as columns of S6f's `ShapeRoutes` row (entry 5); no per-kind switch of its own. `WorkshopPhysicsEngine.Spatial.cs` (new) -- the engine's index and query service and the tick decode (trees, gas-store and receiver indices, each compliant surface's engaged bodies), the prism and box candidate helpers.
- `CuriousContraptions.Simulation/ShapeRoutes.cs` (S6f) -- the row gains `Crossings` and `SignedDistance` columns (D9); its `Bounds` column gives the tight box T (D3), and `PlaneBounds` becomes the half-space box (D7). `engine/gpu/ShapeGeometry.cs` (S6f) is read, not edited: its `SurfaceDistance` column serves the finite kinds' signed distance.
- `CuriousContraptions.Simulation/WorkshopPhysicsEngine.cs` -- `PrepareBroadphase` becomes sync plus pair query; `AddCandidatePair` and `_bvh` deleted; `ApplyGuides`, `ApplyCompliantMembranes`, `UpdateCompliantContacts`, `SampleMembrane` (D10); sync calls after `AdvanceGas` and after `IntegrateBodies`. `.RowCapture.cs` -- the refresh-all loop before the broadphase folds into sync. `.Airflow.cs` -- `CollectAirflowBranches`, `GatherSourceBranches` on candidates and one batched cast; `AirflowLineClear` deleted. `.RotaryAirflow.cs` -- LOS through the batch. `.Chambers.cs` -- `EvaluateChambers`, `ChamberOccupancy`, `ContainmentUnresolved`, `BodyRegionOverlap`, `SeatInChamber`, `PayloadExitClearance` (D10). `.Gas.cs` -- `RefreshInventoryMasses` reads the body→store index; the stale comment in `RefreshGasShapes` goes.
- `CuriousContraptions.Simulation/WorkshopConstraintSolver.cs` -- `MaxLinearSpeed`, `MaxAngularSpeed` deleted (only reader is the old fattening). `Rows/SolverDiagnostics.cs` -- `QueryVisits(QueryUser)` per substep and `Reinsertions` per tick (D13).
- `CuriousContraptions.Simulation/WorkshopDynamicBvh.cs` -- deleted, with its `RuntimeSources.props` line; the three new files gain theirs.
- Tests: `CuriousContraptions.tests/SpatialQueryTests.cs` (new; the table below); a test-side tilted-plane helper on `LawScene` (it builds only the bench plane today); R4 joins `RowKernelPerformanceFixtures.cs` as `CapabilityVolumes(instances, outsideBodies)`; E12's R2 assertion joins the existing R2 run in `RowKernelDiagnosticsTests` (one 840-tick run, not two).
- Docs and records: DOC §3.3 item 2 and §5.1 (D12 and the implemented layout); `deferred-work.md` (plane +Y entry and compliant prefilter entry resolved; D12's cone item added); engine-stories-index row 2; this contract, its run log, `sprint-status.yaml` key, `TODO.md` lane line.

**Out of scope, with owners (not scans this story leaves):** `CommitResidence` (sensors × bodies) → ENGINE-SENSOR-VOLUMES, which takes its candidates from `Region`; `LoadContactWorks` target lists and the trigger, load and integrity contact rows → ENGINE-CONTACT-OBSERVATIONS; the S × D engagement table and its per-tick read (D10) → ENGINE-CAPABILITY-INSTANCES. Not spatial: per-body integration, gravity and drag loops; `Open/CloseWorkWindow` bookkeeping; `BindExtrusions` at admission.

### Capability probe

Summary (detail in the run log): present and tested through Runs: contact pairs (every lesson), guides (`IndependentResidenceGuideTests`), compliant bed (`TrampolineTests`), airflow occlusion (`AirflowGeneralityTests.OneOfFourOccludedSamplesRemovesItsOwnQuarterOfDemand`, `FanIntegrationTests.TheFansOwnRingAndPostDoNotShadowItsStream`), chambers (`ChamberOccupancyTests`, `CannonIntegrationTests`), gas mass (`GasCapabilityTests`), pair counters (`RowKernelDiagnosticsTests`). Present, untested: jointed-pair exclusion, discard-then-advance equality, two gas stores on one body, side re-entry under the bed. Narrower: plane bounds (+Y only), pair order (traversal), fattening (fixed speed). Missing: persistent and static trees, 4-wide nodes, region/point/segment queries, crossings, query counters, R4.

### Decisions

Decided 20 December 2026 by implementer under owner delegation:
- **D1 4-wide now, kept simple** (coordinator ruling, 20 December 2026). DOC §5.1 assigns the transposed 4-child layout to this story, so the tree is 4-wide from the start (`Vector128` is already used by the joint solvers). Both trees are built top-down by binned SAH (each node split twice, into four children) at the world's first Advance and at a D4 rebuild. Each sync refits the dynamic tree's changed paths and reinserts a leaf that leaves its fat box: descend to the child whose surface-area increase is least; a node with a free slot takes the leaf, otherwise the chosen child and the leaf become a new two-child node. Rotations are added only if R1 or R2 shows a measured tree-quality problem (the run log records whether they were needed); there is no periodic dynamic rebuild.
- **D2 Membership.** Static tree: colliders of static bodies whose geometry is fixed (no extrusion binding, no gas-shape row). Dynamic tree: every other collider. Both trees hold disabled colliders too, and each user filters participation as its capability defines: pairs, regions, containment and casts skip disabled colliders, while an airflow receiver on a disabled collider still receives, as today (revised 20 December 2026, Spec Change Log entry 4). Static leaves hold their tight boxes; the pair cull grows its static-tree query by the slop, every static margin.
- **D3 One pair definition.** Per collider, T is its tight box and m = |v|h + |ω|·SweepReach·h + 0.004 m (the narrowphase margin; static: 0.004 m). Candidates: (T_A ± m_A) ∩ (T_B ± m_B) ≠ ∅, different bodies, at least one dynamic, body pair not in the jointed set. Because |v_A − v_B| ≤ |v_A| + |v_B|, m_A + m_B ≥ the narrowphase margin 0.004 + relSpeed·h, so every pair the narrowphase can touch is a candidate. The trees cull; the definition decides; the list is sorted (min, max).
- **D4 Fat boxes.** On insertion F = T ± 2m; a leaf is reinserted when T ± m ⊄ F, so a resting body (m = 4 mm) never moves its node and a body reinserts about once per substep of travel. A stale F after a discard is still checked at the next sync, so trees carry no state that Keep or Discard must restore. Each tick's decode compares each collider's tree (D2: static, dynamic or absent) and the static-tree members' T with the stored values; a membership difference rebuilds the trees it touches and a static T difference rebuilds the static tree. Participation is not a membership input (D2).
- **D5 Sync points.** Each substep: after `AdvanceGas` (gas radii; tick start), at L3 after the body loads (the velocities the narrowphase reads), and after `IntegrateBodies` (end-of-substep users: `UpdateCompliantContacts`, the post-loop chambers and clearances). Sync refreshes dynamic-tree colliders; the per-site refresh-all loops are deleted.
- **D6 Canonical outputs.** All query outputs are sorted as in Boundaries, so `AddOwnedManifolds`, `RemoveInternalFeatures` and `GroupRigidSupports` see pairs in canonical order before ENGINE-ROW-KERNEL's point sort. `GroupRigidSupports` keys a group by its first manifold's bodies and materials, so which manifold leads a group follows the new order; the grouped points are sorted by position, so the support is unchanged (E13's predicted check). If a lesson moves for this reason, it is a finding to investigate, never a reason to widen a tolerance; its observable gameplay effect is stated before any change (coordinator ruling, 20 December 2026).
- **D7 Plane bounds.** The AABB of the ±100 m cube around the plane's point intersected with its half-space n·(x − p) ≤ 0, computed per axis in closed form; the static margin adds the slop, so T ± m equals today's box for n = +Y.
- **D8 Query service.** Columns in, `QueryResults<T>` out (one growable item array, per-input start and count); a single query is a batch of one. Cull boxes grow by 2 × `ContactSeparationMetres`, because the material query reports `Intersecting` at 0.2 mm and `Unresolved` only when subdivision exhausts within that separation (`MaterialSweepQuery.Boundaries`). Region hits carry `Intersecting` or `Unresolved`; clear colliders are absent.
- **D9 Crossings.** A crossing is a maximal interval of the segment inside a collider's material, clipped to [0, 1]: collider, `CrossingKind` (`Material` or `Unresolved`), feature (surface index at entry), t entry, t exit, outward normal at entry, starts-inside. Sphere, box (slab), cylinder and plane: closed form. Tube, frustum and torus: a march over the kind row's signed distance (unit Lipschitz), step max(|φ|, 10 µm), each sign change refined by bisection to 10 µm, with a step budget per collider (4,096 evaluations: a graze under the resolution of a wall of curvature radius R costs about 2√(2R/10 µm) + 2√(2R·10 µm)/10 µm, about 1,300 at R = 0.5 m, so 1,024 failed E3's graze row; Spec Change Log entry 4); an exhausted budget emits one `Unresolved` crossing over the unmarched remainder. Hollow bores are not material, so they produce no crossing ([multi-domain simulation](../../docs/design/multi-domain-simulation.md), batched segment cast). A chord shorter than 10 µm can be missed (depth under 0.1 µm for wall curvature radius ≥ 0.1 mm), recorded as the cast's resolution.
- **D10 Users.** Guides: per guide, a box query of its world box grown by R, the largest distance in the world from a dynamic body's origin to its nearest participating collider box (computed in sync; 0 for every delivered target), then the existing test per candidate body and the existing total tie-break. Compliant surfaces: a box query of the footprint (half-extents + `FootprintEdge`) extruded along n across the trees' root bounds, which is `OverBed` at any height. This deliberately departs from batch C's "bounded stroke volume": the arrival rule classifies a sample from above at any height, so the prism is correct at every speed, whereas a stroke volume is correct only once grown by the integration's speed clamp (`ClampVelocity`, about 0.13 m per substep), which would tie the surface's cull to a solver constant (corrected 20 December 2026, Spec Change Log entry 3: the plan said the integration bounds no per-substep travel; `IntegrateBodies` clamps it). R4's guarantee holds for bodies beside the prism. The update visits candidates ∪ the surface's engaged bodies (rows not `Outside`, read from the S × D table at tick decode and maintained in the tick), so a body leaving sideways is reset to `Outside`; force visits candidates with an `OnTop` row. Airflow: per source, a box query of the cone's box grown by the largest receiver sample reach (a sample's local offset, scaled by its collider's extent when normalised, so a sample may lie outside its collider's box), then a compiled collider→receiver index; line of sight is one batched cast per source; rotary captures remain a declared-row loop (rows, not bodies) with their casts in the batch. Chambers: `Region(Cylinder)` per region; exit clearance: a box query of the payload's swept box, then the existing sweep per obstacle. Gas: a compiled body→store index (not spatial). Every per-body `foreach _colliders` filter reads the body→collider range.
- **D11 Line of sight.** Blocked when the cast has a crossing (`Material` or `Unresolved`) of a collider other than the receiver's and the declared exclusions: one rule, an unresolved geometry still blocks as today. The one change: a segment passing within 0.2 mm of a surface without entering it no longer blocks. That band is below any lesson's clearance. An intended behaviour change (coordinator ruling, 20 December 2026), shown by E8b; E13 confirms no lesson depends on it.
- **D12 Cone region.** Receivers are samples, not colliders, so the airflow cone needs only box candidates and its exact per-sample test. A collider-exact cone region is added by its first consumer that needs one (ENGINE-OPTICAL or Story 14.0); DOC §3.3 item 2 and `deferred-work.md` record the owner.
- **D13 Counters.** `QueryUser` {Pairs, Guides, CompliantSurfaces, Airflow, Chambers} counts tree candidates tested (collider visits) and `Reinsertions` counts leaf reinsertions, both per tick: the in-loop chamber evaluation runs before the substep opens and the post-loop chambers after the tick ends, so a per-substep counter would miss them (revised 20 December 2026, entry 4). A per-substep figure is the tick's count over its 4 substeps. Test-interface reads on the existing diagnostics record, never the read model.

### Concurrency

S6f (narrowphase, `ShapeRoutes`, `ShapeGeometry`) publishes first; this story edits its rows. Overlap with S6f: `WorkshopPhysicsEngine.cs` (`PrepareBroadphase`), `ShapeRoutes.cs` (`PlaneBounds`, `Bounds`), `ShapeGeometry.cs` (`Crossings`, `SurfaceDistance`), `WorkshopConstraintSolver.cs` (speed constants), `WorkshopCollisionKernels.cs` (read only: `SweepReach`, `Partner`), `RuntimeSources.props`, `deferred-work.md`, `TODO.md`, `sprint-status.yaml`. Overlap with S6g: `WorkshopPhysicsEngine.cs` (S6g's coordinate-binding table; disjoint hunks), `TODO.md`, `sprint-status.yaml`; S6g's `RowAirflow.cs`, `Supply.cs` and `PhysicsGpuAbi.*` are read, not edited. Order: the new standalone files (`QuadBvh`, `SpatialQueries` without crossings) may be written on the baseline; nothing S6f touches is edited before origin/main contains S6f; then one `git merge --no-commit origin/main` and a hooked commit. If S6g has published by then, that is the one merge; otherwise the publication merge after S6g is the second, at the coordinator's token.

## Tasks & Acceptance

**Execution:**
1. Before-values on the replaced engine (main at the merge point, same session as the after-values): R1 and R2 candidate pairs and contacts per tick, R1/R2 wall clock (harness under `.tools/engine-spatial-queries-evidence/`, 1 warm-up + 5 runs, Debug build).
2. G1: `QuadBvh`, `SpatialIndex`, sync, pairs, jointed set, body ranges, plane bounds, counters, deletions of the old tree, rebuild, fattening and joint scan -- E1, E1b, E1c, E4, E5, E5b, E12.
3. G2: box, region and point queries; guides, compliant surfaces, chambers, exit clearance, gas index -- E2, E6, E7, E9, E10, E11.
4. G3: crossings column, segment cast, airflow receivers and line of sight, rotary casts; `AirflowLineClear` deleted -- E3, E3b, E3c, E8, E11.
5. Docs and records; after-values; maintainability gate; full round; one candidate commit through the hook.

**Acceptance Criteria:**
- AC1: Given each matrix row, when its test in the acceptance-to-test table runs on the candidate, then it passes, and each row's failure note names the defect it excludes.
- AC2: Given the maintainability gate, then violations are 0 and no changed member exceeds max(baseline, threshold).
- AC3: Given the full local round on the candidate, then failed 0 and skipped 0 in every project; the total is the merged basis plus this table's case count, written from the final list.
- AC4: Given R1 and R2, then the asserted counters hold (E12), and the before and after values and wall-clock medians are recorded in this contract with the device, with the epics' must-not-regress comparison (candidate median against the slowest baseline run) computed and its pass or fail stated. Wall clock is recorded, not a required-now gate, by the coordinator's instruction for this story and the owner's [playable-first decision](../../docs/delivery-workflow.md#playable-first), which keeps performance qualification at its named gate.
- AC5: Given the deletion list (D2–D10 and Code Map), when a reviewer searches the candidate, then none of `WorkshopDynamicBvh`, `AirflowLineClear`, `AddCandidatePair`, `MaxLinearSpeed`, `MaxAngularSpeed` or a per-body or per-site `foreach … _colliders` / `_dynamicBodies` scan in the users of D10 remains; the named guard `SpatialCandidatesComeFromTheQueryInterface` asserts it over the listed files.

## Spec Change Log

1. 20 December 2026, first plan.
2. 20 December 2026, coordinator planning Scoped Pass and rulings: D1 simplified (binned SAH build, refit and fat-box reinsertion, rotations only on a measured need, no periodic rebuild); D6 lesson movement is a finding; D10 departure recorded here and in batch C's cross-reference; D11 an intended change with row E8b; D12 accepted; one merge of main, after S6g publishes.
3. 20 December 2026, implementer correction (no acceptance change): the plan said the integration bounds no per-substep travel; `IntegrateBodies` calls `WorkshopConstraintSolver.ClampVelocity` (64 m/s and 128 rad/s, `SpeedClamp`/`SpinClamp`, which stay). D10 keeps the whole-height prism, now justified by correctness at every speed without a solver-constant dependency; the Problem statement now says the old fattening applies the clamp's full reach whatever a body's speed. Batch C's cross-reference and the run log are corrected with it.
4. 20 December 2026, implementer revisions found while implementing (decided by implementer under owner delegation; no acceptance change): D2 trees hold disabled colliders, because an airflow receiver on a disabled collider still receives today and the old receiver loop never read participation; D7 the plane's tight box is its half-space at 0 and the static margin adds the slop; D9 the march budget is 4,096, because 1,024 exhausts on E3's 5 µm tube graze (measured: an `Unresolved` crossing); D10 the airflow cull grows by the largest receiver sample reach (local-position samples may lie outside their collider's box); D13 counters are per tick, because two chamber evaluations run outside an open substep; D4's decode wording follows D2. The D9 budget changes a value the planning Scoped Pass approved, so it is put to the coordinator for acknowledgement. Code Map gains `SegmentCrossings.cs` and `WorkshopPhysicsEngine.Spatial.cs`.
5. 20 December 2026, coordinator acknowledgement of entry 4 (D9's 4,096 budget with the `Unresolved` typed result and one boundary row, E3's 12 m tube graze; D10's whole-height prism with `ClampVelocity` kept) and the post-token integration on main `694124ba` (decided 20 December 2026 by implementer under owner delegation; no acceptance change): S6f's per-kind route is established, so the crossing functions and the signed distance are `Crossings` and `SignedDistance` columns of the `ShapeRoutes` row and `SegmentCrossings` keeps no switch (one route table per enum per layer); the row's `Bounds` column gives the tight box T, which `SpatialIndex` reads, so one bounds route serves the index and the plane box (`ShapeRoutes.PlaneBox`) lives beside it. `OriginReach` and `SceneBounds` live on `SpatialIndex`. Each compliant surface's engaged bodies (rows not `Outside`) are decoded each tick from the S × D table and kept by the update, a nested `BodySet` (membership flags and an ordered list) deduplicating the candidates. The guide and prism culls add the slop, so rounding at a box face cannot drop a body. E7's side exit is a box at 3 m/s, so its exit crosses the 4 mm band above the rest plane within one substep and only the engaged set can reset it (with a ball the band is its radius and the prism would still hold it); E1b's Run form compares a hook-side reference built from the captured colliders with the engine's own candidate count and requires every reached manifold pair in it; E1b's cylinder radii start at 0.07 m, above the cylinder kind's 1/16 m admission floor.

## Review Triage Log

(none yet)

## AC4 evidence (20 December 2026)

Device: Apple M4 Max, 64 GB, macOS (Darwin 27.2.0), .NET SDK 10.0.403, Debug build of `CuriousContraptions.tests`. Harness: `.tools/engine-spatial-queries-evidence/SpatialEvidenceHarness.cs.txt` (not committed), one warm-up and five measured runs; before on main `694124ba` in a temporary worktree, after on the candidate tree, in the same session. The before runs shared the machine with other test runs of this lane for part of their time; the after runs did not.

| Measure | Before (`694124ba`) | After (candidate) |
|---------|---------------------|-------------------|
| R1 tick-120 candidate pairs | 2,440 | 256 |
| R1 tick-120 contacts produced | 256 | 256 |
| R2 candidate pairs per tick (600 measured ticks) | 39,797.65 | 2,765.17 |
| R2 contacts produced per tick | 1,525.19 | 1,525.19 |
| R1 wall clock, runs 1–5 (ms) | 207, 205, 197, 327, 198 | 184, 183, 182, 191, 184 |
| R1 median / slowest (ms) | 205 / 327 | 184 / 191 |
| R2 wall clock, runs 1–5 (ms) | 235,132, 237,386, 262,485, 236,218, 240,211 | 224,839, 223,649, 234,842, 224,488, 225,734 |
| R2 median / slowest (ms) | 237,386 / 262,485 | 224,839 / 234,842 |

Must-not-regress comparison (candidate median against the slowest baseline run): R1 184 ms against 327 ms, **pass**; R2 224,839 ms against 262,485 ms, **pass**. Candidate pairs fall 9.5× on R1 and 14.4× on R2 while contacts are unchanged, so the narrowphase sees the same touching pairs; R2's wall clock is dominated by the solver, so it falls about 5%. E12 asserts R1's 256 candidates and R2's fall. Rotations (D1): not needed; no measured tree-quality problem.

## Design Notes

**Element-free answers.** Behaviour: spatial candidates for every phase. Reusable: one service over collider geometry; later domains cast through it. Declared: capability volumes come from their declared rows; the engine adds no capability data. Execution: L3 and the L2S/L4 users at their existing tick slots (no new slot). Ownership: the engine owns trees and indices for the admitted world; capability code owns its predicate. Generality: no kind, element or capability name in the service. Deleted: the Code Map list. Uncertain: D11's grazing band, D6's group leader and D10's footprint prism for a tilted bed (larger box, same result), all decided by E13.

**A new capability** adds a `QueryUser` value and calls the service; it never iterates colliders or bodies.

## Verification

All dotnet commands export `DOTNET_ROOT=~/.local/share/tim-toolchain/dotnet-10.0.403` and the toolchain `PATH` in the same shell.
- `dotnet build CuriousContraptions.tests` (incremental), then `dotnet test CuriousContraptions.tests --no-build --no-restore --filter FullyQualifiedName~SpatialQueryTests` (scoped).
- `dotnet run --file tools/anvil/VerifyPolicy.cs -- --maintainability --project-root .`
- The full local solution round per [local test authority](../../docs/delivery-workflow.md#local-test-authority), once at the end.

### Acceptance-to-test table

All in `CuriousContraptions.tests/SpatialQueryTests.cs` unless named; case counts filled from the final list.

| Row | Test | Cases |
|-----|------|-------|
| E1 | `SeededMixedScenesMakeExactlyTheAllPairsCandidatesInCanonicalOrder` | 2 |
| E1b | `NoContactOverAllPairsIsLostToCulling` | 2 |
| E1c | `JointedBodiesCollideExactlyWhenTheirJointAllows` | 4 |
| E2 | `BoxRegionAndPointQueriesReturnExactlyTheirReference` | 2 |
| E3 | `SegmentCastCrossingsMatchTheirReferenceInOrder` | 2 |
| E3b | `EachShapeKindsCrossingsSitAtItsAnalyticSurfaces` | 7 |
| E3c | `ABatchOfCastsEqualsTheSingleCastsAndAllocatesNothing` | 1 |
| E4 | `ABoxRestsOnATiltedPlaneAndABallRollsDownIt` | 1 |
| E5 | `DiscardAndResetLeaveTheSameRun` | 2 |
| E5b | `RestingLeavesStayAndMovingLeavesAreReinserted` | 1 |
| E6 | `AGuideCentresABodyWhoseOriginLiesOutsideItsMaterial` | 1 |
| E7 | `ASideExitAboveTheBedReentersUnderAndADropArrivesOnTop` | 1 |
| E8 | `AirflowPassesABoreAndStopsAtAWallButNotAtItsReceiverOrExclusions` | 4 |
| E8b | `ANearMissWithinTheOldBandNoLongerShadowsASample` | 1 |
| E9 | `ExitClearanceSeesOnlyAnObstacleInTheExitPath` | 3 |
| E10 | `ABodyWithTwoGasStoresWeighsItsDryMassPlusBoth` | 2 |
| E11 | `CapabilityWorkIgnoresBodiesOutsideItsVolume` | 4 |
| E12 | `RowKernelDiagnosticsTests`: R1 floor-only candidates; R2 candidates fall, in the existing R2 run | 1 |
| E13 | full round (existing lesson and law tests) | — |
| AC5 | `SpatialCandidatesComeFromTheQueryInterface` (architecture guard) | 1 |
