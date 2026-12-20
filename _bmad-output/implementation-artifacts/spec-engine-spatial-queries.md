---
title: 'Persistent trees and one query interface for every phase (ENGINE-SPATIAL-QUERIES)'
type: 'refactor'
created: '2026-12-20'
status: 'done'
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

**Approach:** A static and a dynamic 4-wide Quad-BVH persist for the admitted world. Candidate pairs have one exact definition (velocity-swept tight boxes) that the trees only accelerate, sorted into the canonical pair order. One internal batched query service (region, point containment and ordered segment cast, over the index's one box query) answers every capability, which consumes only its candidates. Compiled body→collider ranges, a jointed-pair set, a collider→receiver index and a body→gas-store index replace the per-item scans. Every listed scan and the old tree are deleted.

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
| E2 | Seeded scenes; 32 query boxes, 16 box and 16 cylinder regions | The one box query (`SpatialIndex.Overlapping`) equals the all-collider tight-box reference, enabled or disabled, by handle; each region result equals the all-collider material reference (region as the swept side), hits carrying `Intersecting` or `Unresolved`; for every finite kind the region-first and collider-first answers agree; 64 points' containment through the trees equals the all-enabled-collider signed-distance answer (cull control) | A collider 0.3 mm from a region (outside the 0.2 mm separation) is absent; 0.1 mm, present; the disabled collider is found at its own box, and no point query finds it |
| E2e | One collider of each kind (the E3b geometry); one batch of points per kind | Each point's own range holds the collider exactly when the point is in its analytic material: well inside and well outside, and 1 mm either side of a surface | Hollow kinds: points in the bore are outside; tube, torus and frustum inner surface 1 mm either side |
| E2b | D2's static-tree exclusions: an extrusion-bound collider following its joint's B; a gas-shape sphere (marked moving) whose radius grows; a body switching static → dynamic → static across decodes | After each move the box query finds the collider at its new extent; while dynamic the switching body's pair with a static post is the candidate, static again it is not | Control: the same gas sphere unmarked keeps its decode box and is missed |
| E2c | One index, and one engine, reused with a world of fewer collider slots | Pairs and the box query see only the smaller world; the reused engine's per-tick candidate pairs and airflow visits equal a fresh engine's and its receiver ends within 1 mm (failure: ghost colliders from the larger world) | Precondition: the larger world's extra slots made pairs and visits |
| E2d | Eight touching sphere pairs and one sphere whose pose is NaN, from the decode and from a sync | The eight pairs exactly; the box query finds the sixteen healthy spheres and not the NaN one (failure: a NaN box poisoning its ancestors and hiding its siblings) | Control: finite again, it returns with its ninth pair |
| E3 | Seeded scenes; 64 segments | Each cast's crossings (collider, feature, kind, order) equal the all-collider reference sorted by t | A segment starting inside a collider reports entry t = 0 with `StartsInside`; a segment grazing a tube wall 5 µm outside finishes within the step budget; a zero-length segment inside a box crosses it as [0, 0] starting inside, and outside it or in a tube's bore crosses nothing |
| E3b | One collider per kind, literal segment | Crossings at the analytic surfaces: sphere r 0.5, x from −1 to 1: [0.25, 0.75]; box; plane (half-space from its point); cylinder; tube radial: two crossings (outer→inner wall each side), axial through the bore: none; frustum wall; torus: two crossings through the ring | Entry within 0.1 mm of the literal: under half the thinnest solid (1/256 m), so a crossing on the wrong wall fails |
| E3d | Every box face (six) and both cylinder caps, a segment along each face's inward normal through the centre | Entry at the face within 0.1 mm, the face's feature (box 2 × axis + 0 for the + face, 1 for the − face; cylinder caps 1 top, 2 bottom) and its outward normal within 0.001 | Exit at the opposite face within 0.1 mm |
| E3c | A batch of 64 casts and each cast alone, then 100 repeated batches | Identical crossings per input; managed bytes allocated over the repeats 0 | Control: the first batch grows the buffer (non-zero) |
| E3e | A batch of 64 points and each point alone, then 100 repeated batches | Identical containment per input; managed bytes allocated over the repeats 0 | Control: the first batch grows the buffer (non-zero); some point is contained |
| E4 | A static plane tilted 15° about z through the origin; a 0.2 m box (μ 0.5) placed where the surface is 0.5 m above the plane's point; a 0.1 m ball on the same side | Box at rest stays supported: every contact under δ_rest = 1/512 m deep, centre above the plane by its half height ± δ_rest; ball rolls down, centre at r from the plane within 5 mm (Temporary Penetration) | Control: the same box on the +Y bench. On `ebf5d773` the old box (top at the point's height + 0.05 m) excludes the box, which falls |
| E5 | A mixed scene (balls rolling into a static wall that carries a contact work, a head-on pair, a fan and its receiver, a finite-work chamber released at tick 30): discard a candidate tick at ticks 30 and 60 and advance again; and the same engine restarted from the admitted world (a reset that keeps the engine) | Every tick, the decoded chamber region (phase, occupancy, candidate, departing), the actuator's count, last result and payload, and the contact-work occurrences (kinds and event order) equal the plain run's; the fan's work within 1 %; every body within 1 mm at the end (failure: tree or query state leaking across a discard or reset, which changes an occupancy, an event or a push) | Boundary: each discard follows a tick that reinserted at least two leaves, and the release tick is the one discarded; preconditions: the phase changes, the contact work pays, the fan works |
| E5b | R1's 8 × 8 resting grid after 1 s; a ball rolling at 1 m/s | Resting boxes: 0 reinsertions per tick; the ball is reinserted at least once per 0.05 m travelled and never misses its floor pair | A box nudged out of its fat box is reinserted on that substep |
| E6 | A guide over a body whose origin lies 0.15 m outside its only collider; a body outside the guide | First is guided (centring acceleration as today); second untouched | Origin exactly on the guide boundary is guided (closed box, as today) |
| E7 | A ball leaves the bed footprint sideways 0.1 m above it, then re-enters it from the side deeper than the arrival depth; a ball dropped from 1 m over the bed | First stays `Under` and is never pushed; second arrives `OnTop` and rebounds | Control: entering from the side within the arrival depth is `OnTop` |
| E8 | A fan stream: a tube across it (bore along the stream), a wall across it; a receiver ball whose own collider and declared exclusions lie on its segment | Bore: samples reached; wall: blocked; own collider and exclusions do not shadow | Wall moved 0.01 m off the segment: reached |
| E8b | A receiver sample whose segment passes 0.1 mm outside a wall face (inside the old 0.2 mm band), and one whose segment enters the wall 0.1 mm | Intended change (D11): the first is reached (on `ebf5d773` it was blocked); the second is blocked | The receiver's demand counts the first sample and not the second |
| E9 | A seated cannon payload with an obstacle in the muzzle exit path; the obstacle beside the path | `Obstructed`; `Clear` | Obstacle on the frame (excluded as today): `Clear` |
| E10 | A body carrying two gas stores, one venting | Its mass is dry + both stores each tick | Control: a body with one store |
| E11 | R4 (committed here): each capability (guides, compliant surfaces, airflow sources, chambers) at 1 and 4 instances, and residence sensors placed for ENGINE-SENSOR-VOLUMES (present, not asserted: no `QueryUser` of this story counts them); 8 then 64 bodies beside every volume, outside every cull box (outside each cone's box and beside, never above or below, each bed's whole-height prism), each an airflow receiver | Per-tick visits of each counted capability (tree candidates tested, plus the bodies a guide tests and the receivers an airflow source tests) are equal for 8 and 64 outside bodies (failure: a scan over every body, collider or receiver) | Positive control: one body added inside a volume raises that capability's visits by its colliders |
| E12 | R1 8 × 8 after 1 s; R2 over its window, in the same run as the existing R2 guard | R1: exactly 64 box–floor candidate pairs per L3 pass (neighbours stand 0.05 m apart, beyond 2 × 0.004 m); R2: on the first substep of every 60th measured tick, L3's candidate pairs equal the D3 definition evaluated over every collider pair at the engine's own poses and velocities (no fattening beyond each collider's motion, no pair lost) | Contacts produced on R1 stay 256 per tick |
| E13 | Every lesson and law scene (full round) | Goals, event kinds, owners and causal order unchanged; positions within the envelope | Predicted difference to check first if a lesson moves: D6's pair order changes which manifold leads a `GroupRigidSupports` group |

</intent-contract>

## Code Map

Baseline `ebf5d773`; S6f's tables are a prerequisite (merge rule under Concurrency). Review tier **engine**. One slice in three task groups that each build and pass; pre-authorised split if review finds it too large: G1 | G2 + G3.

- `CuriousContraptions.Simulation/QuadBvh.cs` (new) -- one 4-wide tree: nodes hold six `Vector128<float>` child bound lanes (min/max x, y, z) and four child links; overlap of four children per node by compare and `ExtractMostSignificantBits`; `Build` (binned SAH), `Insert` (SAH descent, free slot or split of the cheapest child), `Remove` (collapse a one-child node), `Refit`, `Query(box, result buffer)` (D1). Static and dynamic instances.
- `CuriousContraptions.Simulation/SpatialIndex.cs` (new) -- per-collider tight box T, margin m, fat box F and tree membership (D2); `Sync` (D4, D5), which also takes the origin reach R and the declared sample reaches (D10); per-tick invalidation over the previous and current slot counts; non-finite leaves kept out (D2); candidate pairs into the engine's pair list, sorted; the one box query `Overlapping` (D8); jointed-pair set; body→collider CSR; counters.
- `CuriousContraptions.Simulation/SpatialQueries.cs` (new) -- the batched service (D8): `Region` (`RegionKind.Box` oriented, `RegionKind.Cylinder`), `Contains`, `SegmentCast`; `QueryResults<T>` (items, per-input start and count); exact tests through `MaterialQueryWorkspace` and the crossing column.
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
- **D2 Membership.** Static tree: colliders of static bodies whose geometry is fixed (no extrusion binding, no gas-shape row). Dynamic tree: every other collider. Both trees hold disabled colliders too, and each user filters participation as its capability defines: pairs, regions and casts skip disabled colliders, while an airflow receiver on a disabled collider still receives, as today (revised 20 December 2026, Spec Change Log entry 4). Static leaves hold their tight boxes; the pair cull grows its static-tree query by the slop, every static margin. A collider whose tight box or margin is not finite is kept out of its tree until it is finite again (it then has no pairs and no query finds it), so one non-finite pose cannot poison an ancestor box and hide its siblings; the integration already restores a non-finite pose, so this is a guard (entry 6).
- **D3 One pair definition.** Per collider, T is its tight box and m = |v|h + |ω|·SweepReach·h + 0.004 m (the narrowphase margin; static: 0.004 m). Candidates: (T_A ± m_A) ∩ (T_B ± m_B) ≠ ∅, different bodies, at least one dynamic, body pair not in the jointed set. Because |v_A − v_B| ≤ |v_A| + |v_B|, m_A + m_B ≥ the narrowphase margin 0.004 + relSpeed·h, so every pair the narrowphase can touch is a candidate. The trees cull; the definition decides; the list is sorted (min, max).
- **D4 Fat boxes.** On insertion F = T ± 2m; a leaf is reinserted when T ± m ⊄ F, so a resting body (m = 4 mm) never moves its node and a body reinserts about once per substep of travel. A stale F after a discard is still checked at the next sync, so trees carry no state that Keep or Discard must restore. Each tick's decode compares each collider's tree (D2: static, dynamic or absent) and the static-tree members' T with the stored values; a membership difference rebuilds the trees it touches and a static T difference rebuilds the static tree. Participation is not a membership input (D2). The decode compares and clears every slot the current or the previous tick used, so a world with fewer slots leaves no collider of the larger one in either tree (entry 6).
- **D5 Sync points.** Three unconditional syncs each substep: (1) at the substep head, right after `AdvanceGas` (after the tick's decode at substep 0, and the gas radii), before every query of the head: chamber phases, the finite-work admission's exit clearance, guides, compliant force and airflow candidates; (2) at L3, after the body loads and the airflow step (the velocities the narrowphase reads), before the pairs; (3) after `IntegrateBodies` (end-of-substep users: `UpdateCompliantContacts`, and, after the last substep, the post-loop chambers and clearances, since nothing after the integration moves a pose). No user syncs for itself: the chamber evaluation's own sync and the sync before the body loads are deleted, so exit clearance at admission no longer depends on chambers having synced first (entry 6). Sync refreshes dynamic-tree colliders and takes R and the sample reaches (D10); the per-site refresh-all loops are deleted.
- **D6 Canonical outputs.** All query outputs are sorted as in Boundaries, so `AddOwnedManifolds`, `RemoveInternalFeatures` and `GroupRigidSupports` see pairs in canonical order before ENGINE-ROW-KERNEL's point sort. `GroupRigidSupports` keys a group by its first manifold's bodies and materials, so which manifold leads a group follows the new order; the grouped points are sorted by position, so the support is unchanged (E13's predicted check). If a lesson moves for this reason, it is a finding to investigate, never a reason to widen a tolerance; its observable gameplay effect is stated before any change (coordinator ruling, 20 December 2026).
- **D7 Plane bounds.** The AABB of the ±100 m cube around the plane's point intersected with its half-space n·(x − p) ≤ 0, computed per axis in closed form; the static margin adds the slop, so T ± m equals today's box for n = +Y.
- **D8 Query service.** The service holds the batched queries, `Region`, `Contains` and `SegmentCast`: columns in, `QueryResults<T>` out (one growable item array, per-input start and count); a single query is a batch of one. The box query is not batched and has one entry point, `SpatialIndex.Overlapping`: one box per call, appending every collider in the trees whose tight box overlaps, enabled or not, in ascending order to a list its caller passes in and reuses. Point containment returns, per point, every enabled collider whose closed material holds it, by its kind's `ShapeRoutes` signed distance (at most zero; a hollow kind's bore is outside), through the same tree cull; the zero-length cast (an airflow sample on its source's axis) reads the same signed distance (entry 7). The region is the swept side of the material query at zero translation for every collider kind: a region is always finite, the query refuses only a plane as the swept side, and at zero translation it tests both sides' boundaries, so the order does not change the answer (E2 checks it) and there is no kind branch (entry 6). Cull boxes grow by 2 × `ContactSeparationMetres`, because the material query reports `Intersecting` at 0.2 mm and `Unresolved` only when subdivision exhausts within that separation (`MaterialSweepQuery.Boundaries`). Region hits carry `Intersecting` or `Unresolved`; clear colliders are absent.
- **D9 Crossings.** A crossing is a maximal interval of the segment inside a collider's material, clipped to [0, 1]: collider, `CrossingKind` (`Material` or `Unresolved`), feature (surface index at entry), t entry, t exit, outward normal at entry, starts-inside. Sphere, box (slab), cylinder and plane: closed form. Tube, frustum and torus: a march over the kind row's signed distance (unit Lipschitz), step max(|φ|, 10 µm), each sign change refined by bisection to 10 µm, with a step budget per collider (4,096 evaluations: a graze under the resolution of a wall of curvature radius R costs about 2√(2R/10 µm) + 2√(2R·10 µm)/10 µm, about 1,300 at R = 0.5 m, so 1,024 failed E3's graze row; Spec Change Log entry 4); an exhausted budget emits one `Unresolved` crossing over the unmarched remainder. Hollow bores are not material, so they produce no crossing ([multi-domain simulation](../../docs/design/multi-domain-simulation.md), batched segment cast). A chord shorter than 10 µm can be missed (depth under 0.1 µm for wall curvature radius ≥ 0.1 mm), recorded as the cast's resolution.
- **D10 Users.** Guides: per guide, a box query of its world box grown by R, the largest distance in the world from a dynamic body's origin to its nearest participating collider box (computed in sync; 0 for every delivered target), then the existing test per candidate body and the existing total tie-break. Compliant surfaces: a box query of the footprint (half-extents + `FootprintEdge`) extruded along n across the trees' root bounds, which is `OverBed` at any height. This deliberately departs from batch C's "bounded stroke volume": the arrival rule classifies a sample from above at any height, so the prism is correct at every speed, whereas a stroke volume is correct only once grown by the integration's speed clamp (`ClampVelocity`, about 0.13 m per substep), which would tie the surface's cull to a solver constant (corrected 20 December 2026, Spec Change Log entry 3: the plan said the integration bounds no per-substep travel; `IntegrateBodies` clamps it). R4's guarantee holds for bodies beside the prism. The update visits candidates ∪ the surface's engaged bodies (rows not `Outside`, read from the S × D table at tick decode and maintained in the tick), so a body leaving sideways is reset to `Outside`; force visits candidates with an `OnTop` row. Airflow: per source, a box query of the cone's box grown by the largest declared sample reach, then each candidate collider's own sample reach and a compiled collider→receiver index. Each receiver declares its longest sample offset to the index at decode (a fixed length, or one scaled by its collider's extent when its samples are normalised, so a sample may lie outside its collider's box); the index keeps each collider's reach and the largest current at each sync, so no substep walks every receiver (entry 6); line of sight is one batched cast per source; rotary captures remain a declared-row loop (rows, not bodies) with their casts in the batch. Chambers: `Region(Cylinder)` per region; exit clearance: a box query of the payload's swept box, then the existing sweep per obstacle. Gas: a compiled body→store index (not spatial). Every per-body `foreach _colliders` filter reads the body→collider range.
- **D11 Line of sight.** Blocked when the cast has a crossing (`Material` or `Unresolved`) of a collider other than the receiver's and the declared exclusions: one rule, an unresolved geometry still blocks as today. The one change: a segment passing within 0.2 mm of a surface without entering it no longer blocks. That band is below any lesson's clearance. An intended behaviour change (coordinator ruling, 20 December 2026), shown by E8b; E13 confirms no lesson depends on it.
- **D12 Cone region.** Receivers are samples, not colliders, so the airflow cone needs only box candidates and its exact per-sample test. A collider-exact cone region is added by its first consumer that needs one (ENGINE-OPTICAL or Story 14.0); DOC §3.3 item 2 and `deferred-work.md` record the owner.
- **D13 Counters.** `QueryUser` {Pairs, Guides, CompliantSurfaces, Airflow, Chambers} counts tree candidates tested (collider visits) and `Reinsertions` counts leaf reinsertions, both per tick: the in-loop chamber evaluation runs before the substep opens and the post-loop chambers after the tick ends, so a per-substep counter would miss them (revised 20 December 2026, entry 4). A per-substep figure is the tick's count over its 4 substeps. A guide's visits also count each candidate body it tests, and an airflow source's each receiver it tests, so the work done per candidate is counted with the cull (entry 6). Test-interface reads on the existing diagnostics record, never the read model.

### Concurrency

S6f (narrowphase, `ShapeRoutes`, `ShapeGeometry`) publishes first; this story edits its rows. Overlap with S6f: `WorkshopPhysicsEngine.cs` (`PrepareBroadphase`), `ShapeRoutes.cs` (`PlaneBounds`, `Bounds`), `ShapeGeometry.cs` (`Crossings`, `SurfaceDistance`), `WorkshopConstraintSolver.cs` (speed constants), `WorkshopCollisionKernels.cs` (read only: `SweepReach`, `Partner`), `RuntimeSources.props`, `deferred-work.md`, `TODO.md`, `sprint-status.yaml`. Overlap with S6g: `WorkshopPhysicsEngine.cs` (S6g's coordinate-binding table; disjoint hunks), `TODO.md`, `sprint-status.yaml`; S6g's `RowAirflow.cs`, `Supply.cs` and `PhysicsGpuAbi.*` are read, not edited. Order: the new standalone files (`QuadBvh`, `SpatialQueries` without crossings) may be written on the baseline; nothing S6f touches is edited before origin/main contains S6f; then one `git merge --no-commit origin/main` and a hooked commit. If S6g has published by then, that is the one merge; otherwise the publication merge after S6g is the second, at the coordinator's token.

## Tasks & Acceptance

**Execution:**
1. Before-values on the replaced engine (main at the merge point, same session as the after-values): R1 and R2 candidate pairs and contacts per tick, R1/R2 wall clock (harness under `.tools/engine-spatial-queries-evidence/`, 1 warm-up + 5 runs, Debug build).
2. G1: `QuadBvh`, `SpatialIndex`, sync, pairs, jointed set, body ranges, plane bounds, counters, deletions of the old tree, rebuild, fattening and joint scan -- E1, E1b, E1c, E4, E5, E5b, E12.
3. G2: box, region and point queries; guides, compliant surfaces, chambers, exit clearance, gas index -- E2, E2b, E2c, E2d, E2e, E6, E7, E9, E10, E11.
4. G3: crossings column, segment cast, airflow receivers and line of sight, rotary casts; `AirflowLineClear` deleted -- E3, E3b, E3c, E8, E11.
5. Docs and records; after-values; maintainability gate; full round; one candidate commit through the hook.

**Acceptance Criteria:**
- AC1: Given each matrix row, when its test in the acceptance-to-test table runs on the candidate, then it passes, and each row's failure note names the defect it excludes.
- AC2: Given the maintainability gate, then violations are 0 and no changed member exceeds max(baseline, threshold).
- AC3: Given the full local round on the candidate, then failed 0 and skipped 0 in every project; the total is the merged basis plus this table's case count, written from the final list.
- AC4: Given R1 and R2, then the asserted counters hold (E12), and the before and after values and wall-clock medians are recorded in this contract with the device, with the epics' must-not-regress comparison (candidate median against the slowest baseline run) computed and its pass or fail stated. Wall clock is recorded, not a required-now gate, by the coordinator's instruction for this story and the owner's [playable-first decision](../../docs/delivery-workflow.md#playable-first), which keeps performance qualification at its named gate.
- AC5: Given the deletion list (D2–D10 and Code Map), when a reviewer searches the candidate, then none of `WorkshopDynamicBvh`, `AirflowLineClear`, `AddCandidatePair`, `PrepareBroadphase`, `MaxLinearSpeed` or `MaxAngularSpeed` remains; the users of D10 (the guide and compliant-surface functions; the airflow, rotary airflow, chamber, gas and spatial files without their named per-tick decodes) and the index's per-substep `Sync`, `Pairs` and `Overlapping` hold no loop, foreach or indexed, over every collider, body or receiver (the engine's collider and body lists and pools, the index's slot counts, the layout's collider, body and receiver counts); and the row substep refreshes no collider. The named guard `SpatialCandidatesComeFromTheQueryInterface` asserts it, with positive controls for each pattern and for its method reader.

## Spec Change Log

1. 20 December 2026, first plan.
2. 20 December 2026, coordinator planning Scoped Pass and rulings: D1 simplified (binned SAH build, refit and fat-box reinsertion, rotations only on a measured need, no periodic rebuild); D6 lesson movement is a finding; D10 departure recorded here and in batch C's cross-reference; D11 an intended change with row E8b; D12 accepted; one merge of main, after S6g publishes.
3. 20 December 2026, implementer correction (no acceptance change): the plan said the integration bounds no per-substep travel; `IntegrateBodies` calls `WorkshopConstraintSolver.ClampVelocity` (64 m/s and 128 rad/s, `SpeedClamp`/`SpinClamp`, which stay). D10 keeps the whole-height prism, now justified by correctness at every speed without a solver-constant dependency; the Problem statement now says the old fattening applies the clamp's full reach whatever a body's speed. Batch C's cross-reference and the run log are corrected with it.
4. 20 December 2026, implementer revisions found while implementing (decided by implementer under owner delegation; no acceptance change): D2 trees hold disabled colliders, because an airflow receiver on a disabled collider still receives today and the old receiver loop never read participation; D7 the plane's tight box is its half-space at 0 and the static margin adds the slop; D9 the march budget is 4,096, because 1,024 exhausts on E3's 5 µm tube graze (measured: an `Unresolved` crossing); D10 the airflow cull grows by the largest receiver sample reach (local-position samples may lie outside their collider's box); D13 counters are per tick, because two chamber evaluations run outside an open substep; D4's decode wording follows D2. The D9 budget changes a value the planning Scoped Pass approved, so it is put to the coordinator for acknowledgement. Code Map gains `SegmentCrossings.cs` and `WorkshopPhysicsEngine.Spatial.cs`.
5. 20 December 2026, coordinator acknowledgement of entry 4 (D9's 4,096 budget with the `Unresolved` typed result and one boundary row, E3's 12 m tube graze; D10's whole-height prism with `ClampVelocity` kept) and the post-token integration on main `694124ba` (decided 20 December 2026 by implementer under owner delegation; no acceptance change): S6f's per-kind route is established, so the crossing functions and the signed distance are `Crossings` and `SignedDistance` columns of the `ShapeRoutes` row and `SegmentCrossings` keeps no switch (one route table per enum per layer); the row's `Bounds` column gives the tight box T, which `SpatialIndex` reads, so one bounds route serves the index and the plane box (`ShapeRoutes.PlaneBox`) lives beside it. `OriginReach` and `SceneBounds` live on `SpatialIndex`. Each compliant surface's engaged bodies (rows not `Outside`) are decoded each tick from the S × D table and kept by the update, a nested `BodySet` (membership flags and an ordered list) deduplicating the candidates. The guide and prism culls add the slop, so rounding at a box face cannot drop a body. E7's side exit is a box at 3 m/s, so its exit crosses the 4 mm band above the rest plane within one substep and only the engaged set can reset it (with a ball the band is its radius and the prism would still hold it); E1b's Run form compares a hook-side reference built from the captured colliders with the engine's own candidate count and requires every reached manifold pair in it; E1b's cylinder radii start at 0.07 m, above the cylinder kind's 1/16 m admission floor.
6. 20 December 2026, review repair batch (the coordinator's rulings on both independent reviews, under owner delegation; the choices of mechanism decided 20 December 2026 by implementer under owner delegation; no acceptance criterion weakened). D2: a non-finite leaf is kept out of its tree. D4: the decode compares and clears over the previous and current slot counts. D5: one unconditional sync at the substep head after `AdvanceGas`; the chamber evaluation's and the body loads' own syncs are deleted. D8: one box entry point, `SpatialIndex.Overlapping`; `SpatialQueries.BoxOverlap` is deleted (point containment stays in the service; entry 7); the region is the swept side for every kind, so the shape-kind ternary goes without a new route column (a sweep-order column would choose between two orders that give the same answer). D10: R and the sample reaches are taken in the sync pass (sample reaches declared per collider at decode), the per-substep receiver walk is deleted, and the bodies a guide tests and the receivers an airflow source tests count as visits (D13). `SpatialIndex.TreeOf`, `Margin(int)`, `Slots` and `QuadBvh.Contains` are deleted. Rows: E2 on the production box query with the order check; E2b, E2c, E2d and E3d new (E2e added by entry 7); E3 zero-length casts; E5 compares decoded per-tick outputs with a release and a contact work; E11 puts receivers on the outside bodies and residence sensors in R4; E12 checks R2 against the in-run D3 reference instead of the historical before-value; E1's boundary uses D3's literal 8 mm. AC5's guard widens to indexed loops, pools, slot counts and receiver counts, the spatial file and the index's per-substep methods.
7. 20 December 2026, the coordinator's reversal on the informed recheck (R1, under owner delegation): deleting `SpatialQueries.Contains` (entry 6) cut acceptance. The epic contract (`epics.md:4486`) lists point containment in the one query interface, EL-024:68 and EL-035:66 name this story as the point query's owner, and the element specs cite it. Point containment is restored as `SpatialQueries.Contains`, a batched query of the one service beside `Region` and `SegmentCast`. It writes engine-owned result columns through the same tree cull and each kind's `ShapeRoutes` signed distance (D8). The transfer to ENGINE-LIQUID is withdrawn: the deferred-work entry, DOC §3.3 item 3, D8 and entry 6's wording. E2 regains its point part as a cull control (all-enabled-collider signed-distance answer; the disabled collider excluded) and its name `BoxRegionAndPointQueriesReturnExactlyTheirReference`. The new E2e checks each kind's answer against its analytic material: inside, outside, 1 mm either side of a surface, and hollow bores, all in one batch per kind with per-input ranges. Also from the rechecks: CAT-065:111's status cell describes D10's whole-height footprint prism (R2), and DOC §3.3 says box overlap appends to a caller-passed list and that non-finite colliders are kept out of the trees (blind I3). No other acceptance changes.
8. 20 December 2026, the two Low test gaps from the rechecks (repair policy of 4 November 2026; coordinator ruling under owner delegation): E3e checks that a warm batch of points allocates nothing and equals the points one at a time (blind L1), and E2e adds a 1 mm pair at the frustum's bore surface, 0.3 m radially at y = 0 (informed Low). No acceptance changes. Entry 6's D8 wording was edited after the fact, when entry 7 withdrew the transfer to ENGINE-LIQUID; entry 7 records that edit.

## Review Triage Log

Both independent reviews of candidate `7c52c7f1` (blind and informed) returned Fail with no reachable gameplay defect. Each one confirmed that the pairs are exact, that nothing leaks between Runs and that the migrations hold. The coordinator ruled every confirmed finding a repair in one batch (20 December 2026, under owner delegation); entry 6 records the decisions.

| Finding | Subject | Disposition |
|---------|---------|-------------|
| Blind F1 | A world with fewer slots left ghost colliders in the trees | Fixed: D4 compares and clears over max(previous, current) slots; E2c (index and reused engine) |
| Blind F2 | E12's R2 bound was a historical measurement, not behaviour | Fixed: R2's sampled ticks equal the in-run D3 reference; R1 stays exactly 256 |
| Blind F3 | DOC §3.3 overclaimed (caller spans; box overlap of active colliders) | Fixed: DOC §3.3 names the engine-owned result columns of the batched queries, box overlap including disabled colliders into a caller-passed list, one box entry point and the point query (entry 7) |
| Blind F4 | Exit clearance at admission relied on the chamber evaluation having synced first | Fixed: D5's unconditional substep-head sync |
| Blind F5 | One NaN leaf could poison its ancestors and hide its siblings | Fixed: D2 keeps a non-finite leaf out of its tree; E2d |
| Blind F6 | Test gaps: D2's static-tree exclusions; E3b checked one box face and no cylinder cap | Fixed: E2b; E3d (six box faces, both caps) |
| Blind F7 | Two box-query entry points | Fixed: D8 (`SpatialIndex.Overlapping` only; `BoxOverlap` deleted) |
| Blind F8 | Informational | Recorded, no change (coordinator ruling) |
| Informed F1 (Medium) | E5 compared positions only | Fixed: E5 compares decoded chamber, actuator, contact-work and airflow outputs per tick on a fixture where a leak changes occupancy and phase; its doc no longer overclaims |
| Informed F2 (Medium) | Whole-world passes every substep (origin reach, receiver reach); the AC5 guard was too narrow | Fixed: D10 (reaches taken in the sync pass), E11 counts guide and airflow work with receivers on the outside bodies; AC5 widened, with method-reader controls |
| Informed F3 | A shape-kind ternary in the region query | Fixed: region as the swept side for every kind (D8); the E2 reference copy removed, the order equivalence checked |
| Informed F4 | Box-query wrapper beside the index's query; `Contains` without a production caller | Fixed: D8, `BoxOverlap` deleted. Deleting `Contains` was reversed by entry 7: point containment is acceptance (`epics.md:4486`), so it stays in the service with E2's cull control and E2e |
| Informed F5 | Dead members | Fixed: `SpatialIndex.TreeOf`, `Margin(int)`, `Slots`, `QuadBvh.Contains` deleted |
| Informed F6 | R4 lacked the residence sensors E11 names | Fixed: one residence sensor per instance, present and not asserted |
| Informed F7 | Shrinking slot count (as blind F1) | Fixed with blind F1 |
| Informed F8 | DOC §3.3 (as blind F3) | Fixed with blind F3 |
| Informed F9 | E1's boundary used `SpatialIndex.Slop`, not D3's literal | Fixed: 8 mm literal |
| Informed F10 | The ULP boundary (informational) | Recorded, no change (coordinator ruling) |
| Coordinator 15 | The owned rows ("59" in the brief; the method gives 63, today and on `e228254a`) | Reconciliation table in the run log, all 63 covered; status cells and stale `AirflowLineClear` / `WorkshopDynamicBvh` citations corrected in current planning docs |
| Coordinator 16 | AC4 raw outputs and confounding | Raw outputs kept; note under AC4 evidence |
| Coordinator 18 | Process: validate the exact final text before every write | Applied for this batch |

Rechecks of the repaired candidate `4ad9cb46`: the blind recheck passed with no new defect. The informed recheck found the code sound and failed two records findings. The coordinator ruled every finding a repair (20 December 2026, under owner delegation); entry 7 records them.

| Finding | Subject | Disposition |
|---------|---------|-------------|
| Informed recheck R1 (Medium) | Deleting point containment cut the epic's acceptance and the owned rows | Fixed: `SpatialQueries.Contains` restored (D8); E2 cull control, E2e analytic per-kind rows; transfer records withdrawn |
| Informed recheck R2 (Low) | CAT-065:111's status cell said "bounded stroke volume" | Fixed: it now describes D10's whole-height footprint prism |
| Blind recheck I3 (nit) | DOC §3.3 said box overlap appends to an engine-owned list and did not mention non-finite colliders | Fixed: a list its caller passes in; non-finite colliders are kept out of the trees |

Rechecks of `ef838479` (records `67996f88`): both passed, and the informed reviewer granted SnapshotApproval on `67996f88`. The 4 November repair policy still requires the confirmed Low test gaps to be fixed before acceptance. The coordinator ruled on the rest (20 December 2026, under owner delegation); entry 8 records it.

| Finding | Subject | Disposition |
|---------|---------|-------------|
| Blind L1 (Low) | `Contains` was not in the zero-allocation check | Fixed: E3e, on E3c's pattern |
| Informed Low | E2e had no pair at the frustum's bore surface | Fixed: 0.301 m inside and 0.299 m outside at y = 0 |
| Blind L2 (Low) | No test pins the closed boundary (signed distance exactly zero counts as inside) | No change: the float-fidelity policy forbids an exact-surface test. E2e's 1 mm pairs bound the surface. |
| Blind I1 (info) | Containment is closed (at most zero) while the zero-length cast's starts-inside test is strict (below zero) | Recorded, informational: the two differ only at a point exactly on a surface |
| Blind I2 (info) | A point beyond a plane's ±100 m tight box is not found (D7) | Recorded, informational: D7 bounds a plane's box at ±100 m |
| Informed records note | Entry 6 was edited after the fact | Recorded: entry 7 made the edit when it withdrew the transfer, and entry 8 notes it |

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

Must-not-regress comparison (candidate median against the slowest baseline run): R1 184 ms against 327 ms, **pass**; R2 224,839 ms against 262,485 ms, **pass**. Candidate pairs fall 9.5× on R1 and 14.4× on R2 while contacts are unchanged, so the narrowphase sees the same touching pairs; R2's wall clock is dominated by the solver, so it falls about 5%. E12 asserts R1's 256 candidates and, on sampled R2 ticks, equality with the D3 reference computed in the same run. Rotations (D1): not needed; no measured tree-quality problem.

Repair note (20 December 2026): wall clock is non-gating (AC4). The before runs were confounded by other runs on the machine, so the wall-clock comparison is indicative only. The raw outputs of both runs are kept, git-ignored, in `.tools/engine-spatial-queries-evidence/ac4-before-694124ba.txt` and `ac4-after-7c52c7f1.txt`. The repair batch changes no pair definition, so the pair and contact counts above stand.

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
| E2b | `TheDynamicTreeHoldsEveryColliderWhoseGeometryMoves` | 1 |
| E2c | `ASmallerWorldLeavesNoGhosts` | 1 |
| E2d | `ANonFinitePoseHidesNoOtherCollider` | 1 |
| E2e | `PointContainmentFollowsEachShapeKindsAnalyticMaterial` | 7 |
| E3 | `SegmentCastCrossingsMatchTheirReferenceInOrder` | 2 |
| E3b | `EachShapeKindsCrossingsSitAtItsAnalyticSurfaces` | 7 |
| E3d | `EveryBoxFaceAndCylinderCapReportsItsFeatureAndNormal` | 1 |
| E3c | `ABatchOfCastsEqualsTheSingleCastsAndAllocatesNothing` | 1 |
| E3e | `ABatchOfPointsEqualsTheSinglePointsAndAllocatesNothing` | 1 |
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
| E12 | `RowKernelDiagnosticsTests`: R1 floor-only candidates; R2 sampled candidates equal the in-run D3 reference, in the existing R2 run | 1 |
| E13 | full round (existing lesson and law tests) | — |
| AC5 | `SpatialCandidatesComeFromTheQueryInterface` (architecture guard) | 1 |

## Publication receipt — 20 December 2026

- **Approval.** The independent informed reviewer granted SnapshotApproval on `479750e3e7e7681cd71c78dc8ad374fd6343d8f2` (code `7c733194`), relayed by the coordinator on 20 December 2026. It replaces the earlier approval on `67996f88`. Both rechecks passed, and their two Low test gaps were fixed in `7c733194` (entry 8).
- **Lineage of `479750e3`.** It is the records-only commit on top of these:
  - `7c733194`, the Low test gaps and the round's tree;
  - `67996f88`, records only;
  - `ef838479`, point containment restored (entry 7);
  - `9d8ebcd7`, records only;
  - `4ad9cb46`, the review repair batch (entry 6);
  - `3bd22ac7`, records only;
  - candidate `7c52c7f1`;
  - merge `c8467067` with main `694124ba`, from baseline `ebf5d773`.
- **Push.**
  - `git ls-remote origin main` before the push returned `694124ba24de56414207e2fd2d61cb3f69f09961	refs/heads/main`.
  - `git merge-base --is-ancestor 694124ba 479750e3` was true.
  - At 2026-12-20T04:37:04Z, `git push origin 479750e3e7e7681cd71c78dc8ad374fd6343d8f2:refs/heads/main` reported `694124ba..479750e3`, a plain fast-forward.
  - `git ls-remote origin main` after the push (04:37:07Z) returned `479750e3e7e7681cd71c78dc8ad374fd6343d8f2	refs/heads/main`.
- **Full local round** on `7c733194`: 9,365 passed, 0 failed, Skipped 0.
  - By project: `CuriousContraptions.tests` 8,505, E2eRunner 374, BundleElements 334, Coverage 135, WorkerAotGuard 17.
  - Registration 650 / 97 / 208 / 87 / 17, all passed; builds 0 warnings and 0 errors; maintainability PASS; `git diff --check 694124ba HEAD` empty.
  - Raw logs: `.tools/engine-spatial-queries-evidence/round-lows/`.
- **Hook totals.** Each of `4ad9cb46`, `9d8ebcd7`, `ef838479`, `67996f88`, `7c733194` and `479750e3` passed the hook's scoped tests, 151/151, `Skipped: 0`.
- **Qualification.**
  - Remote build, Pages artifact and deployment are unverified (owner instruction of 29 October 2026: no CI wait).
  - AC4's wall clock is a recorded, non-gating measurement, confounded by other runs on the machine; performance is pending at its named gate.
  - Browser and release qualification are pending until the post-catalogue E2E phase.
