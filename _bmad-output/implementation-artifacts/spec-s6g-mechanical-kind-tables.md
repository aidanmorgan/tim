---
title: 'Table-driven mechanical kind routes and S6 closure (S6g)'
type: 'refactor'
created: '2026-11-24'
status: 'done'
baseline_revision: 'cf3b862ba319da45eaa0f750c240854e3a2b0cfe'
review_loop_iteration: 0
followup_review_recommended: false
context:
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
  - '{project-root}/_bmad-output/implementation-artifacts/spec-s6d-signal-node-route-tables.md'
warnings: []
deferred: []
---

<a id="s6g-planning-record"></a>
## Planning record

- **Replanned 20 December 2026** by the implementation owner (agent `af5ec64e42c5d67d4`, launched without isolation in the worktree `lane-basketball-seam-flush`, branch `s6g`) on main `cf3b862b`, which contains S6d, EL-223 and every slice before them. S6e (candidate `2ff130f2`, review fixes `c537672f`) and S6f are not on main; they publish before this slice, and the coordinator has this slice merge them at its publication token and re-run G6 there. No planning scout or implementer subagent was dispatched: the coordinator directed owner planning, and the planning Scoped Pass is the coordinator's. Review (step 04) is the coordinator's.
- **Owner direction (19 December 2026): swing big.** One complete candidate in one pass. Engine design is delegated; each decision below is "Decided 20 December 2026 by implementer under owner delegation" unless it cites another authority.
- The [sixth audit](../../docs/planning/elements/readiness/audits/audit-s6g-6.md) B1 to B8 and N1 to N7, the S6e review lessons the coordinator relayed (every per-value comparison a column, a guard through every production lookup with exactly-one rows, refusal types unchanged, unreachable rechecks deleted consistently, rows a behaviour test tells apart, no performance gate, Anvil on the exact text) and owner decisions 24h and 24w are applied; [Spec Change Log](#spec-change-log) row 1 lists each.
- **Planning self-check (implementer):** every citation below was re-read on `cf3b862b` on 20 December 2026. Before any production edit: the AC1 measurement (CA1502 at 12, 330 entries, `.tools/s6g-evidence/cc12/`), the AC5 baseline (five runs, `.tools/s6g-evidence/ac5/`, from an unmodified `git archive` of `cf3b862b`), the S6 closing inventory on the baseline (`.tools/s6g-evidence/g6/baseline-*.jsonl`, grouped in `baseline-grouped.txt`) and the undefined-value site list (below). Raw evidence is under `.tools/` (not committed); summaries are in the [run log](run-logs/spec-s6g-mechanical-kind-tables.md).

<intent-contract>

## Intent

**Problem:** Joint coordinate kinds, continuous-work input kinds, body-target and target-selector kinds and mechanical value sources are routed by hand switches, ternaries and per-value comparisons in Abstractions, the bundle validators, the wire codec, the physics and supply compilers, airflow scene validation, the physics ABI and the simulation's per-substep airflow payment (`WorkshopPhysicsEngine.RowAirflow.cs:197` `RowAirflowPayer`) and per-tick transmission binding (`WorkshopPhysicsEngine.cs:650` `BindCoordinate`). `ENGINE-JOINT-KINDS`, `ENGINE-SUPPLY-DEMAND` and the fluid engines add values to these enums. This slice is also the last of S6: its closing run of the inventory closes the story (owner decision 24h, coordinator decision 42).

**Approach:** One static table per enum per layer that reads it, keyed by the enum, with one row per value; each site reads a row column and keeps its own miss branch. A new kind, input, target or source is one row per table. Behaviour, refusals, the wire schema and package declarations are unchanged.

## Boundaries & Constraints

**Always:**
- Every value of `CoordinateKind` (2: `Revolute`, `Prismatic`), `ContinuousWorkInputKind` (3: `Store`, `Electrical`, `Coordinate`), `BodyTargetKind` (3: `NamedBody`, `AllDynamic`, `AllPayloads`), `TargetSelectorKind` (3: `AllDynamic`, `AllPayloads`, `Named`) and `MechanicalValueSource` (4: `Constant`, `Parameter`, `Product`, `NegatedParameter`) has exactly one row in each of its tables; a duplicate row throws when the table is built (Add-style initializers, never index initializers that overwrite).
- An undefined value answers each site as that site answers it today (type and message), except the recorded deviations D9 (a parameter ratio whose driving kind is undefined is also refused on `.Ratio`, beside the `.Coordinates` refusal the entry already gets) and D12 (`ActuatorOwner`'s unreachable miss, a consumer with no coordinate, throws `ArgumentException` instead of `Single`'s `InvalidOperationException`); the miss branch stays at the site and no lookup helper unifies the refusals. One admission change is also recorded (review M1, D8): a plain travel that carries a product is refused at bundle validation instead of passing validation and throwing at compile.
- Coordinates, airflow payment, contact and residence targets and mechanical values are unchanged for every delivered package and lesson; the schema's field set and the ABI layout are unchanged.
- The per-tick and per-substep lookups (airflow payer and store share, transmission binding, target membership) read a dense array (D2), allocate nothing new and use no reflection.
- Tables are built once from static data; no runtime enum enumeration in production. A table read by Bundle lives in Abstractions or Bundle; engine and Simulation rows live in Core (`engine/gpu/`, `CuriousContraptions.Simulation/`), reachable by the test project through the existing `InternalsVisibleTo`.

**Never:**
- A new joint kind, input kind, target kind or value source (owned by `ENGINE-JOINT-KINDS` and `ENGINE-SUPPLY-DEMAND`); merging enum declarations; a change to the wire schema, element packages or any contact, support or geometry law.
- A second dispatch path, a default row, a test-only accessor, suppressions, hashes, mutants, browser runs, or a performance acceptance gate beyond the story's must-not-regress statement (AC5).
- Adding an enum to S6 beyond the inventory: an enum the closing run prints that is in neither list goes to the coordinator, not tabled here.

## I/O & Edge-Case Matrix

| Row | Input / State | Expected Output / Behavior | Error Handling |
|-----|--------------|---------------------------|----------------|
| G1 | For each `CoordinateKind`, one real scene of the Wound spring (its transmission drives `Revolute` and is driven `Prismatic`, `WoundSpringElementDeclaration`), the Linear pusher (supply drive `(Prismatic, 0)`) and the Motor (supply drive `(Revolute, 0)`), compiled, wire round-tripped, admitted and Run | Each coordinate of that kind names a joint of that kind (compiled transmission ends and supply drive consumers), keeps its kind and identity through the wire and the ABI read, and the Run binds it (the Wound spring's prismatic coordinate and the Motor's revolute coordinate are bound every tick without fault) | Control: a transmission end one past its kind's joint count is refused by the bundle (`.Coordinates`); boundary: the last joint index is admitted |
| G2 | For each `ContinuousWorkInputKind`, the Fan with that supply mode, its payer connected, pushing a ball | The input compiles and reads back as its kind, pays its own source (store: the Fan owns a store and it falls; electrical: the Fan owns no store and its linked battery falls; shaft: the Fan owns no store and the linked Motor's battery falls) and the jet does work and moves the ball | Control: the same Fan unpaid (unpowered store, unconnected battery or Motor) does no work, so for a shaft input the link, not the Motor running, pays |
| G3 | For each `TargetSelectorKind`, the selector through `WorkshopPhysicsCompiler.ResolveTarget` with a level puzzle naming a target, then membership of a plain dynamic ball, a payload ball and the named ball through `BodyTargetSet.Contains` and `PhysicsGpuAbi.MatchesTarget` on the admitted world; for each `BodyTargetKind`, whether a contact trigger declaration admits it | `AllDynamic` selects every dynamic body, `AllPayloads` only capture targets, `Named` only the named body; the trigger admits `NamedBody` and `AllDynamic` and refuses `AllPayloads` | Boundary: `AllPayloads` in a scene with no payload selects none |
| G4 | For each `MechanicalValueSource`, a field of a real package read by each of ten readers: `MechanicalValue.Evaluate`, the bundle's `Value` (slider compression), `CaptureValue` (slider stiffness), `HingeConstant` (hinge stiffness), `DriveValue` (hinge drive target speed), `MechanicalValueDomain.TryRange` through the airflow source's maximum power, `ValidRatio` and `ValidCloseSeconds` (transmission), `ValidTravel` (driven surface) and `RunControlBindings` (the parameter's binding) | The reader admits or refuses the source exactly as derived from its rule (table in the test); the admitted value evaluates to the declared constant, the parameter, its negation or the product | Refusals keep their `BundleError` path and the evaluate message "Invalid or unresolved mechanical value." |
| G5 | Undefined values at each reachable site in the [undefined-value site list](#undefined-value-site-list) | Refused at the site as before | The type and message the list names |
| G6 | The S6 closing inventory commands (delivery-batches "S6 closing inventory procedure") on the candidate | Every grouped site of an in-scope enum is a table lookup, a kept single-member reference, a justified exclusion or a bounded validity/argument check (run log); every in-scope enum of S6c to S6g has its route test | A printed enum in neither list goes to the coordinator before review |

</intent-contract>

## Code Map

Baseline `cf3b862b`. Every line below was read there on 20 December 2026. Review tier: **engine**.

**Coordinates (`CoordinateKind`, `CuriousContraptions.Abstractions/PortDescriptor.cs:43`):**
- `CuriousContraptions.Abstractions/ConstraintCoordinateReference.cs:30-39` -- `Validate` switch.
- `engine/gpu/WorkshopWireFlatBuffers.Compiled.cs:65-70` `CoordinateIdentity`, `:72-77` `DecodeCoordinate` (behind `ObservationEnum<CoordinateKind>`, `WorkshopWireFlatBuffers.Observation.cs:54`).
- `CuriousContraptions.Bundle/BundleValidator.cs:356-372` -- the coordinate switch inside `PresentationBindingActuator`.
- `CuriousContraptions.Bundle/MechanicalTransmissionValidation.cs:48-54` `ValidCoordinate`, `:56-58` `RatioUnit` (two-way else).
- `CuriousContraptions.Bundle/SupplyBundleValidation.cs:111-118` `Driven` (both kinds enumerated in sequence; read at `:19`, `:35`, `:96`).
- `engine/gpu/WorkshopPhysicsCompiler.cs:398-404` `ResolveCoordinate`; `engine/gpu/WorkshopSceneCompiler.cs:19-26` `ResolveActuator`; `engine/gpu/WorkshopSupplyCompiler.cs:94-99` (the two `SupplyDriveTarget { Coordinate.Kind: ... }` cases inside the `:92` descriptor-type switch, which stays; S6e owns that switch's node half at `:70-82`).
- `engine/gpu/PhysicsGpuAbi.Constraints.cs:556-570` `WriteWorkWindowAdmission` (if/else), `:599-602` the tag check in `ReadMechanicalTransmission`, `:624-626` `CoordinateSlot` (ternary), `:628-634` `ReadCoordinate`.
- `engine/gpu/WorkshopCompiledScene.cs:157-163` `OwnsJoint` (if/else).
- `CuriousContraptions.Simulation/WorkshopPhysicsEngine.cs:650-658` `BindCoordinate` (per tick, from `ReadTransmissions` `:660`).

**Continuous-work inputs (`ContinuousWorkInputKind`, `AirflowValues.cs:19`):**
- `CuriousContraptions.Abstractions/AirflowValues.cs:65-81` `ContinuousWorkInput.Validate` (shaft-rating check `:71`, switch `:73-79`); `:111` `AirflowSourceDeclaration.Validate` (`== Coordinate`); descriptors `:27-42`.
- `CuriousContraptions.Bundle/AirflowDomain.cs:128-147` `Input` (descriptor-type switch).
- `engine/gpu/WorkshopPhysicsCompiler.Airflow.cs:69-87` `CompileInput` (descriptor-type switch).
- `engine/gpu/AirflowSceneValidation.cs:106-131` `Input` switch; `:95` `== Electrical`.
- `engine/gpu/PhysicsGpuAbi.Airflow.cs:93-111` `WriteAirflowInput` (three per-kind comparisons), `:128` `!= Coordinate` (`ReadAirflow`), `:157` `!= Store` (`ReadAirflowStoreDebits`); `engine/gpu/PhysicsGpuAbi.Electrical.cs:161` `== Electrical`.
- `engine/gpu/WorkshopCompiledScene.cs:183` `== Store`; `engine/gpu/SupplyRoute.cs:487` `!= Electrical` (S6e's file; this hunk is not in S6e's diff).
- `CuriousContraptions.Simulation/WorkshopPhysicsEngine.RowAirflow.cs:170` `!= Store` (`ShareAirflowStores`, per substep), `:197-222` `RowAirflowPayer` (per substep); `WorkshopPhysicsEngine.Supply.cs:81` `== Electrical` (per tick).

**Targets (`BodyTargetKind`, `ContactWorkDeclarationValues.cs:42`; `TargetSelectorKind`, `TargetSelector.cs:5`):**
- `CuriousContraptions.Abstractions/ContactWorkDeclarationValues.cs:45-49` `BodyTargetSet.Validate`, `:50-56` `Contains`.
- `engine/gpu/PhysicsGpuAbi.Interactions.cs:11-21` `TryDecodeTargetKind`, `:31-32` `HasTargetSlotShape`, `:65`, `:69` (`ReadTargetMembership`), `:239`; `engine/gpu/PhysicsGpuAbi.cs:124`, `:135`, `:147`, `:495-505` `ValidateTriggerDeclaration` (`AllPayloads` refused, `NamedBody` self-target refused); `PhysicsGpuAbi.ContactWork.cs:18`; `PhysicsGpuAbi.Chambers.cs:28`.
- `engine/gpu/ChamberSceneValidation.cs:26`; `engine/gpu/PhysicsDeclarations.cs:399`, `:428`, `:439`; `engine/gpu/CompiledIdentityMap.cs:105`.
- `engine/gpu/WorkshopPhysicsCompiler.cs:663-668` `ResolveTarget`, `:682-686` `TryResolveTarget`, `:688-698` `SelectTarget`.
- `CuriousContraptions.Bundle/ChamberActuatorValidation.cs:43`, `BundleValidator.cs:1001-1012` `ValidateTargetSelector`, `SignalBundleValidation.cs:203-204`.

**Value sources (`MechanicalValueSource`, `MechanicalContractValues.cs:169`):**
- `CuriousContraptions.Abstractions/MechanicalContractValues.cs:178-187` `MechanicalValue.Evaluate`; `MechanicalProduct.cs:12-22` `MechanicalOperand.Evaluate`.
- `CuriousContraptions.Bundle/MechanicalValueDomain.cs:12-24` `TryRange`, `:26-40` `ProductRange`, `:42-60` `ScalarRange`, `:62-70` `SliderTravel` (its `Source == Product` check is redundant: `TryRange` in metres refuses a product, D8).
- `CuriousContraptions.Bundle/BundleValidator.cs:832-844` `CaptureValue`, `:848-852` `HingeConstant`, `:901` and `:915` (initial angle, continuous stiffness), `:938-949` `DriveValue`, `:951-961` `Value`.
- `CuriousContraptions.Bundle/MechanicalTransmissionValidation.cs:60-72` `ValidRatio`, `:75-87` `ValidCloseSeconds`; `DrivenSurfaceValidation.cs:47-56` `ValidTravel`.
- `CuriousContraptions.Bundle/RunControlBindings.cs:21`, `:26-30` `Matches`, `:99`; `engine/gpu/DeclaredPhysics.cs:100` (S6e changes the files, not these lines except `RunControlBindings.cs:21`, which S6e moves into its lane binder rows).

**Kept single-member references** (each a bounded validity/argument check: the site requires one coordinate kind because the declaration it validates is defined only for that kind, so no other kind's behaviour is chosen there; line numbers on the merged tree): `BundleValidator.cs:426` (a drive port is revolute), `DrivenSurfaceValidation.cs:20`, `CoordinateTravelDomain.cs:16`, `AirflowDomain.cs:170`, `RotaryAirflowDomain.cs:22` (revolute sources), `ClippedExtrusionValidation.cs:23`, `PrismaticRetentionValidation.cs:25`, `SupplyBundleValidation.cs:95`, `PhysicsDeclarationValues.cs:47` (prismatic carriers), `engine/gpu/WorkshopConnections.cs:169`, `engine/gpu/ElementPortCatalogue.cs:146` (revolute shaft ports), `engine/gpu/WorkshopSceneCompiler.cs:86`, `ui/WorkshopConfiguration.cs:161` (drive-target lanes, D12), `engine/gpu/MechanicalLinkPresentation.cs:49` (S6e's: a rim names a revolute joint, so only a revolute drive's row can carry its coordinate before `RevoluteJoint` is read), `engine/gpu/WorkshopSimulation.cs:626` (S6e's: admission retains no revolute travel, D12). `engine/gpu/DeclaredPhysics.cs:104`, `ConstraintCoordinateReference`'s constructors and the element packages construct values, not comparisons.

**New and records:**
- `CuriousContraptions.Abstractions/MechanicalKindRoutes.cs` -- new: `CoordinateKinds`, `ContinuousWorkInputs`, `BodyTargets`, `TargetSelectors`, `MechanicalValueSources`.
- `CuriousContraptions.Abstractions/DenseRoutes.cs` -- new, byte-identical to S6e's `c537672f` copy (D2).
- `CuriousContraptions.Bundle/PackageCoordinates.cs` -- new: `PackageCoordinates` (keyed rows and the declaration-ordered `Ordered` list). The other Bundle tables sit in the classes that read them: `AirflowDomain.InputRoutes` and `MechanicalValueDomain.Ranges`.
- No new engine or Simulation file: each engine table sits in the existing class that reads it (`WorkshopPhysicsCompiler.CompiledCoordinates` and `.CompiledAirflowInputs`, `AirflowSceneValidation.InputAdmission`, `PhysicsGpuAbi.CoordinateSlots` and `.AirflowInputSlots`, `WorkshopCompiledScene.JointOwners`, `WorkshopPhysicsEngine.CoordinateBindings` and `.AirflowPayers`), so `CuriousContraptions.Core/RuntimeSources.props` is unchanged.
- `CuriousContraptions.tests/MechanicalKindRouteTests.cs` -- new: the guard, G1 to G5 (staged with `git add`).
- This contract, its run log, `sprint-status.yaml` (`s6g-mechanical-kind-tables`), `TODO.md` (this slice's lines). Story S6's close-out in `delivery-batches.md` and the deferred S6 item are written at publication, after S6e and S6f land ([draft](#s6-close-out-draft)).

Direct consumers keep their signatures. Coordinate tests: `MechanicalCoordinateBindingsTests`, `CoordinateTravelGeneralityTests`, `ClutchTests`, `WoundSpring*Tests`; inputs: `AirflowRuntimeTests` (files `AirflowGeneralityTests.cs`, `AirflowSupplyIntegrationTests.cs`), `FanIntegrationTests`, `AirflowShaftRatingTests`; targets: `ContactWorkInstanceTests`, `InteractionTargetTests`, `IndependentResidenceGuideTests`; values: `BundleValidatorTests`, `WoundSpringContractTests`, `MechanicalProductAdmissionTests`.

### Capability probe

All routes exist; nothing in a solver law, the worker ABI layout, the wire schema or a shared presentation contract changes. Present: every site above. Present, untested: that every value of the five enums has exactly one row in every table; this slice adds the guard and G1 to G5, and G6 for the whole of S6.

### Decisions

Each "Decided 20 December 2026 by implementer under owner delegation".

- **D1 Rows per layer.** Abstractions: `CoordinateKinds` (row: `Valid`, `Identity`, `Of`), `ContinuousWorkInputs` (`Valid`, `CarriesShaftRating`, `PaysFromStore`, `PaysFromSupply`), `BodyTargets` (`Named`, `RequiresCaptureTarget`, `AdmittedByContactTrigger`), `TargetSelectors` (`Selects`, a `BodyTargetKind`; a selector names a target when its selected kind is `Named`), `MechanicalValueSources` (`Evaluate`, `Operand`, `ReadsConstant`, `ParameterSign`; a source is plain, admitted where neither a sign nor a product applies, exactly when it has an operand evaluator). Bundle: `PackageCoordinates` (`Count`, `HasDrive`, `CrossRatioUnit`, `ExcludedActuator`, `DriveOptionalActuator`, plus the declaration-ordered row list `Ordered` that `Driven` reads), `AirflowDomain.InputRoutes` (validate), `MechanicalValueDomain.Ranges` (range reader). Engine: `WorkshopPhysicsCompiler.CompiledCoordinates` (`Count`, `Reference`; its first-candidate `Consumer` column moved to S6e's consumer table at the merge, D5), `WorkshopPhysicsCompiler.CompiledAirflowInputs` (compile), `AirflowSceneValidation.InputAdmission` (admit), `WorkshopCompiledScene.JointOwners` (owns), the ABI `CoordinateSlots` (`Slot`, `Read`, `Bodies`) and `AirflowInputSlots` (write). Simulation: `CoordinateBindings` (bind), `AirflowPayers` (pay).
- **D2 Table storage.** Cold tables are `FrozenDictionary` built from an Add-initialised `Dictionary` (a duplicate throws at type initialisation). The Abstractions kind tables (`CoordinateKinds`, `ContinuousWorkInputs`, `BodyTargets`, `TargetSelectors`, all read per tick or per substep through their helpers) and the Simulation tables (`CoordinateBindings`, `AirflowPayers`) use `DenseRoutes<TKey,TRow>`, copied byte-identical from S6e's `CuriousContraptions.Abstractions/DenseRoutes.cs` at `c537672f` (with its `.uid`) so the add/add merge is clean; if S6e publishes a different text, the merge takes S6e's. `MechanicalValueSources` (read at bundle validation and at evaluation) is a `FrozenDictionary`.
- **D3 Descriptor kinds.** `AirflowInputDescriptor` declares its `ContinuousWorkInputKind` with S6e's pattern (`private protected virtual ContinuousWorkInputKind? DeclaredKind`, public `TryGetKind`); not serialised, so the JSON field set is unchanged. The bundle and compile rows cast the descriptor inside the row; an undeclared descriptor type meets the site's miss branch with its existing message.
- **D4 Presentation actuator.** The revolute row excludes `PrismaticDrive` and lets `RevoluteAngle` bind an undriven hinge; the prismatic row excludes `RevoluteAngle` and lets none bind undriven; a flavour outside the enum keeps today's answer (only the excluded and drive-optional members are named).
- **D5 Supply drive targets.** `WorkshopSupplyCompiler` keeps its descriptor-type switch (S6e's Never list, `spec-s6e-supply-control-port-route-tables.md:44`, and its D7: record-type switches, not enum keyed). At the merge (review F3) S6e's `SupplyConsumerRoutes` is the one owner of the consumer-coordinate pairing: its rows are built once, and `TryGetDrive` is their coordinate column's inverse, built with Add, so a coordinate kind claimed by two consumer kinds throws when the table is built. `CompiledCoordinates` lost its `Consumer` column; `WorkshopPhysicsCompiler.TryDriveConsumer` makes a drive consumer from the inverse, the consumer row's `Of` and the coordinate row's `Identity`, for the supply compiler and actuator resolution, and each caller keeps its own refusal. The guard checks that every `CoordinateKind` has exactly one drive consumer, which drives it back.
- **D6 Target membership.** `Contains` and the ABI read data columns, not delegates; `TryDecodeTarget` is table membership after a byte range check and returns the kind's row, which every later step of the same call takes as an argument (one lookup per `MatchesTarget` call; review F1), and `BodyTargetRoute.Contains` is the one membership rule that `BodyTargetSet.Contains` and the ABI share; `ValidateTriggerDeclaration` reads `AdmittedByContactTrigger` (audit B3: the two-member rule is a chain; the delivery-batches keep-rule covers pure range forms only).
- **D7 Payer rows.** `AirflowPayers` rows take the engine instance (`static` lambdas, a span delegate type); an undefined input kind still pays nothing (-1). The store share, the electrical lane and the store-debit read use the `PaysFromStore` and `PaysFromSupply` columns.
- **D8 Deleted rechecks.** `SliderTravel`'s `Source == Product` (covered by `TryRange`'s product row, which admits only watts). `DecodeCoordinate`'s and `ReadCoordinate`'s miss arms stay as the lookups' required else, with their messages; each is unreachable behind `ObservationEnum<CoordinateKind>` and the tag check respectively (run log). The ABI's coordinate slot sites (`WriteWorkWindowAdmission`, `CoordinateSlot`, `ReadCoordinate`) each keep their own lookup and miss branch; the first candidate's shared `CoordinateSlotRow` helper was inlined (review F7), because the boundary keeps the miss branch at each site and no lookup helper unifies the refusals. The plain-field rule `PlainBuildOnly` refuses a plain source that carries a product, so its callers keep no product check of their own (review M1).
- **D9 Accepted deviation.** `RatioUnit` checks `driving == driven` first, so two ends of one undefined kind read as dimensionless; an undefined driving kind beside a different driven kind has no row, so a parameter ratio is also refused (`.Ratio`) beside the `.Coordinates` refusal the entry already gets; a constant ratio is unchanged. Reachable only for an entry the bundle already refuses on `.Coordinates`; G5 pins it.
- **D10 AC5.** The story acceptance (owner decision 3a, coordinator decision 42) needs a measured before and after on a reference scene; lesson 6 and the playable-first ruling forbid a performance gate, so AC5 is a recorded, non-gating paired measurement (Debug build, interleaved candidate and baseline runs attributed by DLL path), with no allocation gate (audit B4's allocation clause dropped). The first candidate's record transposed runs 1 to 4 and hid a per-call regression in `MatchesTarget` (review F1); the regression was repaired (D6) and re-measured (run log E5, E8).
- **D11 G4 width.** Ten readers times four sources (audit B6), each reader reached through its production entry point (`BundleValidator.Validate`, `MechanicalValue.Evaluate`, `MechanicalValueDomain.TryRange`, and the public `RunControlBindings.Lanes` and `RunControlBindings.IsBoundToNonLane`, which reach the private `IsBoundToMechanicalFeatures`).
- **D12 S6e's coordinate comparisons at the merge (review F2).** `WorkshopDeclaredPresentation`'s actuator owner reads the consumer row's coordinate, that kind's `CoordinateKinds` row and the ABI `CoordinateSlots` row's `Bodies` (no per-kind ternary); its miss, a consumer with no coordinate, now throws `ArgumentException` ("An actuator binding names a consumer with no coordinate.") where the merged parent's ternary fell into `Single`'s `InvalidOperationException`, an accepted deviation like D9 that no input reaches, because `ResolveActuator` yields only drive consumers. `WorkshopSimulation.cs:626`'s admission check is kept as S6e left it: its message names revolute travel, the one coordinate whose committed value is travel counted from admission, and no test could tell the rows of a column apart (no admitted slider is shown away from zero), so a column would claim more than it proves. `MechanicalLinkPresentation.cs:49` is kept (above). The drive-target lane literal (`WorkshopSceneCompiler.cs:86`, `ui/WorkshopConfiguration.cs:161`) is kept rather than carried by the lane row: every consumer of that lane, from `IRunControlServices.Slot` and `Read` to the lane table's slot rules and `RunControlRow`, types its joint as `RevoluteConstraintId`, so the check confirms the argument of a revolute-typed API and chooses no other kind. A lane row's coordinate kind would be cosmetic until a lane drives a second joint type, which would change that API.

<a id="undefined-value-site-list"></a>
### Undefined-value site list

Written from `cf3b862b` before any edit. Reachable sites are G5 cases (`MechanicalKindRouteTests.UndefinedValuesAreRefusedAtEverySite`); an unreachable site names the upstream check that refuses first.

| # | Site | Undefined input | Today's answer | G5 |
|---|---|---|---|---|
| 1 | `ConstraintCoordinateReference.Validate` | `default` (kind 0) | `ArgumentException` "Invalid constraint coordinate reference." | yes |
| 2 | `MechanicalTransmissionValidation.ValidCoordinate` | transmission end kind 9 | `BundleError` `OutOfRange` `<id>.Transmissions.Coordinates` | yes (with D9) |
| 3 | `BundleValidator.PresentationBindingActuator` | actuator kind 9 | `OutOfRange` `<id>.Presentation...Actuator` | yes |
| 4 | `WorkshopPhysicsCompiler.ResolveCoordinate` | scoped entry, transmission end kind 9 | `ArgumentException` "Unsupported constraint coordinate." | yes |
| 5 | `WorkshopSceneCompiler.ResolveActuator` | scoped entry, actuator kind 9 | `ArgumentException` "Unsupported or out-of-range actuator coordinate." | yes |
| 6 | `WorkshopSupplyCompiler` consumer | scoped entry, drive target kind 9 | `ArgumentException` "Unknown supply consumer target." | yes |
| 7 | `PhysicsGpuAbi.ReadMechanicalTransmission` | world driving kind 9 | `ArgumentException` "Undefined mechanical transmission ABI tag." | yes |
| 8 | `WorkshopWireFlatBuffers.DecodeCoordinate` | wire kind 9 | refused first by `ObservationEnum<CoordinateKind>` (unchanged) | no: unreachable arm |
| 9 | `CoordinateIdentity`, `CoordinateSlot`, `WriteWorkWindowAdmission`, `OwnsJoint`, `ReadCoordinate` | a declaration coordinate of kind 0 | refused first by `ConstraintCoordinateReference.Validate` in each declaration's validation, or by the tag check (#7) | no |
| 10 | `WorkshopPhysicsEngine.BindCoordinate` | engine-owned world kind | refused first by admission (#7) | no |
| 11 | `ContinuousWorkInput.Validate` | kind 9, no shaft rating | `ArgumentException` "Invalid exact continuous-work input." | yes |
| 12 | `AirflowDomain.Input` | descriptor type with no declared kind | `ArgumentException` "Unsupported airflow input." | yes |
| 13 | `WorkshopPhysicsCompiler.CompileInput` | scoped entry, same descriptor | `ArgumentException` "Unknown continuous-work input." | yes |
| 14 | `AirflowSceneValidation.Input` | declaration kind 9 | refused first by `AirflowSourceDeclaration.Validate` (`AirflowSceneValidation.cs:33`, #11) | no |
| 15 | `WriteAirflowInput`, `RowAirflowPayer`, `ShareAirflowStores`, the supply and debit reads | world kind 9 | refused first by admission (#11) | no |
| 16 | `BodyTargetSet.Validate` | kind 9 | `ArgumentException` "Invalid declared body target set." | yes |
| 17 | `BodyTargetSet.Contains` | kind 9 | `ArgumentException` "Undefined target policy." | yes |
| 18 | `PhysicsGpuAbi.MatchesTarget` | raw kind 9 | `ArgumentException` "Target policy does not name admitted bodies." | yes |
| 19 | `WorkshopPhysicsCompiler.ResolveTarget` | selector kind 9 | `ArgumentException` "Undefined target selector kind." | yes |
| 20 | `BundleValidator.ValidateTargetSelector` | interaction selector kind 9 | `BundleError` `UndefinedEnum` on `.Kind` | yes |
| 21 | `ChamberActuatorValidation.ValidRegion`, `SignalBundleValidation.ValidateContactNode` | selector kind 9 | their `OutOfRange` refusals | yes (two) |
| 22 | `ValidateTriggerDeclaration`, `CompiledIdentityMap.MatchesTarget`, the `NamedBody` writers | kind 9 | refused first by `BodyTargetSet.Validate` (#16) in each declaration | no |
| 23 | `MechanicalValue.Evaluate` | source 9 | `ArgumentException` "Invalid or unresolved mechanical value." | yes |
| 24 | `MechanicalOperand.Evaluate` | source 9 | `ArgumentException` "Invalid mechanical product operand." | yes |
| 25 | `MechanicalValueDomain.TryRange` | source 9 | `false` | yes |
| 26 | `BundleValidator.Value` (slider compression) | source 9 | `UndefinedEnum` on `.Compression.Source` | yes |
| 27 | `BundleValidator.DriveValue` (hinge drive target speed) | source 9 | `UndefinedEnum` on `.Drive.TargetSpeed.Source` | yes |
| 28 | `ValidRatio` | source 9 | `OutOfRange` `.Transmissions.Ratio` | yes |
| 29 | `RunControlBindings` | source 9 bound to the parameter's key | not bound | yes |

AC3's G5 count is the "yes" rows: 24 cases (#21 counts two).

### Merge notes (S6e and S6f publish first)

- **M1** Shared files: `BundleValidator.cs` (S6e: ports; this slice: `:356-372`, `:832-961`, `:1001-1012`), `SupplyBundleValidation.cs` (S6e: `:59-90`; this: `:111-118`), `WorkshopSupplyCompiler.cs` (S6e: `:70-82`; this: `:94-99`), `WorkshopWireFlatBuffers.Compiled.cs` (S6e: `:660-680`; this: `:65-77`), `WorkshopCompiledScene.cs`, `WorkshopSceneCompiler.cs`, `AirflowSceneValidation.cs`, `DeclaredPhysics.cs`, `RunControlBindings.cs` (S6e moves `:21` into its lane binder rows; the column read moves with it). Hunks are local; conflicts resolve by keeping both changes. Done at the merge of `7501b7c3` (run log E9): `RunControlBindings.cs` keeps S6e's `LaneBinders` with this slice's `ReadsPlainParameter(drive.TargetSpeed, key)` in the `RevoluteDriveTarget` row; `AirflowSceneValidation.cs` keeps this slice's `InputAdmission` with S6e's `SupplyNodeRoutes.CarriesLoads` in the Electrical row.
- **M2** Coordinate and consumer kinds: one rule after the merge (D5). Done.
- **M3** `DenseRoutes.cs`: identical add/add (D2). Done: the merge left it unchanged.
- **M4** G6 is re-run on the merged tree and must include S6e's and S6f's tables. Done (run log E9).

### Concurrency

After S6f; last of S6. The new test file is staged with `git add` before the candidate commit.

## Tasks & Acceptance

**Execution:**
1. `.tools/s6g-evidence/` -- the baselines (done before editing): AC1, AC5, G6 and the site list.
2. Abstractions, Bundle, engine and Simulation tables; every listed switch, ternary and per-value comparison deleted.
3. `CuriousContraptions.tests/MechanicalKindRouteTests.cs` -- guard and G1 to G5.
4. The inventory on the candidate -- G6.
5. After-measurements and records.

**Acceptance Criteria:**
- AC1: Given the CA1502-at-12 measurement, when it runs on the candidate, then no changed member reports above its baseline value and no added member above 12; the before and after values of every changed member are in the run log.
- AC2: Given the maintainability gate, when it runs, then both canaries pass and violations are 0.
- AC3: Given the full local round on the merged tree, when it completes, then failures are 0 and skipped are 0 in every project, and the total is the merged main's round plus the cases `MechanicalKindRouteTests` adds: guard 1, G1 13 (2 coordinate round trips, 2 per-kind joint counts, 9 actuator bindings), G2 3, G3 6 (3 selectors, 3 trigger admissions), G4 42 (40 reader-by-source cases, 2 product-carrying travels), G5 24; 89 in all. On the first candidate's tree (76 cases) the round was 9,132 (`CuriousContraptions.tests` 8,272; run log E7).
- AC4: Given the S6 closing inventory on the candidate, when its output is grouped by the procedure's rule, then every grouped site of an in-scope enum is classified (table lookup, kept single-member reference, justified exclusion, bounded validity/argument check or owning slice) in the run log; every in-scope enum of S6c to S6g is listed with its route test; no unclassified capability chain remains.
- AC5 (recorded, non-gating; D10): Given the reference scene (three Fans paid by a store, a battery and a Motor shaft, each pushing a ball; a Wound spring and a powered Clutch; a basket with two balls) and the micro sweep of `PhysicsGpuAbi.MatchesTarget` over its admitted world, when each is timed in five interleaved pairs of Debug-build runs on the baseline and the candidate (`.tools/s6g-evidence/ac5/MechanicalKindPerf.cs`, never committed; each log attributed by its DLL path), then both trees' run medians and medians of run medians are recorded with the load, and any per-call or per-tick difference outside the run-to-run spread is either repaired or entered as deferred work under `ENGINE-TICK-ALLOCATION`.

## Spec Change Log

| # | Date | Change | Why |
|---|---|---|---|
| 1 | 20 Dec 2026 | Replanned on `cf3b862b`: Code Map rewritten; G1 uses the Wound spring (audit B1); the payment is `RowAirflowPayer` (the `ContinuousCommit` files are gone; audit B2's sites re-derived); the trigger, chamber and tag checks are chains (B3); AC5's scene re-aimed at the per-tick sites and its allocation clause dropped (B4, D10); row shapes decided (B5, D1 to D7); G4 is ten readers by four sources through production entry points (B6, D11); G5 is the site list (B7); animation enums stayed with S6c (B8); implicit two-way dispatches tabled (N1); `ResolveTarget`, `MatchesTarget` and the identity map exercised (N3); `MatchesTarget`'s refusal order kept (N7); the S6e lessons applied. | Coordinator decision 43 (replanning at dispatch) and the sixth audit; widens acceptance, cuts none. |
| 2 | 20 Dec 2026 | At implementation: the planned new Bundle and engine route files were not needed (each table sits in the class that reads it; New and records, D1); D2 names the dense tables as built (the four Abstractions kind tables and the two Simulation tables); G5's bundle code is `UndefinedEnum`, the code the entry checks emit (the plan said `InvalidEnum`); D11 names the public `RunControlBindings` entry points; the kept references carry candidate line numbers; G2's payer evidence names the store count and the payer battery per mode. The AC1 repair (run log E2, E4) shares the plain-field rule of three validators in `MechanicalValueDomain.PlainBuildOnly`. | Records follow the code; acceptance unchanged. |
| 3 | 20 Dec 2026 | Review repairs (run log E8): AC5 restated as a recorded, non-gating paired measurement and its transposed record corrected (F1, D10); `MatchesTarget`'s per-call regression repaired with one row lookup (D6); `PlainBuildOnly` owns the carried-product refusal (M1, D8); the guard walks all 256 byte values (M2, L2); independent oracles (L1); D9 corrected (L3); column and per-kind count tests and a discriminating G2 shaft control (L4, F6); `CoordinateSlotRow` inlined (F7, D8). AC3 counts 89 cases and is judged on the merged tree. | Coordinator rulings on the two independent reviews; widens tests, cuts no acceptance. |
| 4 | 20 Dec 2026 | Merge of `origin/main` `7501b7c3` (S6e, S6f) at the publication token (run log E9): conflicts resolved keeping both sides (M1, F4); S6e's consumer table owns the coordinate pairing (D5, F3); S6e's coordinate comparisons tabled or kept with reasons (D12, F2); kept-reference line numbers moved to the merged tree; the S6 close-out text finalised against the merged G6. | Coordinator Part B rulings; acceptance unchanged. |

## Review Triage Log

Two independent reviews of the first candidate `342f10ca` (blind and informed), both Fail, neither finding a behaviour regression. Coordinator rulings of 20 December 2026 under owner delegation; Part A on the candidate, Part B at the publication token on the merged tree.

| Finding | Grade | Resolution |
|---|---|---|
| Blind M1: `PlainBuildOnly` admitted a plain value carrying a product (pre-existing for travel: validation passed, compile threw) | Medium | Fixed: the product check moved inside `PlainBuildOnly`, the two outer checks dropped; `APlainTravelCarryingAProductIsRefused` (Part A) |
| Blind M2: the guard probed only 255, missing the first undefined value and interior holes | Medium | Fixed: 256-value walk, defined ⇔ has a row, for every table (Part A) |
| Blind L1: G3 expectations computed through `BodyTargets.Named` | Low | Fixed: `kind == BodyTargetKind.NamedBody` in `Selected` and the trigger record writer (Part A) |
| Blind L2: keyed tables not walked over undefined values | Low | Fixed with M2 (Part A) |
| Blind L3: the `RatioUnit` comment and D9 missed the `driving == driven` case | Low | Fixed: comment and D9 corrected (Part A) |
| Blind L4: `ExcludedActuator`, `DriveOptionalActuator` and `HasDrive` had no direct per-kind cases | Low | Fixed: `EachCoordinateKindAdmitsItsActuatorBindings`, 9 cases (Part A) |
| Blind Info: informational notes | Info | No change requested by the ruling; none made |
| Informed F1: AC5 record transposed; per-call `MatchesTarget` regression (+34%) | High | Fixed: record corrected, AC5 non-gating (D10), one row lookup per call (D6); re-measured 22.57 against 24.31 ns/call (run log E8) (Part A) |
| Informed F2: S6e's `CoordinateKind` comparisons on the merged tree | High | Fixed at the merge (D12): presentation owner tabled; `WorkshopSimulation.cs:626`, `MechanicalLinkPresentation.cs:49` and the drive-target lane literal kept with reasons (Part B) |
| Informed F3: two owners of the coordinate-to-consumer rule (S6e's consumer table and `CompiledCoordinates.Consumer`) | High | Fixed at the merge (D5): S6e's table owns it, its inverse built with Add, `Consumer` column deleted, guard extended (Part B) |
| Informed F4: textual conflicts in `RunControlBindings.cs` and `AirflowSceneValidation.cs` | High | Fixed at the merge (M1): both sides kept; zero hits for `Source: MechanicalValueSource.Parameter` and `!= SupplyNodeKind.Consumer` (Part B) |
| Informed F5: supply-target type switches cited without S6e's classification | High | Fixed (D5): S6e's Never list (`:44`) and D7 cited (Part B) |
| Informed F6: no `Count` row discrimination; G2 shaft mode not discriminating | High | Fixed: `ATransmissionEndIsBoundedByItsOwnKindsJointCount`; G2 shaft control asserts the Motor's battery falls unpaid too (Part A) |
| Informed F7: `CoordinateSlotRow` unified the refusals against the boundary | High | Fixed: inlined at each site (D8) (Part A) |
| Round-to-commit tie | Record | Recorded in run log E7 |
| Blind recheck Low: `EachCoordinateKindAdmitsItsActuatorBindings` gave both kinds the same driven-then-undriven layout, so a `HasDrive` row swap between the kinds would pass | Low | Fixed: the sliders are undriven then driven and the prismatic cases' indices moved to match; with the rows swapped, the Revolute index-0 joint drive reads the undriven slider 0 and the Prismatic index-1 joint drive reads the undriven hinge 1, so both fail (run log E11) |
| Informed recheck R1: Boundaries and Design Note 1 named only D9; Design Note 6 said nothing was kept beside the tables | Record | Fixed: both name D9, D12 and the M1 admission change; Design Note 6 points to the kept single-member reference list (run log E11) |

<a id="s6-close-out-draft"></a>
## S6 close-out draft (written to the records at publication)

- `docs/planning/invest/delivery-batches.md`, story S6: "**Closed** (S6g, `<published sha>`, <publication date>): every per-capability enum chain of the inventory is a table with a test that every value has a route (S6 first slice to S6g). The closing inventory on S6g's merged tree, which holds S6c to S6g, classifies every remaining site (S6g run log E9: no grouped chain of an S6g or S6f enum; S6e's grouped hits are its classified table rows, argument uses and package declarations; the descriptor-type switches are S6e's record-type exclusions). Timing is recorded and non-gating: S6e's AC4 and S6f's box–plane allocation are deferred to `ENGINE-TICK-ALLOCATION`; S6g's per-call regression was repaired before publication (S6g run log E8)."
- `_bmad-output/implementation-artifacts/deferred-work.md`: the S6 table-driven plumbing item closed with the same reference.
- The published SHA and date are filled in by the publication receipt.

## Design Notes

1. Behaviour and scope: no behaviour change for any delivered package or lesson. Three deviations are recorded, each for an input no delivered content declares: D9 (a parameter ratio with an undefined driving kind is also refused on `.Ratio`), D12 (`ActuatorOwner`'s unreachable miss throws `ArgumentException`) and the M1 admission change (a plain travel carrying a product is refused at validation instead of throwing at compile). Mechanical routing becomes data and S6 closes.
2. Reusable primitive: one row per kind per layer; `ENGINE-JOINT-KINDS` and `ENGINE-SUPPLY-DEMAND` add rows, not branches.
3. Declared composition: packages declare coordinates, inputs, targets and values; the tables key generic enums only and name no element.
4. Execution and ownership: same physics order; immutable static tables; per-tick rows are dense.
5. Generality: G1 to G4 are theories over every value on real delivered parts; a value without a row fails the guard.
6. Forward-only, deleted: every listed switch, ternary, ladder and per-value comparison. What remains beside the tables is the Code Map's kept single-member reference list, each entry a bounded validity or argument check with its reason, including S6e's `WorkshopSimulation.cs:626` and `MechanicalLinkPresentation.cs:49` (D12).

## Verification

Executor: implementation owner. Environment: `PATH=~/.local/share/tim-toolchain/dotnet-10.0.403:~/.local/share/tim-toolchain/node-v26.12.1-darwin-arm64/bin:$PATH`, `DOTNET_ROOT=~/.local/share/tim-toolchain/dotnet-10.0.403`.

**Commands:**
- The CA1502-at-12 measurement (`.tools/s6g-evidence/cc12/`) -- AC1.
- The S6 closing inventory (`.tools/s6g-evidence/g6/scan.sh`, grouped by `group.mjs`) -- AC4.
- The five compiler-log capture commands -- every build succeeds with 0 warnings.
- `dotnet run --file tools/anvil/VerifyPolicy.cs -- --maintainability --project-root .` -- AC2.
- The registration check filter (a test file is added) -- 0 failed, 0 skipped.
- `git add -N` on new files, then `git diff --check cf3b862b` -- clean.
- One full local round -- AC3.
- The AC5 harness, interleaved -- AC5.

### Acceptance-to-test table

No tolerance is chosen: assertions are kinds, identities, counts, selected bodies, admitted or refused fields and refusal messages; the jet's work and the ledgers are compared by sign against the unpaid control.

| Rows | Named discriminating test | Control and boundary | Execution |
|---|---|---|---|
| Guard | `MechanicalKindRouteTests.EveryMechanicalKindHasExactlyOneRowInEveryTable` (architecture guard) | Every byte value 0 to 255: defined ⇔ has a row in every table | passed (run log E8) |
| G1 | `EveryCoordinateKindResolvesRoundTripsAndBinds`, `ATransmissionEndIsBoundedByItsOwnKindsJointCount`, `EachCoordinateKindAdmitsItsActuatorBindings` | Control: one past the last joint refused; boundary: the last admitted; a prismatic end at index 1 refused beside two hinges; each actuator flavour refused on its excluded kind or an undriven joint | passed (E8) |
| G2 | `EveryContinuousWorkInputPaysItsOwnSource` | Control: the unpaid Fan does no work; the unlinked battery stays full; the unlinked Motor still drains its battery | passed (E8) |
| G3 | `EverySelectorSelectsItsBodies`, `AContactTriggerAdmitsItsTargetKinds` | Boundary: no payload, `AllPayloads` selects none | passed (E3) |
| G4 | `EveryValueSourceIsAdmittedByItsReaders`, `APlainTravelCarryingAProductIsRefused` | Each reader's refused sources; a plain travel carrying a product refused | passed (E8) |
| G5 | `UndefinedValuesAreRefusedAtEverySite` | Each site's own message | passed (E3) |
| G6, AC1 to AC5 | Inventory, measurement, gate, full round, timing | Baselines in the run log | AC1 met (E4); AC5 recorded, regression repaired (E5, E8); G6 on the candidate (E6; S6-wide part at the merged tree); G6 on the merged tree (E9); AC2 and AC3 on the merged tree `5c211d64` in E10: 9,313 passed (`CuriousContraptions.tests` 8,453), 0 failed, 0 skipped, as predicted; repeated on the final tree `bc6fc1a0` in E11 with the same totals, as predicted |

## Publication receipt — 20 December 2026

- **Approval.** SnapshotApproval passed on `848874a67bcba5390efd0e9b7fd75abaa6fd2bfd`, from the independent informed reviewer, relayed by the coordinator on 20 December 2026. The blind recheck's one Low (the actuator-binding fixture) and the informed recheck's R1 (records) were fixed in `bc6fc1a0` before the approval.
- **Lineage of `848874a6`.** It is the records-only commit on top of these:
  - `bc6fc1a0`, the recheck repairs and the round's tree;
  - `4708e7eb`, records only;
  - `5c211d64`, the correction that removed the `ZeroAtAdmission` column;
  - merge `998c2bfa`, with parents `8d83e45d` (the Part A review repairs) and `7501b7c3` (main);
  - candidate `342f10ca`, from base `cf3b862b`.
- **Push.**
  - `git ls-remote origin main` before the push returned `7501b7c35a498f595aea1fa150d6bdeee42f933d	refs/heads/main`.
  - `git merge-base --is-ancestor 7501b7c3 848874a6` was true.
  - `git push origin 848874a67bcba5390efd0e9b7fd75abaa6fd2bfd:refs/heads/main` reported `7501b7c3..848874a6`, a plain fast-forward.
  - `git ls-remote origin main` after the push returned `848874a67bcba5390efd0e9b7fd75abaa6fd2bfd	refs/heads/main`.
- **Full local round** on `bc6fc1a0` (run log E11): 9,313 passed, 0 failed, Skipped 0.
  - By project: WorkerAotGuard 17, Coverage 135, BundleElements 334, E2eRunner 374, `CuriousContraptions.tests` 8,453.
  - Registration check 1,060 passed and 0 failed; builds 0 warnings and 0 errors; maintainability PASS; `git diff --check origin/main HEAD` empty.
  - `848874a6` changed only records.
- **Hook totals.** Each of `8d83e45d`, `998c2bfa`, `5c211d64`, `4708e7eb`, `bc6fc1a0` and `848874a6` passed the hook's scoped tests, 151/151, `Skipped: 0`.
- **S6 closed.** The [close-out draft](#s6-close-out-draft) is written to `docs/planning/invest/delivery-batches.md` (story S6, Status) and `deferred-work.md`, with `848874a6` and 20 December 2026.
- **Qualification.**
  - Remote build, Pages artifact and deployment are unverified (owner instruction of 29 October 2026: no CI wait).
  - Performance is pending at its named gate: AC5 is a recorded, non-gating measurement; S6e's AC4 and S6f's box–plane allocation are handed to `ENGINE-TICK-ALLOCATION`.
  - Browser and release qualification are pending until the post-catalogue E2E phase.
