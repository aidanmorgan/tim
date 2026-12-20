# Run log: ENGINE-CAPABILITY-INSTANCES

Append-only. The contract is [spec-engine-capability-instances.md](../spec-engine-capability-instances.md); it cites entries here by number.

## E1 Planning session

- 21 December 2026, planning agent launched by the coordinator. Worktree `lane-capability-instances`, branch `engine-capability-instances`, base origin/main `26c98e5a`. Documents only; no build or test ran (documentation-slice rule, `docs/delivery-workflow.md#documentation-slices`).
- Read: AGENTS.md, TODO.md, the story and its planning inputs in `epics.md`, engine-stories-index row 8, the four `_bmad/custom` files named in the brief, the loop protocol's capability probe, slice record and contract budget, and the format examples `spec-engine-islands-sleep.md` and `spec-engine-contact-observations.md`.
- Dependency and neighbour branches read with `git show` and `git diff origin/main...<branch>`: `engine-sensor-volumes` at `6480da25`, `engine-one-way-install` at `c08802fd`, `engine-supply-drive-demand` at `1a916405`.

## E2 Capability probe

Present and exercised (symbol; exercising test):
- Several driven hinges per owner with their own run controls: `WorkshopRunControl` lanes keyed by joint; `ExactCapabilityControlsTests.MultipleDrivenHingesAndSliderCompileExactTargetLanesAndAdmitIndependentRunControls`, `RunControlTableTests.TheEngineMapsEachDriveTargetByDriveRankPastAnUndrivenHinge`.
- Rotated hinge frames in physics: `RevoluteHingeDescriptor.BaseFrame`/`MovingFrame` (`HingeFrame` position and rotation); `ClutchTests.RotatedMounts_PreserveDomainsAndSign_ClosedLoopStaysAtRest_AndDuplicateDriveInRejected`.
- Moving-body visuals from committed poses: `PresentationBodyBinding`; exercised by `ClutchTests.ClutchScene_AnimatesPlatesLampAndShaftSpokesAcrossLifecycleAndResetsCleanly` (the G4 implementer confirms the moving-body case for a rotated hinge as Q18's precondition).
- Rope admission by domain: `PortRoles` table (S6e), `SimulationDomainRoute.CarriesRopeAttachment`, `RopeAttachmentRole`; `SupplyControlPortRouteTests`, `ImpactLeverTests`.
- Package resources: `ElementMetadata.IconPath`, `BundleValidator.Resource`; `BundleValidatorTests`.
- `PresentationValueMapping.ClampToEndpoints` (`ClampOutput`); Cannon and Balloon bindings, `ComposableAnimationMappingTests`.
- Spatial queries for surfaces and chambers: `QueryUser.CompliantSurfaces`, `QueryUser.Chambers`, `SpatialIndex.Overlapping`; `SpatialQueryTests`.
- Sparse committed interaction state: `PhysicsInteractionSnapshot` (captures; passages on `engine-sensor-volumes`, its D14); `SensorVolumeTests` on that branch.
- Rope port detection by domain in the editor: `ElementPortCatalogue` and `BundleValidator` read `CarriesRopeAttachment`.
- Hidden mesh proxies: every `col_` `MeshInstance3D` in `elements/*/*.tscn` carries `visible = false` (checked by scanning each node block on `26c98e5a`; none lacks it).

Narrower, delivered here (symbol on `26c98e5a`):
- Supply logic node: `SupplyTerminal { Output, PowerIn, FirstIn, SecondIn }`, `SupplyRoutes` LogicGate row, `LogicGateRoutes` two-argument delegates, `ElectricalInputState`, `ElectricalLogicRead.Inputs`, `SupplyRoute` input bits.
- Snap mouths: `TubeEnd`, `TubeMouthEnd`, `TubeMouthDescriptor`, `TubeMouthParameterBinding`, `TubeMouthSnap.CaptureDistance` (0.45) and `CaptureAngle` (20°), `TubeMouthSnap.Precedes` (start before end).
- Surfaces, sensors, guides: `ICompliantSurfaceElement.CompliantSurface`, `IResidenceSensorElement.ResidenceSensor`, `IPlanarGuideElement.PlanarGuide`; `WorkshopPhysicsEngine.MembraneSamples` (4) and `MembraneSampleSpread` (1/64); `PhysicsWorldLayout.CompliantEngagementsOffset` sized `CompliantSurfaces × Dynamic`.
- Chamber: `WorkshopPhysicsEngine.Chambers.ChamberShape` (always `ColliderShapeKind.Cylinder`), `PayloadExitClearance` (exit along `region.U1`).
- Continuous coordinate driver: `PresentationDriver.CommittedRevoluteAngle` (`PresentationActuator.RevoluteAngle`); prismatic has only `CommittedPrismaticPhase`.
- Run control: `DeclaredPhysics.RunControls` takes the first hinge whose drive reads the parameter (`break`); `ParameterDescriptor` comment still says "exactly one driven hinge".
- Inventory: `WorkshopPuzzle.InventoryPart`/`InventoryCount`, `PuzzleCatalogue` `definition.Inventory[0]`, fbs `inventory_part`.
- Rope roles: `PortRole.Tie`, `TieA`, `TieB`; `ui/WorkshopGuidance.RefreshToolVisibility` checks `PortRole.Tie` only.
- Shape enum: `CuriousContraptions.Abstractions.ColliderShapeKind : byte` (with `Capsule` 4, `Mesh` 5, `Tube` 6, `Torus` 7, `Frustum` 8) and `CuriousContraptions.Gpu.ColliderShapeKind : uint` (`Sphere` … `Frustum` 0–6); the wire `CapabilityColliderDeclarationRecord.shape` carries the latter.

Missing, delivered here: the enum generator and its attribute; `BundleErrorCode.VisibleColliderProxy`; socket glyph paths; `TargetClassId`/`TargetMask`; `Wrap`, `Normalize`, `PresentationInputRange`; `PresentationProperty.JointMotion`; `AmbiguousCaptureSensor`.

TypeScript mirrors in `CuriousContraptions.web/wwwroot/workshop-observation.ts`: 46 `export enum`s. Four mirror schema enums (`ElectricalEnable`, `WorkshopCommandKind`, `WorkshopCommandOutcome`, `WorkshopSimulationPhase`) and stay for ENGINE-WIRE-ABI. Drift found: `ActivationNodeKind` lacks `IntegritySource = 12`; `ActivationOccurrenceKind` lacks `Integrity = 8`; `WorkshopGoalKind` lacks `IntegrityBroken`. `clock-ring.ts` declares a second, shorter `ClockDerivationOutcome`. Each remaining enum's C# owner is confirmed at G1 dispatch; an enum with no C# owner is TypeScript-only and stays.

## E3 Overlap

- `engine-sensor-volumes` (83 files): Abstractions `MechanicalContractValues.cs`, `PhysicsDeclarationValues.cs`, `ResidenceRead.cs`, `PassageSensorValues.cs`, `SignalContractValues.cs`, `CompiledRuntimeContracts.cs`; Bundle `BundleSchema.cs`, `BundleValidator.cs`, `SignalBundleValidation.cs`; `WorkshopPhysicsEngine.cs` and new `WorkshopPhysicsEngine.Sensors.cs`; `WorkshopGpuDevice.cs`; `PhysicsGpuAbi.Interactions.cs`, `PhysicsGpuAbi.Passages.cs`, `PhysicsInteractionSnapshot.cs`, `PhysicsWorldLayout.cs`, `WorkshopPhysicsCompiler.cs`, `WorkshopActivationCompiler.cs`, `ActivationNetwork.cs`; `schemas/workshop_wire.fbs`; packages Receiver and BallDetector; tests `DeclaredIndicatorPassageTests`, `LampDetectorGuardTests`, `PressurePlateTests`, `RowKernelPerformanceFixtures`; `epics.md` (this story's Deletes and Depends on lines).
- `engine-one-way-install` (85 files): `ElementPresentation.cs` (`HasCommittedSample`), `WorkshopDeclaredPresentation.cs`, `MachinePart.cs`, `MachineWorld.Gpu.cs`, `BrowserWorkshopClient*.cs`, `engine/presentation/AnimationBatch.cs`, `tools/runtime/RuntimeTypeScript.targets` (adds `committed-read-slot.ts`), `tsconfig.runtime.json`, `tools/runtime/workshop-observation.test.ts`, the fbs.
- `engine-supply-drive-demand` (198 files): `SupplyContractValues.cs` (Store node), `SupplyRoutes.cs` (`CarriesStore`), `ElectricalContractValues.cs` (deletes `ElectricalRole` and `ElectricalNodeDescriptor`; `LogicGateOperation` stays), `PhysicsElectricalRead.cs`, `SupplyRoute.cs`, `WorkshopSupplyCompiler.cs`, `RunControlBindings.cs`, `BundleValidator.cs`, `SupplyBundleValidation.cs`, `WorkshopConnections.cs`, `WorkshopEditRejectedException.cs`, the gate and other electrical packages, the fbs. `SupplyTerminal.FirstIn`/`SecondIn` are unchanged there.
- Shared records: `deferred-work.md`, engine-stories-index, `TODO.md`, `sprint-status.yaml`.

## E4 Decision working

- **Xor (D6).** Requirement `element-135`: "output follows exactly one input present". Package `ElectricalXor` (CAT-027) display name "Exactly one gate", description "when exactly one numbered input is powered". Parity would light three powered inputs; exactly-one does not. docs/design is silent, so a note was added to Multi-Domain.
- **Solution file (D16).** `docs/delivery-workflow.md#new-package-registration-check`: "A new package therefore edits one line in `CuriousContraptions.slnx` … that line stays explicit (owner decision of 21 November 2026)". `SolutionMembershipTests` and `CSharpStaticGateTests.TheSolutionListsEveryCSharpProject` enforce it. The bundle tool already finds packages by glob (`tools/BundleElements/BundleElements.csproj`). The story's "package list is derived from discovery" is planning text added to `epics.md` on 24 November 2026 and does not override an owner decision. A cited note was added to the story.
- **Shape numbering (D3).** Wire and world carry the compiled `uint` enum (0–6). Keeping that numbering changes no wire, save or world value; the package bundle JSON is generated in the build, not tracked.
- **Target classes (D13).** docs/design names `TargetMask` (element packages item 5; architecture §8) without semantics. Package-declared string classes need no shared engine vocabulary. A u32 mask keeps the body record and target set fixed-width; the alternative, a scene-sized bitset, costs a variable-width record for no current need.
- **Q10 numbers.** Tension 500 N/m and 0.5 kg give m·g ÷ k = 4.905 ÷ 500 = 9.81 mm. An undivided per-sample stiffness on four samples gives k = 2000 and 2.45 mm. The gap is 7.4 mm, and the 1 mm tolerance sits under half of it.
- **Q15 numbers.** On the 0.4 m fixture at k = 1 the travel is 0.44 m: wrap at 0.4 reads 0.1; wrap at 0.25 reads frac(1.76) = 0.76; no wrap (Identity per pitch) reads 1.1.
- **Normaliser (D18).** OO12 was ruled added and PP8 generic. One range serves both mappings, so the binding gains one optional field. EC-15's equal endpoints and a reversed range are refused; direction comes from From and To.

## E5 Planning self-check

Story citations re-keyed on `26c98e5a`:
- The level refusal is `WorkshopConnections.ValidateActivation`'s `LevelDrivesLevelInputOnly`, line 137, not `:150`. The tests pinning the text today are `PressurePlateTests` (`LevelRefusal` constant) and `tools/e2e/cat-052-lamp.test.ts:36`. The other three tests the story names no longer pin it; sensor-volumes edits two of them, so re-grep at G2.
- `engine/MachinePart.cs:162`, `:172` and `:231` (InstallSliderPresentation local Y, InstallHingePresentation local Z) existed at `494c3711` and are gone; the live fixed axis is coordinate-driven `LocalRotationZ`.
- `GPU/ContactWorkImpulse.cs` does not exist. The Domino comment is at `OrientationSensorDeclarationValues.cs:11`. Shared engine source holds about 144 part-name lines in 43 files (case-sensitive grep of part names).
- Rope enumerations at `WorkshopConnections.cs:163-164`, `ElementPortCatalogue.cs:182` and `BundleValidator.cs:543`/`:546` are table-driven since S6e; only `ui/WorkshopGuidance.cs` remains.
- `ParameterDescriptor.cs:48` is now a comment; the resolution lives in `DeclaredPhysics.RunControls`.
- The GPU rename scale: 233 files declare `namespace CuriousContraptions.Gpu`; 650 reference it; about 2,150 `PhysicsGpuAbi` and 1,630 `GpuBodyId` occurrences; 288 entries in `engine/gpu/`. `tools/WorkerAotGuard.Tests/ChecksTests.cs` pins `Asm_CuriousContraptions_Gpu_RevoluteRow_Solve_Vector128`.

## E6 Self-review after the first commit (21 December 2026)

Advisor review of `271f4304`; each point checked on `26c98e5a`.
- **E10.** The story's *Present today* list skips E10. The audits name E10 as the sphere-only gas store, owned by ENGINE-GAS-NETWORK (`audits/elements-batch-m.md:137`). The contract now says so.
- **Run control is present.** `RunControlBindings.Lanes` counts one RevoluteDriveTarget lane per hinge drive reading the parameter, and `BundleValidator.CheckRunControls` refuses any count but one. `BundleValidatorTests.ADriveTargetRunControlBindsOneLaneOnAPartWithExactlyOneDrivenHinge` proves both cases: two hinges reading `speed` are refused, and a RunControl speed beside a second driven hinge is admitted. `DeclaredPhysics.RunControls`' `break` finds the one validated drive, so it is not first-match. The remaining E11 run-control item is the `RunControlLane` comment, "(its part declares exactly one driven hinge)". No delivered package is affected.
- **D16 authority.** `docs/planning/elements/readiness/engine-design-gap.md` row E14: "Closed: S3 O1 (owner answer, 21 November 2026): keep one guarded solution line per package; `.slnx` has no wildcard (MSB4014), and no second S3 slice follows." Owner decisions 24j and 24k, cited in the same story bullet, govern generated wire code and the wire programme, not the package list. No later owner decision on the solution file was found (search of the readiness folder for "slnx" and "solution file").
- **New refusals against delivered content.** Snap mouth locators per scene: BallDetector, Funnel, Pipe, PipeBend45, PipeBend90 and PoweredGate have 2 each, all within 1–4. The coordinate-driven `LocalRotationZ` bindings are Clutch (two), Conveyor, Windmill and Fan; G4 converts all five, and none stays to trip D19's refusal. `col_` visibility is in E2.
- **Glyph sidecars.** `elements/Pipe/icon.svg.import` is `[remap] importer="keep"`, committed by Stories 9A.14 and 9A.18 (`0645f57d`). Godot is installed at `/opt/homebrew/bin/godot`.
- **Derivations moved from the contract.**
  - D12: each sample's direction is normalize(−n + u·right + v·forward); |u|, |v| < 1 keeps it pointing into the bed. Entries are committed interaction state, as sensor-volumes D14 does for passages.
  - D15: the capture angle lies in (0°, 90°]; the pose and bore come from the locator. A capture applies the same way to the mover and to the target.
  - D18: Wrap's pitch is High − Low. The NN4 charge bar uses `ClampToEndpoints` or `Normalize` on the Prismatic coordinate. BH-8 (`CommittedStoredFraction`, already 0..1) needs neither.
  - D20: `GpuBodyId` → `BodyId`. `tools/WireContract/ContractFixture.cs:31` already declares a test-tool `BodyId`, which G5 renames by role. Other renames: `WorkshopGpuProfile`, `WorkshopGpuOperation`, `WorkshopGpuCandidate`, `GpuDeviceOwnership`, `GpuAdmissionException` and `IWorkshopGpuDevice` drop `Gpu` or take `Physics`. A collision takes its role as a suffix, and the implementer records it. The planning docs' `GPU/` path shorthand is historical and is not rewritten.
