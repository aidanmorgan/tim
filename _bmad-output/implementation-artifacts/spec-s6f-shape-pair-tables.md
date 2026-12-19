---
title: 'Table-driven collider shape routes and the narrowphase pair table (S6f)'
type: 'refactor'
created: '2026-11-23'
status: 'in-progress'
baseline_revision: 'fd8bd1734d1532b5fccf2f248b125711d5c55ff3'
review_loop_iteration: 0
followup_review_recommended: false
context:
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/docs/design/physics-core-and-soa.md'
  - '{project-root}/docs/design/hollow-sdf-geometry.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad-output/implementation-artifacts/spec-s6b-response-codec-read-family-table.md'
warnings: ['oversized']
deferred: []
---

<intent-contract>

## Intent

**Problem:** A collider shape is routed by hand through about 30 switches, `else if` ladders and `Kind == Torus ? … : Kind == Frustum ? … :` chains over four closed enums (the declaration `ColliderShapeKind` with 9 values, the physics `ColliderShapeKind` with 7, the simulation `ShapeKind` with 7 and the private placement `PlacementPose.Shape` with 4) in 15 production files: the narrowphase pair dispatch (`GenerateManifold`, CA1502 21), collider extent and support, the three `ShapeKind` to physics-kind conversions, the broadphase bounds ladder and rolling selection in the simulation; material surface patches (`MaterialSurface.Point` 23), material support, cylindrical containment, passage reach (`PassageSensorTracker.Create` 21), the hollow partner and rigid-union routes and the Tube/Frustum/Torus profile splits (`HollowContactQuery.SurfaceTangent` 25, `SurfaceWitnesses` 25, `HollowSolid.FeatureProjections` 22, `SmoothClosestWall` 22) in `engine/gpu`; the declaration lanes and dimension rule in Abstractions; placement rest; and the scene extractor's shape proxies. Each new shape adds an arm to every one of them and about eight to the pair dispatch; `ENGINE-PROFILE-COLLIDER` and the fluid engines add values.

**Approach:** Per enum and layer, one static table keyed by the enum that layer already uses, whose rows hold the per-kind functions and data its sites read (Decided 20 Dec 2026 by implementer under owner delegation; the row shapes are in the Code Map). The narrowphase pair table is a 7 x 7 array of `{ function, swapped }` cells over `ShapeKind` (Box2D v3's dispatch): the 16 solid cells hold the contact functions, the 33 cells with a hollow side hold the hollow route, so the former `IsHollow` pre-branch becomes cells and no second dispatch rule remains. Hollow kinds read a per-kind profile row: Tube and Frustum supply their four quadrilateral radii, Torus is the annular profile. Contacts, motion, rest, sensing, placement and every refusal message for a defined kind are unchanged within the game-grade envelope.

## Boundaries & Constraints

**Always:**
- Every value of each of the four enums has exactly one row in its layer's table, and every ordered pair of the 7 `ShapeKind` values has exactly one cell: the 16 solid cells (15 contact cells served by 9 functions, six of them swapped: `(Plane, Sphere)`, `(Sphere, Box)`, `(Plane, Box)`, `(Plane, Cylinder)`, `(Sphere, Cylinder)`, `(Box, Cylinder)`; and `(Plane, Plane)`, which makes no contact) and the 33 hollow cells, which call the hollow route with the hollow side second (`colA` when both are hollow), swapped where the hollow side is `colA`.
- A kind that a column does not support has an explicit refusing function in its row that throws today's exception type and message: `MaterialSurface.Count` "A material surface must be finite.", `MaterialSupport.Point` "Support requires a finite collider.", passage reach "Passage participants require finite collider shapes.", `SupportPoint` "A finite body requires finite support geometry.", `HollowContactQuery.SurfaceDistance` "A rigid union requires finite collider surfaces." (each for `Plane`); `ExtractedCollider.Admit` "Unsupported baked collider shape." and placement "Placement rest has no rule for a {kind} collider." (declaration `Plane`, `Capsule`, `Mesh`); the extractor's string refusals. An undefined value is refused by the table's accessor with an `ArgumentException` (`ColliderDeclaration.ValidateDimensions` keeps "Unsupported shape."); ingest refuses an undefined physics shape before any per-tick table (`AnUndefinedShapeAtIngestIsATypedInvalidDeclarationThatChangesNothingElse`).
- Contact orientation follows collider index as today (`colA.Index < colB.Index`, `WorkshopPhysicsEngine.cs` candidate pairs), so the same two bodies reach different cells by declaration order; both orders are tested.
- Contact, support, distance and profile formulas keep their arithmetic: only their selection by kind moves into rows, and the Tube/Frustum radii a profile row returns are the expressions the replaced ternaries computed. One expression is regrouped: `SmoothClosestWall`'s inner wall line is the profile's inner bottom radius plus the shared slope times `y + h` (the same line as before, differing only by float rounding, far below the 0.2 mm contact allowance).
- Tables are built once from static method groups and data; production code never enumerates an enum at run time; the per-pair path allocates nothing new (the delegate invocation replaces the switch) and uses no reflection, for the trimmed ahead-of-time worker.

**Never:**
- Merging the two `ColliderShapeKind` declarations or adding a shape (`ENGINE-CAPABILITY-INSTANCES`, `ENGINE-PROFILE-COLLIDER`); a change to solver iteration, the wire schema or element packages; changing `PlacementPose.Rest` beyond its one hollow read, `HollowContactQuery.CollideBoxHollow` or `SceneGeometryExtractor.Bake`.
- A default or fallback row that returns a value for an unsupported kind (the deleted `ColliderExtent` `_ => 0f` and `Hollow(SimCollider)` `_ => Frustum` arms are such fallbacks); a second dispatch path beside a table; a test-only accessor on a production type; suppressions; hashes or trajectory pins; mutants; browser runs.

## I/O & Edge-Case Matrix

| Row | Input / State | Expected Output / Behavior | Error Handling |
|-----|--------------|---------------------------|----------------|
| F1 | Through `LawScene(bench: false)` and `world.Step`: a dynamic sphere (r 0.1 m), box (half 0.1 m) or upright cylinder (r 0.1, half-width 0.1) released 0.05 m above the top (y = 0) of a static support: a plane (a child collider of a static carrier body), box (half 0.5, 0.25, 0.5), sphere (r 0.5) or upright cylinder (r 0.5, half-width 0.25), centred under the body; each pair in both declaration orders (dynamic declared first, or the support first): 24 rows reaching all 15 contact cells; restitution 0, 0.5 s at 120 Hz | Over every tick the body's lowest point stays above y = -0.01 m, and at the end it rests with its lowest point within 0.01 m of y = 0 (a missing or wrongly oriented cell lets it fall through, more than 0.1 m below within 0.5 s, or launches it) | Control, inline: the same release 1.5 m to the side of a finite support (over the unbounded plane, the same body with its collision disabled) falls more than 0.1 m below y = 0 within the window |
| F2 | For each physics `ColliderShapeKind` value (`Enum.GetValues`), a collider of stated lanes at the origin, upright and turned 90° about z: `MaterialSupport.Point` toward +Y, `HollowContactQuery.SurfaceDistance` from (0, 1 m, 0), and `CylindricalContainmentQuery.Contains` in a coaxial region of radius equal to the kind's analytic radial extent plus 2 mm and minus 2 mm | Support height and surface distance equal their analytic values within 0.2 mm (`PhysicalTolerance.ContactSeparationMetres`; a wrong row misses by a lane, at least 50 mm); containment `Inside` at +2 mm and `Outside` at -2 mm | `Plane`: support and surface distance refused with their messages; a value with no expectation in the test's data fails the case |
| F3 | For each declaration `ColliderShapeKind` value (`Enum.GetValues`), a descriptor of stated half-extents and radius through `ExtractedCollider.Admit`; an undefined declaration value through `ExtractedCollider.Admit` and an undefined physics shape through `ColliderDeclaration.ValidateDimensions` (one row) | Each admitted kind becomes the physics kind of the same name with the declared lanes (sphere and cylinder radius from half-extent X, cylinder half-width Y only, box half-extents, hollow lanes unchanged) | `Plane`, `Capsule`, `Mesh` and the undefined declaration value: "Unsupported baked collider shape."; the undefined physics shape: "Unsupported shape."; control: the cylinder of the same size admitted |
| F4 | `ShapeRoutes.Pair` for all 49 ordered cells, 1,000 rounds; `WorkshopCollisionKernels.GenerateManifold` for `(Plane, Plane)` and for every solid cell in the F1 separated layout (no contact), 1,000 calls each after one warm-up call | `GC.GetAllocatedBytesForCurrentThread()` unchanged across the calls for every cell whose baseline per-call allocation was measured as zero (14 of 16 on fd8bd173; `(Box, Plane)` and `(Plane, Box)` allocate 120 B per call there, run log E4) | Control: the same counter around a call that allocates a list reports more than zero |
| F5 | Each table, keyed by every value of its enum and, for the pair table, every ordered pair | Exactly one row or cell, each row naming its own key; an undefined value refused by the accessor | `ArgumentException`; positive control: the defined values resolve |

</intent-contract>

## Code Map

Baseline: `fd8bd1734d1532b5fccf2f248b125711d5c55ff3` (published main at dispatch, 20 December 2026; contains ENGINE-ROW-KERNEL, test-quality-cleanup A–D, EL-223's predecessors and the collider work). Every line below was re-read there. **Status: in progress** in worktree `.claude/worktrees/design-solver-docs`, branch `s6f`, implementation owner the S6f implementer agent (planning and implementation; launched by the coordinator without isolation in this worktree; identity in the run log, E1). Order (owner decision 24w): after S6e, one publisher at a time; S6f shares one code file with S6e and S6g, `CuriousContraptions.Bundle/BundleValidator.cs`, in a separate hunk (S6f :670-677; S6e :616-633; S6g elsewhere), and the shared records (`TODO.md`, `sprint-status.yaml`, `deferred-work.md`) with all three lanes; EL-223's fix batch overlaps only on `sprint-status.yaml` (checked 20 December 2026, run log E10). Review tier: **engine** (engine, abstraction, simulation and tool files). Delivery shape: one structural slice, the shape rows of the S6 inventory ([delivery-batches S6](../../docs/planning/invest/delivery-batches.md#s6-table-driven-capability-plumbing), including the extractor's shape names and extents). Coordinator decision 42 split the former S6f; the mechanical kinds are S6g.

Planning verdict: replanned at dispatch from fd8bd173 against [audit 6](../../docs/planning/elements/readiness/audits/audit-s6f-6.md) (each finding's disposition: run log E3); implementer planning self-check Pass against the Ready for Development standard (run log E3); the planning Scoped Pass is the coordinator's.

### Row shapes (decided)

Decided 20 Dec 2026 by implementer under owner delegation: each layer keys the enum it already reads, in the assembly of its reader; tables are `static readonly` arrays indexed by the enum value with an accessor that refuses an undefined value.
- **Simulation, `ShapeKind` (7)** — new `CuriousContraptions.Simulation/ShapeRoutes.cs` (in `RuntimeSources.props`): `SimShapeRow` { `Extent`, `Support`, `Bounds` (broadphase, fat margins as parameters), `Rolling`, `PhysicsKind` (the physics enum value), `Hollow` (read from the geometry row's profile), `PartnerManifold` (the closed `HollowPartnerManifold` enum `Point`, `Reduced`, `Complete`: the hollow route's contact form and manifold reduction for that partner) }; the 7 x 7 `PairCell { Collide, Swapped }` table. Replaces `ColliderExtent`, `SupportPoint`, `GenerateManifold`'s pre-branch and switch, `IsHollow`, `Hollow(SimCollider)`, `CollideHollow`'s kind switch and its `kind == Sphere` tests, `Partner`, `PrepareBroadphase`'s ladder (`WorkshopPhysicsEngine.cs:737-770`) and `RollingGeometry`'s ladder (`WorkshopConstraintSolver.cs:126-131`, torus curvature through the profile row).
- **Physics, `CuriousContraptions.Gpu.ColliderShapeKind` (7), declaration lanes** — new `CuriousContraptions.Abstractions/ColliderShapeRows.cs` (Abstractions compiles by glob): physics row { `ValidateDimensions` } (hollowness is the geometry row's profile), and the declaration row (9 rows) { `Hollow`, `Admit` (descriptor radius and half-extents to the physics kind and its lanes, or the refusal) }. Replaces `ValidateDimensions`' switch (`PhysicsDeclarationValues.cs:231`), `ExtractedCollider.Admit`'s two switches and `hollow`/radius ternaries (`DeclaredColliderValues.cs:22-46`) and `ColliderDescriptor.Hollow` (`:52`).
- **Physics, `CuriousContraptions.Gpu.ColliderShapeKind` (7), geometry** — new `engine/gpu/ShapeGeometry.cs` (in `RuntimeSources.props`): row { `SurfaceCount`, `DerivativeBounds`, `SurfacePoint`, `Support`, `Containment` (the exact rule: sphere and box closed form, the coaxial outer radius, or none so the surface subdivision decides), `PassageReach`, `SurfaceDistance`, `Profile` (hollow kinds: `Annular`, the four radii for Tube and Frustum, surface count, empty face and meridian support; none for solid kinds, refused by `ShapeGeometry.Profile`) }; the hollow partner collector table stays private in `HollowContactQuery` (it takes the private `CandidateBuffer`). Replaces `MaterialSurface.Count`, `DerivativeBounds` and `Point`, `MaterialSupport.Point`'s switch, `CylindricalContainmentQuery.Contains`' ladder and switch, `PassageSensorTracker.Create`'s reach switch, `HollowSolid.IsHollow`, `Reach`, `Bounds` and every Tube/Frustum/Torus selection in `HollowGeometry.cs` (`FeatureProjections`, `IncidentNormals`, `Full`, `Distance`, `SmoothClosestWall`, `Meridian`, `Quad`, `SupportNear`, `MeridianSupport`, `SupportInMeridian`, `CurvedSupport`, `Rims`) and in `HollowContactQuery.cs` (`Collect`, `Sphere`'s torus test, `HollowFeaturesOnFace`'s torus test, `SurfaceDistance`, `SurfacePoint`, `SurfaceTangent`, `SurfaceWitnesses`).
- **Placement, private `PlacementPose.Shape` (4)** — a table in `engine/PlacementPose.cs`: row { `Reach`, `Partner`, `SupportDistance`, `Vertical`, `Over`, `Closest`, `Hollow`, `Round`, `Curved` }, and the declaration-kind to placement-shape map with its refusal. Replaces `Posed.Reach`, `Lift`, `Partner`, `SupportDistance`, `Pose`'s switch and ternaries, `Vertical`, `Over`, `Overlaps`' ladders, `Nearest` and `Rest`'s one hollow read.
- **Extractor, Godot resource type names** — a table in `tools/BundleElements/SceneGeometryExtractor.cs` keyed by the resource type string (an external boundary) to { kind, half-extents reader, scale rule }. Replaces the two switches and the two kind checks of the proxy reader (`:117-137`).

### Owned scope

Production: the eight files above that gain rows plus `CuriousContraptions.Simulation/WorkshopCollisionKernels.cs`, `WorkshopHollowKernels.cs`, `WorkshopConstraintSolver.cs`, `WorkshopPhysicsEngine.cs`; `engine/gpu/MaterialSurface.cs`, `MaterialSupport.cs`, `CylindricalContainmentQuery.cs`, `PassageSensorDeclaration.cs`, `HollowGeometry.cs`, `HollowContactQuery.cs`; `CuriousContraptions.Abstractions/PhysicsDeclarationValues.cs`, `DeclaredColliderValues.cs`, `ColliderDescriptor.cs`; `engine/PlacementPose.cs`; `tools/BundleElements/SceneGeometryExtractor.cs`; `CuriousContraptions.Core/RuntimeSources.props` (two list lines). Tests: `CuriousContraptions.tests/ShapeRouteTests.cs` (new). Records: this contract, its run log, `sprint-status.yaml` (key `s6f-shape-pair-tables`), `TODO.md` (S6f lines), `deferred-work.md` (S6f additions only). Direct consumers whose calls change only by name: `InitialOverlapAdmission.cs:51-52` (`IsHollow`), `BundleValidator.cs:673` (`ColliderDescriptor.Hollow`), `CatalogueIntegrationTests.cs:393-416`; each keeps compiling or is updated in the slice.

Kept as single-member comparisons or validity checks (not chains): `WorkshopCollisionKernels.cs:609-614` (`Moving`, the speculative sphere probe's sphere test), `:1915` (probe skips a plane); `WorkshopPhysicsEngine.Extrusions.cs:58`, `ClippedExtrusionDeclaration.cs:51`, `PhysicsDeclarationValues.cs:220`, `ClippedExtrusionValidation.cs:72`, `DrivenSurfaceValidation.cs:30`, `BundleValidator.cs:459`, `:530`, `CylindricalContainmentQuery.cs:15` (region must be a cylinder), `MaterialSweepQuery.cs:20-21` (swept and obstacle finite), `WorkshopHollowKernels.cs:111`, `:119` (plane skipped as a union surface), `HollowContactQuery.cs:337` (box or cylinder partner inside `AddPartnerMeasured`) and `CollideBoxHollow`'s `:456`, excluded by Never. The closing scan (delivery-batches S6 commands) is rerun on the candidate (run log).

### Capability probe

Scout and verification: run log E2. All routes exist; nothing changes a solver law, the worker ABI, the wire schema or a shared presentation contract.
- **Present:** solid contacts — `WorkshopPhysicsLawTests.ABoxOnAStaticBoxFaceHoldsThroughTheBoxBoxManifoldWithoutSinkingOrLaunching`, `ABallRollingOnAStaticBoxSlabComesToRestOnTheSlab`, `WorkshopPhysicsLawCylinderTests` manifolds; hollow route in both orders — `WorkshopPhysicsLawHollowTests.ASolidPartnerMeetsTheFlatTorusEndWithoutInventedCap` (`reverseOrder`), `ACylinderRemainsAtRestOnTheFlatTorusEnd`, `BoxAndCylinderMeetTubeAndFrustumEndFaces`, `MovingHollowRestsOnThePlaneAtItsAnalyticHeight`, `MovingHollowPairsTransferImpulseAndTheSeparatedControlPasses`, `HollowPairsMeasureOffGridGrazingAndSeparatedSurfaces`, `HollowBoundsTests`; material support and sweep — `MaterialSweepTests`; placement per shape — `PlacementPoseTests.ADynamicPartDroppedIntoAPlateRestsOnItsFace` (box, sphere), `ADroppedWeightRestsOnThePlateFaceUprightOnItsBaseAndOnItsSide` and `ABallDroppedOverAnUprightCylinderRestsOnItsCap` (cylinder), `ABoxDiagonallyBesideAnUprightCylinderOverlapsOnlyItsTrueShape` (curved axis), `ALiftedPartCuttingAPipeWallIsRefusedAndOneInsideItsBoreIsAdmitted` and `AMovingPartInAHollowWallIsRefusedOnceAtConstruct` (hollow); passage reach — `DeclaredIndicatorPassageTests`; extractor — `SceneGeometryExtractorTests.CylinderShapesAndUntaperedMeshesBakeAsTrueCylinders`, `MalformedCylindersAreRejected`, `NamedBoxAndSphereMeshesAreBuildTimeProxies`; capsule refusal and undefined ingest — `WorkshopPhysicsLawCylinderTests` (`:128-136`, `AnUndefinedShapeAtIngestIsATypedInvalidDeclarationThatChangesNothingElse`).
- **Present, untested:** every ordered solid cell in both index orders through a Run, every physics kind's support and surface distance and coaxial containment, the declaration kinds' Plane and Mesh refusals and the undefined dimension refusal, and a row for every enum value. F1 to F5 add them.
- **Open decisions:** none for the owner. Implementer decisions are marked "Decided 20 Dec 2026 by implementer under owner delegation".

### Decisions

- **No hollow pre-branch (Decided 20 Dec 2026 by implementer under owner delegation).** The 33 hollow cells are table cells calling the hollow route with the right side order, so one table decides every pair; the hollow-side rule is in the cells' swapped flags. Reason: one dispatch rule; Box2D v3 registers every pair. Run log E3.
- **Profile row for hollow kinds (decided, as above).** Tube and Frustum differ only in four profile radii; Torus is the annular profile with a sweep. Members branch on the row's `Annular`, never on a kind. Reason: one rule per profile family; a new revolved kind supplies a row.
- **Undefined values (decided, as above).** Each table accessor refuses an undefined value with an `ArgumentException` (`ArgumentOutOfRangeException`'s base); defined-but-unsupported kinds keep their per-site messages through refusing row functions. Reason: typed, loud, no silent index failure on public entries (`HollowPartner`, `HollowSolid` are public).
- **Delegates, not function pointers.** Static method-group delegates built once; no unsafe code. An AC4 regression returns to the coordinator.
- **AC4 scene (decided, as above).** The committed R2 fixture (`RowKernelPerformanceFixtures.MixedPile`: 256 spheres, boxes and cylinders in a static-box bin), reused unchanged per the performance criterion, instead of a new scene. Reason: a committed, mixed solid-pair scene the criterion requires later stories to reuse. Harness and configuration: run log E4.
- **Cell argument order (Decided 20 Dec 2026 by implementer under owner delegation).** A cell's `Swapped` flag is the function's argument contract: a solid pair of one kind keeps declaration order, two different solid kinds take opposite orders, and the hollow route takes its hollow collider second (the first collider when both are hollow), as the replaced switch and pre-branch did. F5 asserts it. Run log E6.
- **Hollow partner manifold is a closed enum (Decided 20 Dec 2026 by implementer under owner delegation).** `HollowPartnerManifold { Point, Reduced, Complete }` replaces two booleans, so the hollow route reads one typed value per partner row.
- **Each layer keys its own enum (decided).** Merging the declarations is `ENGINE-CAPABILITY-INSTANCES`'.

## Tasks & Acceptance

**Execution:**
1. `.tools/s6f-evidence/` — the AC1 measurement (CA1502 at 12, S6e's procedure) and the AC4 and F4 baselines on fd8bd173, before any production edit.
2. `CuriousContraptions.Abstractions/ColliderShapeRows.cs`, `PhysicsDeclarationValues.cs`, `DeclaredColliderValues.cs`, `ColliderDescriptor.cs` — declaration rows — F3, F5.
3. `engine/gpu/ShapeGeometry.cs` and the six `engine/gpu` files — geometry and profile rows — F2, F5.
4. `CuriousContraptions.Simulation/ShapeRoutes.cs` and the four simulation files, `RuntimeSources.props` — shape rows and the pair table — F1, F4, F5.
5. `engine/PlacementPose.cs`, `tools/BundleElements/SceneGeometryExtractor.cs` — placement and extractor tables — existing placement and extractor tests (both tables are private; their rows are reached by those tests' shapes, and F5 covers the public tables and the private hollow partner collectors through `HollowContactQuery.Measure` for every partner kind).
6. `CuriousContraptions.tests/ShapeRouteTests.cs` — F1 to F5.
7. Measurements after; gate; full round; records; one candidate commit.

**Acceptance Criteria:**
- AC1: Given the measurement, when it runs on the candidate, then no changed or added member reports CA1502 above max(its baseline value, 12), and `GenerateManifold` (21), `MaterialSurface.Point` (23), `PassageSensorTracker.Create` (21), `HollowContactQuery.SurfaceTangent` (25), `HollowContactQuery.SurfaceWitnesses` (25) and `HollowSolid.FeatureProjections` (22) each report at least 3 below that baseline value, or no line.
- AC2: Given the maintainability gate, when it runs, then both canaries pass and violations are 0.
- AC3: Given the full local round, when it completes, then failures are 0 and skipped are 0 in every project, and the total is the baseline round (CuriousContraptions.tests 8,172; total 9,026) plus the new cases, each named in the run log: F1 24, F2 14 (7 kinds, two poses), F3 10 (9 declaration kinds and the undefined-value row), F4 1, F5 1: +50.
- AC4: Given the R2 fixture, when its first 360 ticks from release (the fall and impact phase, where every solid cell of the pile is reached) are timed on the baseline and the candidate (five processes each, Debug), then the candidate median does not exceed the slowest baseline process, and the candidate's candidate-pair and contact counts over the window are equal to the baseline's (a recorded comparison, not a trajectory pin).

## Spec Change Log

- 20 Dec 2026, implementation (implementer; open for the coordinator): AC4's measurement procedure changed from E4's quiet-machine baseline set to paired, alternating baseline and candidate processes under the same load, because the other lanes' builds made the unpaired candidate set uninterpretable (16.4 to 25.5 ms per tick). Paired result: candidate median 16,853,316 ns/tick against baseline median 17,491,245, counts identical in all ten processes; the E4 bound (16,521,202) is not re-established on a quiet machine. Accepting the paired procedure, or asking for a quiet-machine rerun, is the coordinator's decision. Run log E7. Also: F3's tenth row became an undefined declaration value (admission refusal plus the undefined physics dimension refusal), F4 gained the 49-cell lookup and a warm-up, and F5 gained the cell argument-order contract after the same-kind cell defect (E6).
- 20 Dec 2026, replan at dispatch (coordinator brief; audit 6; S6e's replan precedent): the intent contract is rewritten against fd8bd173. Changes: the hollow pre-branch becomes 33 table cells; "15 contact cells (9 functions)"; refusing rows keep the audit's listed messages; F1 and F1e merge into one `LawScene` Run theory in both declaration orders (24 rows); F2 becomes a pure-function theory over the physics enum (support, surface distance, containment); F3 enumerates the declaration enum; F4 measures only no-contact layouts; F5 is the named route-table guard; the citations moved (the declaration mapping is in `DeclaredColliderValues.cs`, `BundleGeometry.cs` has no shape switch); the placement F5 of the draft is covered by the existing `PlacementPoseTests` per shape. Run log E3.

## Review Triage Log

## Design Notes

1. Behaviour and scope: no behaviour change; shape routing becomes rows (owner decision 24h); retained behaviour is every contact, rest, sensing, placement and refusal.
2. Reusable primitive: one row per kind per layer, one cell per ordered shape pair, one profile row per hollow kind; a new shape adds rows and its pair functions.
3. Declared composition: packages declare shapes; tables key generic enums only, no element identity.
4. Execution and ownership: same candidate order, narrowphase and solver; immutable static tables; the per-pair path allocates nothing new (F4).
5. Generality: F1 covers every ordered solid cell in both declaration orders; F2, F3 and F5 enumerate their enums, so a value without a row fails.
6. Forward-only, deleted: every listed switch, ladder and kind ternary, the `ColliderExtent` and `Hollow(SimCollider)` fallback arms, and the duplicate `IsHollow` predicates; nothing kept beside the tables.
7. Uncertain: nothing open. E1, E2, E5–E9 and D4–D6 apply; E3, E4, D7 unaffected.

## Verification

Executor: implementation owner, every command. Environment: `DOTNET_ROOT=~/.local/share/tim-toolchain/dotnet-10.0.403`, `PATH=$DOTNET_ROOT:~/.local/share/tim-toolchain/node-v26.12.1-darwin-arm64/bin:$PATH`. Raw outputs under `.tools/s6f-evidence/`; commands and results in the run log.

**Commands:**
- AC1 measurement copy with `MaximumComplexity = 12` — expected: AC1.
- The five compiler-log capture commands, then `dotnet run --file tools/anvil/VerifyPolicy.cs -- --maintainability --project-root .` — expected: AC2.
- The registration check (a test file is added) — expected: 0 failed, 0 skipped.
- `dotnet test CuriousContraptions.slnx -c Debug -f net10.0 --no-build --no-restore --nologo -noAutoResponse --filter "FullyQualifiedName~ShapeRouteTests|FullyQualifiedName~WorkshopPhysicsLaw|FullyQualifiedName~Hollow|FullyQualifiedName~Material|FullyQualifiedName~PlacementPoseTests|FullyQualifiedName~Passage|FullyQualifiedName~VisibleSolidColliderTests|FullyQualifiedName~SceneGeometryExtractorTests|FullyQualifiedName~BundleValidatorTests|FullyQualifiedName~RowKernel"` — expected: 0 failed, 0 skipped.
- `git add -N` on new files, `git diff --check fd8bd1734d1532b5fccf2f248b125711d5c55ff3` — expected: clean.
- One full local round with `CSHARP_STATIC_GATE_BINLOGS` — expected: AC3.

### Acceptance-to-test table

Tolerances: F1's 0.01 m is the contact-slop scale; the defect (no cell, swapped normal) puts the body more than 0.1 m below within the window, 10 times the bound. F2's 0.2 mm is the engine's contact allowance; a wrong row misses by at least one lane (50 mm or more in the test data). Containment's 2 mm margins sit inside the smallest lane difference of the data (50 mm).

| Rows | Named discriminating test | Control and boundary | Execution |
|---|---|---|---|
| F1 | `ShapeRouteTests.EverySolidPairArrestsAFallingBodyInBothDeclarationOrders` (24 rows) | Control: the release beside the support falls through; boundary: both declaration orders of each pair, a plane as either collider | executed: pass (run log E6, E10) |
| F2 | `ShapeRouteTests.EveryPhysicsShapeReachesItsSupportSurfaceAndContainment` (7 kinds x 2 poses) | Control: containment at -2 mm is `Outside`; boundary: Plane refusals | executed: pass (run log E6, E10) |
| F3 | `ShapeRouteTests.EveryDeclaredShapeAdmitsItsLanesOrIsRefused` (10 rows) | Control: cylinder admitted; boundary: undefined physics shape | executed: pass (run log E6, E10) |
| F4 | `ShapeRouteTests.TheShapePairDispatchAllocatesNothing` (architecture guard: allocation-free dispatch) | Control: a list allocation is counted | executed: pass (run log E6, E10) |
| F5 | `ShapeRouteTests.EveryShapeRouteTableHasOneRowPerKind` (architecture guard: route coverage, owner decision 24h) | Positive control: an undefined value is refused | executed: pass (run log E6, E10) |
| AC1–AC4 | Measurement, gate, full round, hot-path comparison | Baselines in the run log | AC1 Pass (E6); AC2 Pass (E8–E10); AC3 Pass, 9,076 tests, 0 failed, 0 skipped (E10); AC4 open: paired measurement passes (candidate median below baseline median), quiet-machine bound not re-established; coordinator decides (E7) |
