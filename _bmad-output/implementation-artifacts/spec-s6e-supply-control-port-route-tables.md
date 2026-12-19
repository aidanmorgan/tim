---
title: 'Table-driven supply, run-control, port and connection routes (S6e)'
type: 'refactor'
created: '2026-11-23'
status: 'done'
baseline_revision: '198cc979feb3fb5a722c7fd2f9eae790c21186cc'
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

<a id="s6e-first-planning-step"></a>
## Planning record

- **Replanned 20 December 2026** by the implementation owner (agent `ad2ca7ce0de5aaa8c`, launched without isolation in the worktree `lane-tqc-b`, branch `s6e`) on main `198cc979`, which contains S6d, ENGINE-ROW-KERNEL, engine-capture-reaction and test-quality cleanups A to D. EL-223 publishes before S6e (owner order 24w). The [sixth audit](../../docs/planning/elements/readiness/audits/audit-s6e-6.md) F1 to F7 and N1 to N6 and the [fifth audit](../../docs/planning/elements/readiness/audits/audit-s6e-5.md) B1 to B6 and N1 to N8 are applied or rejected below; [Spec Change Log](#spec-change-log) row 1 lists each.
- **Planning self-check (implementer):** every citation was re-read on `198cc979`; the per-member chain scan, AC1 and AC4 baselines and the undefined-value site list were captured before any edit (raw files in `.tools/s6e-evidence/`, not committed; summaries in the [run log](run-logs/spec-s6e-supply-control-port-route-tables.md)). The planning Scoped Pass belongs to the coordinator.

<intent-contract>

## Intent

**Problem:** The supply network, run controls, ports and connections route closed capability enums by hand. On `198cc979`, `engine/gpu/SupplyRoute.cs` names `SupplyNodeKind` in `Validate` (`:22`, complexity 16), `ValidateEdges` (`:44`, 18), `AdmitNode` (`:172`, 23), `AdmitEdges` (`:260`) and the `Active` switch inside `Powered` (`:363`, 15), switches consumer kinds in `ResolveConsumerSlot` (`:233`) and logic operations in `Evaluate` (`:442`), and `TickControlComposition.For` (`:460`) switches run-control lanes. Consumer kinds are switched again in the wire codec, the compiled scene and the presentation read; lanes in seven `RunControlLanes` members and `RunControlBindings.Lanes`; port domains, directions, signal kinds and roles in `ElementPortCatalogue.Admit` (`:112`, 16) and `ValidateRole` (`:173`), in `BundleValidator` (`AllDomains`, `MechanicalPort`, `Port` at 25) and in the activation terminal mapping; connection domains in the engine validator's `else if` ladder and its role-pair rules and in the UI's prompt, labels, status text, colour and width; port directions in the UI's socket choices; parameter units in an 18-arm label switch. `ENGINE-SUPPLY-DEMAND` and the gas, liquid and thermal domains add values to these enums.

**Approach:** Each enum gets one static table per layer whose sites read it (Rows and layers, D10), keyed by the enum. Each site reads a row and keeps its own miss branch. A new kind, lane, role, domain or unit is one row in each of its enum's per-layer tables (Design Note 2). Behaviour, refusals, the wire schema and package declarations are unchanged.

## Boundaries & Constraints

**Always:**
- Every value of `SupplyNodeKind` (4), `SupplyConsumerKind` (3), `SupplyTerminal` (4), `LogicGateOperation` (5), `RunControlLane` (2, from 1), `RunControlValueKind` (2, from 1), `SimulationDomain` (the 6 single domains; `None` and combinations have no row), `WorkshopConnectionDomain` (4, from 1), `PortDirection` (3), `PortSignalKind` (2), `PortRole` (13, from 1), `WorkshopPortDirection` (3), `WorkshopSignalKind` (2) and `ParameterUnit` (18) has exactly one row in each per-layer table of its enum (Rows and layers, D10). The named architecture guard `EveryClosedValueHasExactlyOneRoute` reaches each per-layer table through its production path: a direct lookup where the table exposes one, otherwise by running the compiler or validator that reads it over declarations that use every value.
- A value with no row answers each site as it answers on the baseline; the miss branch stays at the site. The [run log's undefined-value site list](run-logs/spec-s6e-supply-control-port-route-tables.md#undefined-value-sites) (27 observable sites, captured on `198cc979`) is the E6 case list; sites no input can reach are listed there as review-only.
- `SimulationDomain` admits a combination only as today: `Audio` and `Electrical | Signal` stay refused as `BundlePortsTests` pins, and `Mechanical | Electrical` and bit `1 << 6` are refused `UnsupportedDomain` (E6).
- Supply resolution, run-control admission and application, port admission, connection validation and choices, and unit labels are unchanged for every delivered package and lesson.
- `WorkshopActivationCompiler.Edges` (`SignalTerminal` to `PortRole`) and `ActivationNetwork.ValidateEdges`/`AdmitsEdge` (`PortRole` to `SignalTerminal`) read one `PortRole` column and its inverse.
- Tables are built once from static data; per-tick supply rules are resolved per node at graph construction; no reflection or runtime enum enumeration in production.

**Never:**
- The N-input boolean node, deleting `FirstIn`/`SecondIn`, socket glyphs (`ENGINE-CAPABILITY-INSTANCES`); drive request lanes and debit (`ENGINE-ROW-KERNEL`); new consumer or source kinds (`ENGINE-SUPPLY-DEMAND`).
- A wire-schema change, a package or declared-port change; tabling `WorkshopSupplyCompiler.cs:70` and `:89` or `SupplyBundleValidation.ValidTarget` (descriptor or target record-type switches, not enum keyed).
- A second dispatch path beside a table, a default row, a test-only member on a production type, suppressions, hashes, mutants or browser runs.

## I/O & Edge-Case Matrix

| Row | Input / State | Expected Output / Behavior | Error Handling |
|-----|--------------|---------------------------|----------------|
| E1 | The Exactly-one machine (`ElectricalXorTests.SwitchMachine`: Battery source, Switch contact, XOR logic gate, Powered gate consumer) compiled and run | Each node kind plays its part: the source supplies, the contact closes on its ball, the gate goes active, the consumer's supply closes | Control: before the contact closes, nothing downstream is active |
| E1b | Every (source kind, target kind, terminal) edge, plus an undefined terminal, through `new SupplyTopology` and `new CompiledSupplyGraph`; expectation written in the test from the electrical rules (sources, contacts and gates supply; contacts, consumers and gates take PowerIn; only gates take FirstIn/SecondIn) | Admitted exactly where the rule admits | Refused `SupplyTopologyException(InvalidConnection)` / `ArgumentException` as today |
| E1c | For each node kind, a declaration carrying another kind's field (source id, operation, coordinate contact), through both entry points | Own fields admitted | Today's message per field |
| E2 | Each `LogicGateOperation`: `Evaluate` and `IsMonotone`, and a resolved gate node over the four input states | The written truth table and monotonicity; the resolved gate active exactly when supplied and the table says so | Control: an unsupplied gate is inactive whatever its inputs |
| E3 | A compiled scene with a Motor (revolute drive), a Powered gate (prismatic drive) and a Clutch (transmission), through the command codec and a Run | Consumers round-trip with their target identities; each enabled consumer is paid (drives) or closed (transmission) | Boundary: the transmission's identity is a transmission id |
| E3b | An actuator read naming each consumer kind | Prismatic and revolute admitted with their slot | Transmission refused: `Validate` `ArgumentException`, `Slot` `InvalidOperationException("Undefined actuator drive kind.")` |
| E4 | For each `RunControlLane`, the compiled row of a delivered part; a copy differing only in `Minimum`/`Maximum` | Row resolves and its bounds are admitted; a held value is applied to its slot and read back after a Run | Out-of-bounds copy: bounds refused while it still resolves |
| E5 | Every `PortRole` crossed with every `SimulationDomain` value, `PortDirection` and signal kind (with none), through `ElementPortCatalogue.Declare`; expectation written from the role definitions | Admitted exactly for the role's declared domain and direction with the domain's signal-kind rule | `UnsupportedDomain`, `UnsupportedDirection`, `SocketDisagrees`, `SignalKindDisagrees` as today |
| E5b | One port at a time through `BundleValidator.Validate`: rope, mechanical and signal-kind rules | Controls admitted | `OutOfRange` (`.AttachmentRole`, `.Role`, `.Direction`) and `PortSignalKind` as today |
| E6 | Each observable site of the run log's list with its undefined value | Refused at the site as before | The listed type and message (or `false`/`null`) |
| E2b | The Both gate machine run with only the first condition supplied, then only the second | The committed logic read has the supplied condition's terminal lit and the other dark | A swap of the FirstIn and SecondIn rows fails both cases |
| E6b | A committed drive row read with a null physics | `ArgumentNullException` naming `physics` | Control: the same read with the physics answers a scalar |
| E6c | A `DenseRoutes` over a signed key enum, and over a 64-bit key enum | `NotSupportedException` naming the enum type | Delivered dense tables (byte and uint keys) are built by every run |
| E7 | For each `WorkshopConnectionDomain`: a real connection; the same ports under another domain; the pair swapped (not Rope); the UI row | Real connection admitted; UI strings, art mode, colour and width equal the independently written values | `InvalidConnection`, "Connection does not own matching declared ports." |
| E7b | Reachable domain rules: level to pulse input, rope 0.04 m and 201 m, a length on a non-rope link, a second drive into one coordinate | Refused as today | `LevelDrivesLevelInputOnly` and the four `InvalidConnection` messages |
| E7c | Each `WorkshopPortDirection` | Starts a connection exactly for Output and Bidirectional, ends one exactly for Input and Bidirectional | A link from an Input port refused "Connection does not own matching declared ports." |
| E8 | Each `ParameterUnit` | Its independently written label | Undefined unit: `UnreachableException` (E6) |

</intent-contract>

## Code Map

Baseline `198cc979` (full SHA in front matter). Review tier: **engine**. One structural slice; pre-authorised split if review finds it too large: E1 to E4 versus E5 to E8. Complexity at CA1502 threshold 12 in brackets (baseline list `.tools/s6e-evidence/cc12/baseline-cc12.txt`).

- `CuriousContraptions.Abstractions/SupplyRoutes.cs` (new) -- `SupplyNodeRoutes` (terminals, carries source / operation / coordinate contact, singly supplied; one edge rule `Connects`), `SupplyConsumerRoutes` (target identity, factory, actuator drive, reports moving contact), `LogicGateRoutes` (truth function, monotone).
- `CuriousContraptions.Abstractions/SupplyCycles.cs:13`, `SupplyContractValues.cs:58` (`Admits` reads the node row by the descriptor's declared kind; `CanConnect` the edge rule), supply descriptor records declare their kind (S6d's `SignalNodeDescriptor` shape), `PhysicsPresentationRead.cs:34` (`At`: terminal read table), `:55`/`:62` (consumer row), `RunControlValues.cs:37` (`IsCanonical` table).
- `CuriousContraptions.Abstractions/PortRoutes.cs` (new) -- `PortRoles` (declared domain, direction, activation input terminal and its inverse) and `SimulationDomains` (carries signal kind, carries rope attachment).
- `CuriousContraptions.Bundle/SupplyBundleValidation.cs` `ValidateNode` -- a Bundle table keyed by `SupplyNodeKind`, read through the descriptor's declared kind (miss: `Node.Kind`); `ValidTarget` stays (record types). `RunControlBindings.cs:13` -- ordered lane binder rows. `BundleValidator.cs` -- `AllDomains`/`Check :36` [16] read `SimulationDomains`; `MechanicalPort :404` [18] and `Port :603` [25] read the role and domain rows.
- `engine/gpu/SupplyRoute.cs` -- `Validate`, `ValidateEdges`, `AdmitEdges` read the node row and the one edge rule; `AdmitNode` reads an engine admission table keyed by kind; `ResolveConsumerSlot` becomes an engine consumer admission table; `Powered` evaluates per-node power rules resolved at construction (Source's rule is "powered only by its enable", replacing the unreachable `Unsupported electrical node.` arm); `Evaluate` reads the operation row; `TickControlComposition.For` applies through the lane table. `Command :433` (`PrismaticCommand`, excluded) and `Resolve :321` (argument uses only) stay.
- `engine/gpu/WorkshopRunControl.cs` -- one lane table (value kind, resolves, bounds, slot, two committed reads, find identity, apply) read by all seven members; their miss answers stay.
- `engine/gpu/WorkshopCompiledScene.cs:107` (supplying kinds), `ValidateSupplyOwnership :188` (consumer owner table, `RequestOwners` shape), `InvalidActuatorBinding :289` [14] (required consumer per actuator flavor), `InvalidBindingEvaluation :348` (terminal read table). `WorkshopWireFlatBuffers.Compiled.cs:659`, `:677`, `:687` read the consumer row; `ObservationEnum` still refuses first.
- `engine/gpu/ElementPortCatalogue.cs` `Admit :112` [16] and `ValidateRole :173` -- domain, direction and signal-kind conversion tables and the role row. `engine/gpu/WorkshopConnections.cs` -- connection-domain table (declared domain, end directions, self-connects, carries length, domain rule) read by `Validate :96` [15] and `ValidateIdentity :132`; `WorkshopPortDirections` (starts, ends). `ActivationNetwork.cs:150`, `:164` and `WorkshopActivationCompiler.cs:40` read the role terminal column.
- `ui/WorkshopConnections.cs` -- `ConnectionView` row (prompt, disconnect label, connected and disconnected text, art mode, colour, width) behind `internal static ConnectionViewOf`, read by `ChangeConnectionAsync :125` [23], `RefreshConnectionArtwork :170` [25], `ConnectionPrompt :236`, `DisconnectLabel :244`; `:84` and `:112` read `WorkshopPortDirections`. `ui/WorkshopConfiguration.cs` -- run-control view rows (`RunControlText :105`, `AddRunControls :131` [15]) and the unit label table (`ParameterUnits :255`).
- `CuriousContraptions.Core/RuntimeSources.props` -- unchanged unless a Core-compiled file reads a new engine file (the new tables are in Abstractions, Bundle, or files Core already lists).
- `CuriousContraptions.tests/SupplyControlPortRouteTests.cs` (new) -- the table below. Records: this contract, its run log, `sprint-status.yaml` key, `TODO.md` lane line.

**Rows and layers (decided).** Abstractions: node, consumer, operation, terminal-read, value-kind, role and simulation-domain rows (no engine types). Bundle: node validators and lane binders. engine/gpu: node admission and power rules, consumer admission and ownership, lanes, connection domains, direction and signal-kind conversions. ui: connection views, run-control views, unit labels. A miss throws or answers as the site's baseline branch, never a default row.

### Capability probe

All routes exist; no solver law, worker ABI, wire schema or shared presentation contract changes. Present and tested: `ElectricalSupplyTests`, `ComposableSupplyRoutingTests`, `SwitchElectricalTests`, `LatchSupplyFixtureTests`, `ElectricalNand/Nor/Or/XorTests` (monotonicity), `BothGateTests`, `MotorTests`, `ClutchTests`, `CompiledSceneBoundaryTests`, `RunControlTableTests`, `BundlePortsTests`, `PackageLocalPortsTests`, `ReverseTransmissionArtTests`. Present, untested: the every-value coverage, the edge and field rules per kind, the port oracle, the connection-domain UI row, the direction columns and the unit labels (E1 to E8).

### Decisions

Decided 20 December 2026 by implementer under owner delegation:
- **D1 Terminal mapping in Abstractions.** `SignalTerminal` and `PortRole` are both Abstractions types, so the role row carries the activation input terminal and the inverse is built from the same rows (fifth audit B6, sixth N1).
- **D2 `ActivationNetwork` input roles are S6e's** (sixth F1.2): `AdmitsEdge` asks whether the role's terminal is `Input` against whether the target latches.
- **D3 Unreachable role refusals deleted.** `Unsupported activation output/input.`, `Unsupported rope socket.` and `Unsupported mechanical socket.` cannot fire: `ElementPortCatalogue.ValidateRole` fixes every admitted role's domain and direction and `Validate` first requires both ports to match the link's domain and directions. Overrides the sixth audit F3 default (keep as a `Connects` rule); keeping a check no input reaches is a second rule. `Unsupported electrical endpoint.` reads supply terminals (a single comparison) and stays.
- **D4 Source power rule.** Source nodes are powered only by enable and charge; their propagation rule answers false, which removes the unreachable `Unsupported electrical node.` arm (undefined kinds are refused at construction; overrides the fifth audit B2 note).
- **D5 Supply descriptors declare their kind** (S6d pattern); `WorkshopSupplyCompiler.CompileNode` keeps its record switch for field mapping (sixth N2) but takes the kind from the descriptor.
- **D6 Bundle lane binders are an ordered row array**, because lane order in `Lanes` is observable.
- **D8 `AdmitNode`'s operation recheck deleted.** `CompiledSupplyGraph` runs `SupplyTopology` first, which refuses an operation on the wrong kind and an undefined operation with its own message; the engine admission repeated the check and no input reached it (a second rule).
- **D9 The UI connection row's art mode is its colour and a rope-span flag.** A null colour draws nothing from the link (shafts are drawn from their mechanical frames); `RopeSpan` draws the committed rope span; otherwise one segment. No new closed enum is added for the mode.
- **D10 Per-tick tables are stored densely.** `SupplyConsumerRoutes` (each committed actuator observation), the logic read's terminal table and the run-control lane table are `DenseRoutes`: one row per value in an array indexed by the value's unsigned integer, a value with no row finding none. An array indexed by the enum is the simplest lookup for a table read every tick, with no hashing and no allocation. `DenseRoutes` refuses, when it is built, a key enum whose underlying type is not `byte`, `ushort` or `uint`, with a `NotSupportedException` naming the type (E6c). Every other table is a frozen dictionary read at admission, validation or UI construction. Each is the one table of its enum in its layer (Rows and layers); the storage follows how often the site reads it.
- **D11 One power law, data per kind.** The node row carries `PowerLaw(Propagates, GatedByContact)` instead of a per-kind delegate; `Propagates` applies the one law (PowerIn powered, the contact closed where the row is gated by one, the logic operation holding where the node carries one). A Source row does not propagate (D4). The contact read is taken for rows gated by a contact, which removes the kind comparison in `Powered`. A gate without an operation never reaches the law: `SupplyTopology` refuses it first (E1c). Chosen for the data-driven engine rule: one law with per-kind data replaces a delegate per kind, so a new kind is a row of two flags.
- **D12 Per-value comparisons read the row's column** (second review, item 2). Where a comparison beside a table tested one value to decide a behaviour that the table's rows decide, it reads a column instead: `SupplyNodeRoute.CarriesSource`, `CarriesOperation` and the new `CarriesLoads` (upstream sources, the compiled-scene supplying kinds, the message and presentation logic reads, storage targets, airflow consumers); the cached gate row `_gates[i]` for the engine's logic reads; the new `SupplyConsumerRoute.Coordinate` (`CoordinateOf`: the hinge-coordinate presentation, the mechanical rim, the simulation's revolute coordinate); `SimulationDomainRoute.CarriesCoordinate` (mechanical port and rim checks in the catalogue and the bundle validator); `RunControlValue.IsBounded` (lane bounds and the compiler's scalar test); `LaneRoute.TakesCoordinate` (the compiler's coordinate binding, through `IRunControlServices.TakesCoordinate`); the run-control view's `Subject` column (the status line) and its `Add` action (the enable toggle, `RunControlNext` deleted); the connection view's `RopeSpan` and the connection domain's `CarriesLength` (the UI rope cut and measure). `DeclaredPhysics` finds a hinge's coordinate by its mechanical entry alone: the lane binders count exactly one binding per lane, so the lane check repeated them.
- **D13 Kept comparisons are not per-value behaviour.** A comparison stays where the compared value is the rule's own subject or the caller's own domain, not a dispatch over the set: compilers and validators selecting their own domain's links or ports (`WorkshopSupplyCompiler`, `WorkshopPhysicsCompiler`, `AirflowSceneValidation`, `MechanicalLinkCompiler`, `RopeTopology`, `WorkshopSignalGraph`, `WorkshopActivationCompiler`, `ElementPortCatalogue`'s activation lookup, `WorkshopGuidance`, `SignalBundleValidation`, `SupplyBundleValidation`, `AirflowDomain`, `MechanicalTransmissionValidation`, `BundleValidator`'s own-domain port selection); `SupplyTerminal.Output`/`PowerIn` naming the energy path or its direction (`SupplyRoute`, `ui/WorkshopConnections`, `WorkshopActivationCompiler`, `SupplyContractValues`, `SupplyBundleValidation`); S6d's signal semantics (`PortSignalKind` Level/Pulse, `PortRole` ResetIn/SetIn, `PortDirection` inside the signal domain); unit-specific parameter rules (`ParameterUnit`); `CoordinateKind` (not one of this slice's enums); the event ring buffer's filter. The run log lists each with file:line.
- **D7 Single-member comparisons, argument uses and record-type switches are not chains** (sixth N2); the run log lists each kept with file:line.

### Concurrency

S6c and S6d are on main. EL-223 publishes first; S6e merges main once at its publication token (`--no-commit`, then a hooked commit). S6f/S6g re-read `WorkshopWireFlatBuffers.Compiled.cs` and `BundleValidator.cs` on their own baselines. Every new file is staged with its `RuntimeSources.props` line, if any, before the candidate commit; `git add -N` is used only for the whitespace check.

## Tasks & Acceptance

**Execution:**
1. Baselines (done before editing): AC1 list, AC4 timings, undefined-value sites, chain scan.
2. Abstractions and Bundle tables and their sites -- E1 to E3, E5, E5b.
3. engine/gpu supply, lanes, compiled scene, wire, ports, connections, activation mapping -- E1 to E7c.
4. ui connection and run-control views, unit labels -- E7, E8.
5. `CuriousContraptions.tests/SupplyControlPortRouteTests.cs` -- every row and the guard.
6. After-measurements, gate, round, records.

**Acceptance Criteria:**
- AC1: Given the CA1502-at-12 measurement, when it runs on the candidate, then no changed member exceeds max(baseline, 12), no added member exceeds 12, `SupplyRoute.AdmitNode` (baseline 23) and `BundleValidator.Port` (25) each drop by at least 3 or leave the list, and `SupplyRoute.Resolve` (absent) stays absent.
- AC2: Given the maintainability gate, when it runs, then both canaries pass and violations are 0.
- AC3: Given the full local round, when it completes, then failed 0 and skipped 0 in every project; the total is the baseline plus the case count of the acceptance-to-test table, written from the final list. Planned basis `198cc979` (9,014; `CuriousContraptions.tests` 8,160). After the publication merge the basis is main `cf3b862b` (9,056; 8,196), so with 98 cases the merged total is 9,154 (8,294).
- AC4: Given the reference scene (Battery, Switch, BothGate, two Batteries on its conditions, Motor, Battery and Clutch; 10,000 ticks per run, switch toggling and motor speed changing every 100 ticks, one held `SourceEnable` and one held `RevoluteDriveTarget`, each tick through `For`, `Compose`/`Resolve`, `ElectricalLogicRead.At` and `ActuatorDriveRead.Validate`/`Slot`), when five runs are timed on the baseline and the candidate with the same optimised build, then both medians are recorded. Recorded measurement, not a gate (second review F1; the owner's playable-first decision defers performance to its named gate): the paired final runs gave 3,400.4 ns/tick for the candidate against 3,313.7 for the baseline, +2.6%, with 4,080 B/tick allocated on both sides (run log E7). The runs timed candidate `2ff130f2`. The review-fix batch `c537672f` changed per-tick reads (the cached gate row in `Resolve`, `CoordinateOf` in the simulation's actuator loop) and was not re-timed, because the measurement is not a gate. The comparison is handed to `ENGINE-TICK-ALLOCATION`, or the named performance gate, through the deferred-work entry. Cold sites (admission, edit validation, UI construction) are listed in the run log, unmeasured.

## Spec Change Log

1. 20 December 2026, replan under the first-planning-step gate (never passed planning; intent rewritten, not amended). Applied: fifth audit B1 to B6, N1 to N8; sixth audit F1 (directions and `ActivationNetwork` roles owned), F2 (layers fixed; Bundle node table; descriptor kinds), F3 (E7 refusals reachable; UI row testable; four role messages deleted, D3), F4 (E1b, E1c), F5 (E3b, E5b), F6 (closed site list from the baseline), F7 (AC4 scene and span; `HasActuatorOwner` no longer exists on main, so `ActuatorDriveRead.Validate` stands in); N1 to N6 (citations re-measured; N2 chain definition; N3 staging; N6 count from the final list). Rejected: none.
2. 20 December 2026, implementation. D8 to D11 added; the acceptance-to-test table's execution column filled from the runs; AC3's total written from the final list (93 cases: 9,107; `CuriousContraptions.tests` 8,253).
3. 20 December 2026, round-1 review fixes. D10 and D11 rest on their own merits; D12 and D13 added; AC4 is a recorded, non-gating measurement; Design Note 2 lists every row a new value needs; rows E2b, E6b and E6c added (98 cases; the merged total is written in the run log).

## Review Triage Log

Round 1: both reviews failed with no gameplay regression. Every confirmed finding was graded `high` and fixed in one batch (the coordinator's second message, items 1 to 11). The rows below follow the reviewers' actual findings as the coordinator relayed them at the recheck. Line numbers are on `2ff130f2` unless stated otherwise.

| Finding | Summary | Resolution |
|---|---|---|
| Blind 1 | The guard did not reach each table through its production path | Fixed (item 6). The guard now covers every value by: compiling scenes that use every node and consumer kind (`Behaviours`, `ConsumerAdmissions`, `ConsumerOwners`); validating every delivered supply graph (node validators); binding every lane through `RunControlBindings.Lanes` (binders, refused twice for one lane); and reading `TryGetRunControlView`, the terminal sets and `Reads`. The value-kind count pin is dropped. |
| Blind 2 | `RunControlNext` was a switch on the value kind beside the run-control view table | Fixed (item 1): the toggle is the Enable row's `Add` action, and `RunControlNext` is deleted |
| Blind 3 | Raw `Kind ==` checks at `SupplyRoute.cs:82`, `:360` and `:382` | Fixed (item 2, D12). `:82` (`UpstreamSources`) reads `SupplyNodeRoutes.CarriesSource`. `:360` (`NeutralReads`) and `:382` (the logic read in `Resolve`) read the cached gate row `_gates[i]`, the same gate column the power law uses. On `c537672f` these are `:82`, `:355` and `:377`. |
| Blind 4 | `DenseRoutes` misread signed and 64-bit keys | Fixed (item 5). Construction refuses them with a `NotSupportedException` naming the type. 4-byte keys are read unsigned, the class comment is corrected, and E6c covers it. |
| Blind 5 | The `TerminalReads` rows were untested | Fixed (item 7). E2b supplies one condition and then the other through a real Run, and reads FirstIn and SecondIn. A swap of the two rows fails both cases. |
| Blind 6 (Info) | `ConnectionViewOf`: an undefined domain in the UI now throws instead of falling through to the activation view | No change. Unreachable, because `WorkshopConnections.Validate` refuses an undefined domain first (E6 site "connection domain"). The typed refusal of the view itself is pinned by E6 site "connection view". |
| F1 | AC4 is not a required-now gate, its evidence cannot decide it, and D10's rationale leaned on AC4 | Fixed (items 5 and 8). AC4 is a recorded, non-gating measurement: +2.6 % (3,400.4 against 3,313.7, timed on `2ff130f2`), handed to `ENGINE-TICK-ALLOCATION` through deferred work. D10 and D11 rest on their own merits. |
| F2 | (a) The guard did not reach the per-layer tables. (b) The contract said "one table per enum" and "reaches each table" | (a) Fixed with Blind 1. (b) Fixed: Approach, Always, D10 and Design Note 2 now say one table per enum per layer, reached by the guard through each table's production path (items 2, 6 and 8). |
| F3 | A null physics threw `NullReferenceException` in the drive row read | Fixed (item 3): the read goes through `Resolves`, which throws `ArgumentNullException`; E6b covers it |
| F4 | `AdmitEdges` rechecked the edge rule and duplicates that `SupplyTopology` had already refused | Fixed (item 4): the recheck is deleted on D8's ground |
| F5 | Records: the round-to-commit tie, the amend and the E7 medians | Fixed (item 9): run log E10 |
| F6 | Process slips (Anvil texts, one stray `sed`) | Disclosure only: run log E6 and E10. Exact final texts are validated from the fix batch on (item 10). |
| F7 (Info) | (1) Kept per-value comparisons: `RunControlSubject`, `RunControlNext`, `WithinBounds`, the UI rope `== Rope`. (2) The pre-existing "Signal lamp" message. (3) EL-223 was not on main | (1) Converted by D12: the view's `Subject` column, the Enable row's `Add` action, `RunControlValue.IsBounded`, and the `RopeSpan` and `CarriesLength` columns. (2) No change: behaviour reads port kinds, not the message. (3) Resolved by the merge of `cf3b862b` (`b095a720`). |

## Design Notes

1. Behaviour and scope: no behaviour change; capability routing becomes data (story S6, owner decision 24h).
2. Reusable primitive: one row per enum value in each table that reads the enum (Rows and layers). A new value needs a row in each of its enum's tables, and the guard fails until it has them: a new connection domain needs its engine connection-domain row and its UI connection-view row; a new lane needs its lane row, its binder row and, if it brings a new value kind, that kind's value-kind and run-control-view rows; a new node kind needs its node, admission, validator and terminal rows, a supply descriptor that declares the kind (D5) and a `WorkshopSupplyCompiler.CompileNode` arm (the guard catches a missing arm or descriptor because it requires the delivered graphs and the compiled every-kind scene to cover every kind); a new consumer kind needs its consumer, admission and owner rows; a new terminal needs its `TerminalReads` row and membership in the node rows' terminal sets.
3. Declared composition: packages declare nodes, ports and controls; tables key generic enums only.
4. Execution: same resolution order; per-node rules resolved once at construction replace a per-tick switch.
5. Generality: every-value theories with written expectations; an added value without a row fails the guard.
6. Forward-only, deleted: every switch and ladder named in the Code Map and D3/D4's unreachable refusals.
7. Element-free: E1 to E9 apply; tables carry no element identity.

## Verification

Executor: implementation owner. Environment: `DOTNET_ROOT=~/.local/share/tim-toolchain/dotnet-10.0.403`, `PATH=~/.local/share/tim-toolchain/dotnet-10.0.403:~/.local/share/tim-toolchain/node-v26.12.1-darwin-arm64/bin:$PATH`.

**Commands:**
- AC1: `dotnet build CuriousContraptions.slnx -noAutoResponse -nologo -v q --no-incremental --artifacts-path <scratch> -p:CustomAfterMicrosoftCommonTargets=$PWD/.tools/s6e-evidence/cc12/cc12.targets` (CA1505 20, CA1502 12; raw lists in `.tools/s6e-evidence/cc12/`).
- AC4: the scratch harness `.tools/s6e-evidence/ac4/SupplyRoutePerf.cs` compiled into the test project through `bench.targets` with `-p:Optimize=true`, five `caffeinate -i dotnet vstest … --TestCaseFilter:FullyQualifiedName~SupplyRoutePerf` runs.
- The five compiler-log captures; `dotnet run --file tools/anvil/VerifyPolicy.cs -- --maintainability --project-root .` (AC2); the registration check; `git add -N` then `git diff --check 198cc979`; one full local round (AC3).

**Manual checks:** A chain is a switch, or an `==`/`!=`/`is` ladder, in one member naming two or more distinct members of one of the fourteen enums. The run log lists every such member outside a table's own file after the candidate (expected empty) and each kept single comparison with file:line.

### Acceptance-to-test table

No tolerance is chosen: assertions are enables, truth values, refusal reasons, strings and decoded fields. All in `SupplyControlPortRouteTests`.

| Rows | Named discriminating test | Cases | Execution |
|---|---|---|---|
| Guard | `EveryClosedValueHasExactlyOneRoute` (architecture guard) | 1 | passed |
| E1 | `EverySupplyNodeKindPlaysItsPartInARun` | 1 | passed on the second run (test timing contract corrected; run log E3) |
| E1b | `NodeKindsAdmitOnlyTheirEdges` (per entry point) | 2 | passed |
| E1c | `NodeKindsRefuseAnotherKindsFields` (per entry point) | 2 | passed |
| E2 | `EveryLogicOperationGivesItsTruthTableAndMonotonicity` | 5 | passed |
| E3 | `EveryConsumerKindRoundTripsAndIsEnabled` | 1 | passed |
| E3b | `OnlyDriveConsumersAreActuatorDrives` | 3 | passed |
| E4 | `EveryRunControlLaneAdmitsItsBoundsAndDrivesItsSlot` | 2 | passed |
| E5 | `EveryPortRoleDomainDirectionAndSignalKindIsAdmittedOrRefusedAsDeclared` | 13 | passed |
| E5b | `BundlePortRulesFollowTheRoleRows` | 6 | passed |
| E6 | `UndefinedValuesAreRefusedAtEverySite` | 27 | passed |
| E2b | `LogicTerminalReadsTellTheFirstConditionFromTheSecond` | 2 | passed (run log E10) |
| E6b | `ARowReadWithoutPhysicsIsRefused` | 1 | passed (run log E10) |
| E6c | `ADenseTableRefusesASignedKey`, `ADenseTableRefusesAWideKey` | 2 | passed (run log E10) |
| E7 | `EveryConnectionDomainValidatesAndTalksAsToday` | 4 | passed |
| E7b | `ReachableConnectionRulesRefuseAsToday` | 5 | passed |
| E7c | `PortDirectionsStartAndEndConnections` | 3 | passed |
| E8 | `EveryParameterUnitHasItsLabel` | 18 | passed |
| AC1 to AC4 | Measurement, gate, full round, hot-path comparison | -- | AC1 met (run log E4, E8); gate PASS; round 17/131/332/374/8,253 = 9,107 passed, 0 failed, Skipped 0 on the first candidate (E9); merged round 17/135/334/374/8,294 = 9,154 passed, 0 failed, Skipped 0 on `b095a720` (E11); AC4 recorded, not gated: 3,400.4 against 3,313.7 ns/tick, +2.6 % (E7) |

## Publication receipt — 20 December 2026

- **Approval.** SnapshotApproval passed on `27c148dc6a0c993c07052b4da15a523403bf6ae8`, from the independent informed reviewer, relayed by the coordinator on 20 December 2026. The blind reviewer passed the recheck.
- **Lineage of `27c148dc`.** It is the documents-only records commit on top of three others:
  - `7494750c` and `bf41379b`, records only;
  - merge `b095a720`, with parents `c537672f` (the fix batch) and `cf3b862b` (main);
  - candidate `2ff130f2`, the parent of `c537672f`.
- **Push.**
  - `git ls-remote origin main` before the push returned `cf3b862ba319da45eaa0f750c240854e3a2b0cfe`.
  - `git merge-base --is-ancestor cf3b862b 27c148dc` was true.
  - `git push origin 27c148dc6a0c993c07052b4da15a523403bf6ae8:refs/heads/main` reported `cf3b862b..27c148dc`, a plain fast-forward.
  - `git ls-remote origin main` after the push returned `27c148dc6a0c993c07052b4da15a523403bf6ae8`.
- **Full local round** on `b095a720` (run log E11): 9,154 passed, 0 failed, Skipped 0.
  - By project: WorkerAotGuard 17, Coverage 135, BundleElements 334, E2eRunner 374, `CuriousContraptions.tests` 8,294.
  - Registration check 1,060 passed and 0 failed; maintainability PASS; `git diff --check origin/main` empty.
  - Every later commit changed only records.
- **Hook totals.** Each of `c537672f`, `b095a720`, `bf41379b`, `7494750c` and `27c148dc` passed the hook's scoped tests, 151/151, `Skipped: 0`.
- **Qualification.**
  - Remote build, Pages artifact and deployment are unverified (owner instruction of 29 October 2026: no CI wait).
  - Performance is pending at its named gate: AC4's recorded +2.6 % is handed to `ENGINE-TICK-ALLOCATION` (`deferred-work.md`).
  - Browser and release qualification are pending until the post-catalogue E2E phase.
