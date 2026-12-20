# Run log: ENGINE-CONTACT-OBSERVATIONS

Append-only. Contract: [spec-engine-contact-observations.md](../spec-engine-contact-observations.md). Entries are cited by anchor; nobody reads this file in full.

## E1 Planning sources and relying rows

20 December 2026. The planning agent was launched by the coordinator in worktree `design-solver-docs` on branch `engine-contact-observations` at `7501b7c3`, with a clean tree at entry. Planning only: no source edits and no commit.

**Read in full or by section:**
- `AGENTS.md`, `docs/testing-guidance.md`;
- `_bmad/custom/bmad-loop-protocol.md`: capability probe, slice shapes, tiers, slice record, contract budget;
- `_bmad/custom/element-free-engine-design.md`, `element-free-engine-review.md`, `project-engineering-contract.md`;
- the bmad-build-auto step-02 plan and spec template;
- `_bmad-output/planning-artifacts/epics.md`: the story and its planning inputs, the performance criterion (R4), the ENGINE-SPATIAL-QUERIES story, ENGINE-SIGNAL-NODES' R29 entries (EC-2, EF-1, FO-4), ENGINE-FRACTURE's *Deletes* and *Depends on*, Story 14.0's contact excitation, and ENGINE-THERMAL's contact links;
- `docs/planning/elements/readiness/engine-stories-index.md`: rows 2 and 3, the capability map (`:94`), C23 (`:116`);
- `engine-design-gap.md` §3; batches A, B, D, E, H, I, J, K, L, M and N (the lines citing the story); `new-identities.md:165`;
- docs/design: Sensors §1 to §3, Physics Core §3.3, §4 and §6, Multi-Domain §1 (contact work), Constraints §5 (the fracture window);
- `deferred-work.md#per-pair-split-reading`;
- the ENGINE-SPATIAL-QUERIES contract in `lane-tqc-b` (read-only, uncommitted).

**Owned rows (the six that index `:94` counts):**
- CAT-009:57, the repeating qualified hit;
- EL-084:89, EL-088:100, EL-106:93 and GAP-09:87, the integrity observer's form, the store and the occurrence;
- EL-101:82, stress concentration.

**Rows that rely on the story without owning a capability row:**
- CAT-003 rows 2, 5 and 11, and EL-090:128 (the observer's typed output);
- CAT-015, CAT-052, CAT-063, EL-059, EL-195 and EL-198 (any-pair and indexed rows; batches A, B, H, I, J);
- EL-055, EL-057 and EL-061 (they use the Impact switch, batch I `:198`);
- EL-118 and EL-119 (dwell, owned by ENGINE-SURFACE-STATE);
- TH-13, TH-14, TH-17, TH-18, TH-33, TH-35 and RAD-20 (begin and end touch for ENGINE-THERMAL's link table);
- EL-228 and EL-234 (new identities).

**Requirements:** CAT-009 (bell: rearm and bounded retriggering), CAT-063 (switch latches activation once, which D2 preserves), CAT-015, CAT-052, and "Dynamic contact work sharing" (`requirements.md:1198`, which C3 exercises).

## E2 Capability probe

Three read-only discovery agents supplied the summaries; every cited site was then re-read on `7501b7c3` where the contract depends on it.

**Triggers.**
- `SignalContactDescriptor` (`CuriousContraptions.Abstractions/SignalContractValues.cs:62`) compiles through `WorkshopPhysicsCompiler.CompileContactTriggers` (`engine/gpu/WorkshopPhysicsCompiler.cs:476–483`) into 64-byte world trigger rows (`PhysicsGpuAbi.Header.cs:82–98`).
- Bundle refusal: `SignalBundleValidation.ValidateContactNode` (`CuriousContraptions.Bundle/SignalBundleValidation.cs:202`, `Body(entry, contact.Body, KinematicMode.Static)`).
- World refusal: `PhysicsGpuAbi.ValidateTriggerDeclaration` (`engine/gpu/PhysicsGpuAbi.cs:495–505`, static owner at `:501`).
- Engine:
  - `WorkshopPhysicsEngine.EmitContactEvents` (`CuriousContraptions.Simulation/WorkshopPhysicsEngine.cs:104–130`) loops every trigger per contact.
  - `CommitContactObservations` (`:1107–1115`) passes only static–dynamic points.
  - Trigger counts reset every tick (`:225–231`).
- Latch: `ActivationNetwork.QueueContacts`/`AdmitContactPulse` (`engine/gpu/ActivationNetwork.cs:847–877`) holds `ActivationLatch` in the host checkpoint. It is not in world bytes.
- "Unique ownership" in `ContactActivationTests.TriggerRequiresActualStaticOwnerDynamicTargetAndUniqueOwnership` (`:78–91`) is a duplicate-identity refusal (the same trigger twice). It stays; the test's static-owner case becomes C12's admission case.
- Shipped declarer: `elements/ImpactSwitch` only.
- Wire: `CapabilityContactTriggerDeclarationRecord` (`schemas/workshop_wire.fbs:539`).

**Contact work.**
- `ContactWorkDeclaration` (`ContactWorkDeclarationValues.cs:61–89`) requires `Store.Value != 0`. `ContactWorkEffect { Passive, Paid }` exists (`:58`).
- World refusal of a dynamic owner: `PhysicsGpuAbi.ContactWork.cs:68`.
- Engine:
  - `ContactWorkReleases.TryRelease` loops every rule per point; `Owns` requires static (`Rows/ContactWorkReleases.cs:72–92`, `:124`).
  - `Commit` loops every point per pending release (`:100–120`).
  - `LoadContactWorks` builds works × dynamic-bodies target lists every tick (`WorkshopPhysicsEngine.RowCapture.cs:45–61`).
- Cooldown state is the managed `PhysicsInteractionSnapshot.Works` map (`engine/gpu/PhysicsInteractionSnapshot.cs:6–47`). It is not saved: the wire carries only `ContactWorkRead`.
- Release rows: `ContactRowAssembly.AssembleReleases` (`Rows/ContactRowAssembly.cs:122–136`). The row Jacobian already uses `BodyEntries` for both bodies, so a dynamic owner needs no new row law (C3 proves it).
- Shipped declarer: `elements/Bumper` only.

**Contact load.**
- `ContactLoadSensorTracker.Measure` (`engine/gpu/ContactLoadSensorDeclaration.cs:29–52`) scans every record per row and counts each body once (a linear scan of the counted list).
- `MeasureContactLoads` (`WorkshopPhysicsEngine.cs:134–153`) keeps static–dynamic points only.
- Refusals: `PhysicsGpuAbi.ContactLoad.cs:65–68` (frame not static) and `SignalBundleValidation.ValidateLoad` (`:220`, `KinematicMode.Static`).
- The region-collider rotation refusal in the same validator is a footprint-test validity limit in the frame's local space. It is unaffected by frame motion and is kept.

**Integrity.**
- `ContactIntegrityDescriptor` and `ContactIntegrityDeclaration` (`GasCouplingValues.cs:15`, `:71`): one collider and a required store. Declared in `MechanicalPayload.IntegrityObservers` and validated by `GasCouplingDomain.Integrity` (`CuriousContraptions.Bundle/GasCouplingDomain.cs:60–73`: the store must be on the observer's body, and one observer per outlet).
- Compile: `WorkshopPhysicsCompiler.Gas.cs:40–43`.
- ABI: `PhysicsGpuAbi.Gas.cs:57–64`, `:100–111`, and validation `:113–144`, which rejects a changed Broken occurrence.
- Engine: `CommitIntegrity` (`WorkshopPhysicsEngine.Gas.cs:111–131`) builds a sample list of every contact for each observer, skips a Broken observer for the rest of the Run, and opens the store's outlet.
- Measure: `ContactIntegrity.Measure` (`ContactIntegrity.cs:16–35`) takes approach > minimum, sums per other collider, takes the largest, and compares strictly (`:42`).
- Events and goals: `EventRecordProducer.AppendIntegrity` (`:191–205`) publishes on the Intact→Broken transition. The goal reads the Broken phase (`WorkshopGoalEvaluator.cs:48–51`).
- Shipped declarer: `elements/Balloon` (`BalloonElementDeclaration.cs:67`: threshold 3, minimum approach 0.1, collider 0, store 1).
- Tests: `BalloonTests` (`:134–138`, a single event, R29 EC-16), `ContactIntegrityTests`, `GasRuntimeTests`, and the integrity goal fixtures in `SignalRouteTests.cs:3489–3909`.
- The planning input names `GoalSignalSelectorTests.AuthoredIntegrityGoalBindsTheDeclaredObservationAndCurrentSaveField`, which was not found under that name; the integrity goal fixtures above cover it.

**Parameters and counters.**
- `MechanicalValue` and `MechanicalValueSource` (`MechanicalContractValues.cs:169`) bind Bumper's `strength`.
- `SolverDiagnostics` (`Rows/SolverDiagnostics.cs`) has pair counters. ENGINE-SPATIAL-QUERIES adds `QueryVisits` and `Reinsertions`.
- `RowKernelPerformanceFixtures.cs` has R1, R2, R5 and the fair scene. ENGINE-SPATIAL-QUERIES commits R4.

**Deletes** (the AC5 search list):
- The static terms in `ValidateContactNode`, `ValidateLoad`, `PhysicsGpuAbi.cs:501`, `PhysicsGpuAbi.ContactLoad.cs:65–68`, `PhysicsGpuAbi.ContactWork.cs:68`, `ContactWorkReleases.Owns`, `CommitContactObservations` and `MeasureContactLoads`.
- `_loadContacts`.
- The scans: `EmitContactEvents`' trigger loop, `TryRelease`'s rule loop, `Commit`'s point loop, `Measure`'s record loop per row, `CommitIntegrity`'s sample list per observer, and `LoadContactWorks`' target lists.
- The integrity observer's required store, single collider, Broken skip and phase-diff event.
- The ABI check on a changed Broken occurrence.
- The required store of `ContactWorkDeclaration` and `ContactWorkRead`.

**State per capability:**
- Present: the capabilities above with their exercising tests.
- Narrower: static owner or frame, integrity form, and a repeating hit only with a store.
- Missing: the index, stress concentration, touch, the integrity signal node and the R4 extension.

All narrower and missing capabilities are this story's own deliverables, so no split follows.

## E3 Oracles and tolerances

- **C1.**
  - Arrival speed comes from free fall from the drop height, v = √(2gh), checked against the reported approach.
  - The ±0.1 m/s margin exceeds twice the gravity change per substep (9.81 / 480 = 0.0204 m/s), so a substep-phase difference cannot cross the threshold.
  - Defects excluded: a static-side filter (no occurrence) and an absolute approach (a different speed on the dynamic twin).
  - The inclusive comparison itself stays proven by `ActualBaseBoxContactUsesInclusiveNonHalfThresholdAndExactReportedSpeed`.
- **C3.**
  - The relative separating speed along the normal equals TargetSpeed by the release law (Multi-Domain §1), with 5 % tolerance.
  - The world-speed defect differs by the owner's recoil V = m_b(v_t + v_0) / (m_b + M), about 1 m/s for the stated masses at v_t = 4 m/s, about 25 %.
  - Momentum conservation tolerance 2 %. The target-only defect changes momentum by m_b(v_t + v_0), more than 100 %.
  - Friction 0 on the floor, so no external horizontal impulse acts.
- **C4.** The masses are exact f32 sums of declared masses; equality is exact.
- **C5.** An index adds no visits for non-touching rows, so the counters must be equal. A scan would add at least 64 × contacts. The positive control adds exactly the contacts of the new row's collider.
- **C6, C7, C8, C9 (integrity thresholds).**
  - With restitution 0 and a striker of mass m arriving at v, the pair's total normal impulse over the impact is J = m·v.
  - The speculative contact can split it over two substeps (J₁ = m(v − s/h), J₂ = m·s/h), so the largest one-substep measure lies in [J/2, J], plus at most m·g·h per substep of resting load (2 % at m = 1 kg, v = 2 m/s).
  - Threshold 0.4 J always publishes and 1.1 J never does.
  - Concentration 3 against 1 at 1.25 J: concentration 1 gives at most 1.02 J (below), concentration 3 gives at least 1.5 J (above). 3.3 J is above 3 × 1.02 J.
  - Risk: if the soft solve spreads an impact over more than two substeps, the lower bound fails. The implementer then reports the measured spread to the coordinator before changing any threshold (game-fidelity policy). A widened bound is not a repair.
- **C6.** "Changes nothing else": positions within 1 mm of the same scene without the observer. An observer that acted on motion (for example by opening a store or adding a row) moves bodies by centimetres.
- **C9 and C10 (chatter).** The Launch row of Physics Core §7 allows a resting body airborne for less than 0.1 s. The touch hold of 0.1 s (48 substeps at 480 Hz, rounded up to the tick boundary) therefore never ends a touch during a hop. Defect excluded: repeated begin and end pairs, or a second integrity occurrence, from a resting body.
- **C11.** Cooldown 72 steps is the Bumper's admitted value (minimum 9). A strike inside the window gives no `Impact`; motion within 1 mm of the scene without the row, since a store-less work adds no row.
- **C13.** Equality of occurrences is exact (kinds, owners, ordinals); positions within 1 mm (a leaked state diverges by centimetres, the spatial lane's E5 reading).

## E4 Decisions working

- **D1, the alternatives.**
  - A body → rows index needs a second set index for collider-set observers and load supporting colliders.
  - Keying by collider serves all five kinds with one CSR.
  - Duplicate visits through a body's several colliders are already de-duplicated per pair per substep (`ContactWorkReleases` `_substep`, the load counted list).
- **D2.** One table for triggers and works was considered. It would move the Switch's signal path (`QueueContacts`, the world trigger row, its wire record) for no acceptance row. The predicate is shared, so the qualification rule is one.
- **D3.** The Passive path already marks a below-floor release as an occurrence with no row (`ContactWorkReleases.Commit` doc; `CommitContactWorkOccurrences` sets Passive when the debit is 0). Making the store optional and refusing TargetSpeed > 0 without one gives the row kind "without the energy payment" with no new law. Story 14.0's contact excitation reads the `Impact` occurrence (striker, approach).
- **D4.**
  - A level output would duplicate the committed Broken phase on the signal side.
  - The outlet's "first reads true" can be met by ENGINE-SIGNAL-NODES' input reading the pulse or latching it.
  - The blast's physical-request input is a pulse (R28 FO-1).
  - The cross-package proof uses an existing pulse consumer, the lamp's ActivationIn, which is admissible today.
- **D5.** Sensors §3 says "(static–static, static–dynamic, dynamic–dynamic)". A static–static pair has no narrowphase contact under any planned pair definition, and its one planned consumer (thermal static links) resolves at Run through the query interface. The parenthetical is corrected in this slice's docs, so the authority does not promise an unreachable case.
- **D6.** The predicate includes "carried positive normal impulse", so a speculative impact counts as touch in the substep it acts. The tolerance is admitted on [0, 1/256 m] because contact points exist only within the narrowphase margin (0.004 m); a larger tolerance could never be observed.
- **D7.** A sparse per-collider record was considered. A collider field with default 1 keeps one representation (D5 of the element-free guide) and costs one f32 column.
- **D9.** All observer cases here involve one striker on one observer. The fracture window keeps one window per other body and compares the largest (Constraints §5), which is the consumer the deferred entry anticipates.
- **Home of the observer declaration.** It stays in `MechanicalPayload.IntegrityObservers`, already domain-neutral. Only the optional store references the gas domain, and ENGINE-SIGNAL-NODES deletes it.

## E5 Planning self-check

- Story *Contract* bullets → contract:
  - bullet 1 (index, both sides) → D1 and C1, C2, C5;
  - bullet 2 (begin and end touch) → D6 and C10;
  - bullet 3 (integrity observer) → D4, D7, D8 and C6–C9, C14;
  - bullet 4 (repeating hit) → D3 and C11.
- Planning inputs:
  - OO11 → D4;
  - PP3 and "Outlet input" → Boundaries, Always;
  - E41-1 → the observer breaks no body (C6);
  - R29 EC-16 → C14;
  - the inputs moved to ENGINE-SIGNAL-NODES → excluded under Never.
- Story *Acceptance* cases 1–4 → C1, C5, C7, C6. *Performance* → C5 and AC4 (recorded, not gated, by the coordinator's instruction). *Deletes* → E2 "Deletes".
- Carry-forward:
  - `per-pair-split-reading` → D9 (an owned exclusion);
  - batch A's cooldown-map note → ENGINE-TICK-ALLOCATION (excluded).
- The tests plan positive, control and boundary cases in each row, independent oracles (E3), named defects, reverse declaration order (C2, C8), Reset and discard (C13), and no hash, skip or mutant.
- Element-free answers are in the Design Notes; closed sets are listed in Always.
- Forward-only: every deletion is listed. The optional store is justified by PP3, not compatibility.
- Contract size: within the 6,000-word planning budget (`wc -w` at write time).
- Overlap with ENGINE-SPATIAL-QUERIES is recorded in the contract's Concurrency section, with a replan trigger.
- Open owner decisions: none.
- Coordinator attention:
  - D4 answers an input that the epics placed under ENGINE-SIGNAL-NODES (R29 EF-1);
  - D5 edits a Sensors §3 sentence;
  - the C7 bound carries the soft-solve spread risk of E3.

## E6 Self-review revisions (20 December 2026, before handback)

An independent advisory read of the draft led to these changes. No acceptance row was dropped.

- **D2 narrowed.** The shared predicate covers the owner side, the target selector, the approach read point and carried impulse. The comparators stay per row kind: inclusive for triggers and works, strict for integrity (`ContactIntegrity.cs:25`, `:42`; `ContactIntegrityTests.RestingSupportAndApproachAtTheThresholdDoNotQualify`). Integrity's target comparator is ENGINE-FRACTURE prototype question 8 (EL-106:93).
- **D7 regrouped by other body, with row C7b added.**
  - A striker with two colliders of different concentration on one face is an indeterminate set, and the kernel's split between them follows declaration order.
  - The body-pair total is determinate. The concentration is chosen geometrically: the largest among that body's colliders with a contact point on the owner.
  - The measure is therefore order-invariant by construction. C7b proves it in forward and reverse declaration order (1.5 J ≤ total × 3, against 1.25 J).
  - D9 now excludes only the split between several other bodies.
- **C1 control.** The ordinal is now required to fall within one substep rather than to be equal, because the resting box sits up to δ_rest lower and arrival timing is incidental (game-fidelity policy).
- **C9 oracle.**
  - Restitution 0.5 at 3 m/s, so arrivals are 3, 1.5 and 0.75 m/s. The airtime between the first two strikes is 2ev/g = 0.31 s, more than the 0.1 s touch hold.
  - The minimum approach of 1 m/s gates out the third strike.
  - Threshold 0.2 J₁: the second strike's largest one-substep measure is at least e·J₁/2 = 0.25 J₁, so it publishes. The first strike's is at least 0.5 J₁, so it publishes too.
- **C14.** It no longer asserts or allows a second Balloon strike; it asserts the first occurrence, the outlet, the store and the Broken phase.
- **Docs scope added.**
  - `epics.md`: ENGINE-SIGNAL-NODES' R29 EF-1 entry records D4's pulse, and this story's planning inputs are marked resolved.
  - Deferred-work cross-batch item 32 (`:824`) is applied and resolved here.
  - The six owned rows' status cells move to present for this story's clause, while element acceptance stays in each element slice.
- **Frontmatter.** `warnings: ['oversized']` is set per native step-02 item 6, since the contract exceeds 1,600 tokens.

## E7 G2-A implementation: integrity observers on any owner (20 December 2026, WIP candidate)

- **R4 seam.** `WorkshopPhysicsEngine.CollectRowContacts(ReadOnlySpan<int> colliderSlots, List<ContactPoint> into)` in `CuriousContraptions.Simulation/WorkshopPhysicsEngine.ContactRows.cs`. It is backed by one grouping pass per substep (`GroupContactsByCollider`, a CSR of the substep's contacts by collider slot, excluding points between a row's own colliders). G1 replaces its body with the index lookup.
- **File name.** The contract named `ContactTouchValues.cs`. The shared owner-form and touch values live in `CuriousContraptions.Abstractions/ContactRowValues.cs`, because integrity and touch rows share the collider-set rules (R2).
- **E3 measurement.** A throwaway bisection probe found the largest one-step share of a restitution-0 strike's impulse (1 kg; sphere and box strikers on a static block): 0.81 J at 3 m/s and 0.63 J at 1.5 m/s. Both lie inside [J/2, J], the bound C6–C9 use.
  - This measures the largest one-step share, not the number of steps the impulse spans.
  - No C6–C9 threshold changed, and the probe was deleted.
  - Raw output: `.tools/eco-logs/e3-spread-measure.log`.
- **C9.** The spec scene is kept: minimum approach 1 m/s, threshold 0.2 J₁. A second case isolates the touch-end rule.
  - Its minimum approach is the oracle's strike-detection floor, 0.05 m/s, so the straddle guard cannot apply. Its threshold, 0.05 N·s, is above resting contact.
  - The fourth and later strikes arrive inside the 0.1 s touch end and must not publish.
  - The first try used 0.3 m/s, which the oracle's setup guard refused because the fourth strike's tick window straddled it. The value was then moved to the detection floor for the reason above, not to fit an outcome.
- **Test names.**
  - C6 is `AStorelessObserverPublishesAndChangesNothingElse`, without "AndSignals" until the Integrity signal node lands.
  - C8 is split into `ObserverOwnerFormsSelectTheirStrikes` (a, b) and `BoundThresholdsSelectEachObserversStrikes` (c).
  - C12's bundle-boundary cases are `ObserverBundleAdmissionReturnsTypedErrors`.
- **Still open in G2.**
  - C6: the lamp latch and the store-opening control.
  - C8: the reverse-declaration-order control.
  - C10 and C13: touch rows.
  - C12: the touch tolerance cases.
- **Bundle boundary.** An undefined `ContactOwnerForm` is now refused as UndefinedEnum at `Mechanical.IntegrityObservers[i].Form`. Repeated colliders and a body form that lists colliders are refused as OutOfRange. An empty set and a foreign collider are typed admission refusals.
- **Scoped round fixes.** The first G2-A scoped round found four gaps.
  - `ContactOwnerForm` had no exact-name bundle converter, so it now has one.
  - G3's optional work store left the E2E TypeScript helper `energyStore` taking a required id. It now refuses a store-less work explicitly.
  - Two event fixtures (`SignalRouteTests`, `PresentationRouteTests`) wrote integrity records without a striking body. Records now require one.
- **A second gas occurrence.** `GasRuntimeTests.ExactContactOpensFiniteStoreAndResetRestoresPreparedState` now publishes a second occurrence: the same striker, tick 264, 1.4 s after the first.
  - The scene runs in zero gravity, and the discharging store's jet pushes its body. A real re-contact is plausible, but the cause was not confirmed against the striker's motion.
  - The test asserts the first occurrence and the kept Broken time (C14's rule), not the count.
- **Process slips.**
  - Three edits (ColliderDescriptor, ParameterDescriptor, WorkshopConfiguration) were applied before their Anvil validation and validated right after.
  - The E3 log was copied with `cp`, and the probe file was deleted with `rm`.
  - Background test output was read several times while it ran, and two monitors were armed on one run; both count as polling.
  - From here, each wait uses one completion notification or one Monitor.

## E8 G2-B: touch rows and the integrity signal node (20 December 2026, new implementer aba48ed6468c83102)

- **Handover.** Implementation passed to agent `aba48ed6468c83102` at HEAD f70e74d3 (G3 at b3aaade1, then G2-A). The coordinator reviews. No push.
- **Items 3 and 4.**
  - C8 gained its reverse-declaration-order control (`ObserverOwnerFormsSelectTheirStrikes`, and a `reversed` case in `BoundThresholdsSelectEachObserversStrikes`).
  - `WorkshopCompiledScene` now checks that a store-less integrity observer's owner belongs to the cue's instance (`OwnsBody`) with no store needed. Test: `PresentationRouteTests.AStorelessObserversIntegrityCueBindsItsOwnInstanceOnly`.
- **Decisions.** R8–R11 are in the contract's Spec Change Log, entry 4, each "Decided 20 Dec 2026 by implementer under owner delegation".
- **Wire.** `schemas/workshop_wire.fbs` gains:
  - `contact_touches` (`ContactTouchDeclarationRecord`) in `CompiledSceneRecord`;
  - `integrity` in `CapabilityActivationNodeDeclarationRecord`.
  The normal build generates the C# and TS from it, with no hand mirrors.
- **Touch oracle (C10).** The first round failed both owners (`.tools/eco-logs/e8-tests-1.log`): the end came at 144 against a predicted [52, 56].
  - **No gameplay defect.** 144 = 4·24 + 48. The ball reaches the plate's edge near tick 24 and D6 holds the touch for 48 steps.
  - **Oracle defect.** The oracle read "supported" ticks with the wrong gravity sign: `LawScene.Gravity` is signed downward. As a result it counted only the landing tick.
  - **Dropped oracle.** A clearance-within-1 mm oracle was drafted and dropped before it ran. At about 1 m/s, v²/r ≈ g, so clearance from the corner grows slowly and would lag the last touch by several ticks (advisor review).
  - **Final oracle: free fall.**
    - The ball has no drag, so a tick without contact changes its velocity by exactly g/120.
    - L is the tick before the ball's first free-fall run of at least 0.1 s.
    - The end must lie in [4L + 48, 4L + 52].
    - The first free-fall run also used the unsigned gravity and found no free ticks (`e8-tests-2.log`). The sign was corrected and both owners pass (`e8-tests-3.log`).
- **Device touch test (C13).** "A different element bundle's ports are already installed" came from creating a harness after the scoped entry. Each harness installs the shipped bundle. Both harnesses now exist before the scope, and ports come from `TestBundle.Ports.Extend`, as in `IndependentSignalCompositionTests`. It passes.
- **Integrity node.**
  - **Mapping.** `SignalIntegrityDescriptor` maps to `ActivationNodeKind.IntegritySource`: `ActivationSensor.Integrity`, occurrence `Integrity`, `AtBoundary`, repeats, provenance `Integrity`.
  - **Memory.** Its activation memory holds its pulse count and latest pulse.
  - **Queue.** `ActivationNetwork.QueueIntegrity` reads the occurrences the device takes from the committed snapshot (`PhysicsInteractionSnapshot.IntegrityOccurredIn(tick − 1)`). That read is stateless, so a discarded candidate leaves nothing behind.
  - **Bundle refusal.** The bundle refuses a node naming an observer its element does not declare (`AnIntegrityNodeMustNameItsOwnObserver`).
  - **Cause collider.** A physical cause must name a collider, and the first device run refused the pulse for lacking one ("Invalid activation provenance"). The cause now names the striking body's lowest-id collider (R11).
- **C6.** The test is renamed `AStorelessObserverPublishesAndSignalsAndChangesNothingElse`.
  - **Device part.** A Bowling ball falls onto a 1 × 0.4 × 1 m slab, a strike of about 10 N·s against 0.5 N·s. A wired Lamp must latch at the first occurrence's tick + 1, its input naming the node, the ball and that substep. The prediction held.
  - **Unwired control.** `AnUnwiredIntegrityNodeLightsNoLamp`: the Lamp never latches.
  - **Store control.** "An observer with a store still opens its outlet" is covered by `BalloonTests.AConnectedEnvelopeRupturesAndEmptiesWithoutMovingItsDeclaredTie` (Broken, store mass 0). It runs against the changed opening code and is not duplicated.
  - **Setup slips before it ran.** The slab parameters were below the Wall's minimums, and the construction revision was 4 instead of 2.
- **Builds.** `.tools/eco-logs/e8-build-1.log` to `e8-build-7.log`: each 0 warnings, 0 errors.
- **Process slips.**
  - A `ContactObservationTests` line (`Assert.Equal(new[] { first, second }, …)`) was written before its exact text was validated.
  - A `ContactTouchTests` comment ("[4P + 40, 4P + 56]") was written in a form matching neither validated draft. A validated patch replaced it before any build or commit.
  - The first validated `ContactTouchTests` draft had an undefined helper. The corrected full file was re-validated before it was written.
  - `.tools/commit-msg-g2b.txt` (gitignored) was written without Anvil validation.
- **E8 addendum (agent aba48ed6468c83102).** WIP commit f78ef691 passed the hook (its scoped run: 151 passed, 0 skipped). The follow-up WIP commit "integrity pulses reach counters" then:
  - made the integrity read a required `ConsumeScheduled` argument (R13);
  - fixed a defect the new tests exposed, where a Counter wired to an Integrity node faulted the committed read (R12);
  - added `IntegrityPulsesCountEachOccurrenceAndRefuseStaleReads` (network level: two pulses counted, plus gapped, repeated and same-tick refusals);
  - added `ASecondStrikeSendsASecondIntegrityPulse` (device: two balls, a Counter of target 2 latching at the second occurrence's tick + 1). Both predictions held after R12.
  - `ContactObservationTests` 40/40.
  - The unfiltered test project (`.tools/eco-logs/e8-tests-full-project.log`) ran 8423 tests: 8410 passed, 0 skipped, 13 failed. All 13 failures are the "`CSHARP_STATIC_GATE_BINLOGS` is required" refusal: 10 `CSharpStaticGateTests`, 2 `WireSchemaGuards` and 1 `GameFloatGuardTests`. They need the full round's compiler logs. Builds `e8-build-8` to `e8-build-11`: 0 warnings.
- **E8 addendum 2 (agent aba48ed6468c83102).** Follow-up WIP dc60d410 passed the hook (151/0/0). A sweep of the passage-specific sites in `ActivationNetwork` found nothing else an integrity source needs:
  - the sticky-input self-race and joint-timer exclusions apply to raw-cause (AtCause) repeats;
  - late arrival does not apply, because an integrity pulse is stamped at its read boundary.
  - **Consumer theory.** The device counter test became the theory `EveryActivationInputAcceptsRepeatedIntegrityPulses` over every catalogue activation input: lamp, counter, delay, hold_timer, latch (SetIn), fan, cannon and wound_spring.
    - Seven predictions held first time.
    - The hold_timer prediction (a latched row at the first read) was wrong: no row latched and no fault occurred. Its declared timer rearms on completion and has no elapsed signal, so it never latches a row. The case now asserts that its window starts counting at the first read and that the second pulse leaves the start unchanged. That case passes.
  - Affected classes (ContactObservation, HoldTimer, SignalRoute, ActivationTimer, OrientationSensor, RetentionRequest, Counter, Passage): 325/0/0. Build `e8-build-13`: 0 warnings.
- **E8 addendum 3 (agent aba48ed6468c83102).** WIP ae418d35 passed the hook (151/0/0).
  - **Same-tick theory.** `EveryActivationInputAcceptsTwoIntegrityPulsesInOneRead` drops both balls 0.3 m, so both occurrences reach one read: two pulses from one emitter at one boundary.
    - The first run refused admission: the level balls started overlapping. Spreading them to ±0.35 m fixed that.
    - At ±0.35 m, the staggered ball dropped 1 m landed near the edge and struck a third time. So only the level pair uses the wider spread.
    - All 8 same-tick predictions held, the Counter latching at the first read, with no fault. The kind-specific passage sites therefore need no change.
  - **R14.** `EventSourceRows` members are required, and staging refuses sources without their snapshot or touch rows.
  - Affected classes (ContactObservation, ContactTouch, EventRingProducer, EventRingBuffer, SignalRoute, HoldTimer, Counter, Balloon, WorkshopGpuDevice, WorkshopSave, LaunchLessonSolve): 567/0/0. Build `e8-build-16`: 0 warnings.
  - The unfiltered project run predates R14. R14 is the only production change since that run.
- **E8 addendum 4 (agent aba48ed6468c83102).** WIP ef9ac5cd passed the hook (151/0/0).
  - **Test contract corrected.** The third occurrence at ±0.35 m is correct re-arm behaviour (D6), not a defect, so the per-variant spread was undone.
    - Both theories now use ±0.35 m.
    - They key their predictions on occurrence numbers. They assert the numbers run 1..n (n ≥ 2) and name both balls, rather than requiring exactly two occurrences in record order. Records sharing a substep are sequenced by body.
  - **Same-tick Lamp.** The Lamp case now asserts that its cause is occurrence 1's.
  - All 16 predictions held. ContactObservationTests: 55/0/0. Build `e8-build-17`: 0 warnings.
- **E8 addendum 5 (agent aba48ed6468c83102).** WIP 20a1be1f passed the hook (151/0/0). The coordinator's rulings of 20 Dec 2026:
  - accepted the Balloon substitution, now named in the C6 matrix row;
  - accepted the hold_timer revision and the 1..n theory;
  - asked for tests of the R14 refusal and R12's counter path classification.
  - **New tests.**
    - `ContactTouchTests.StagingFromIncompleteEventSourcesIsRefused`: a direct `Stage` call with default sources gets the typed refusal.
    - `ALampRacesAnIntegrityPulseAgainstCountsOfIt`:
      - counted only (control): the Lamp latches the Counter's threshold;
      - direct and counted: the pulse is the threshold's required predecessor (Through), so the Lamp latches the pulse;
      - two parallel Counters: neither threshold precedes the other (Bypass), so the Lamp latches one of the two thresholds.
      - Every checkpoint passes read validation.
  - All 4 predictions held. Build `e8-build-18`: 0 warnings.

## E9 G1: the contact-row index and any owner (20 December 2026, agent aba48ed6468c83102)

- **Merge.** origin/main `312d9ad9` (ENGINE-SPATIAL-QUERIES) merged once as `e4019123`; its hook passed 151/0/0. D1 re-checked against the published names: `Spatial.BodyColliders(bodySlot)`, `_colliderPool`, `DecodeSpatial`. The file list held, with two additions: `Rows/ContactRowIndex.cs` and `Rows/ContactQualification.cs`, registered in `RuntimeSources.props`.
- **Decisions.** R15–R22 in the contract's change log, entry 5.
- **Tests and predictions.** `ContactRowIndexTests.cs` (new; C1–C5, C12's bundle owner cases, the AC5 guard). C1 (3), C2 (3), C3, C4 and C5 (2) passed on their first run, as predicted. First-run failures, none of them numerical:
  - C12 bundle graft: the Domino already carries an `ActivationOut` port and a signal node, so the graft duplicated the port and left the event and port references dangling. Corrected test setup: the donor's node, event and output port replace the Domino's.
  - AC5 guard: `LoadContactWorks` matched the loop pattern, because it reads the work table once a tick. That is a decode, not a scan per contact. **Guard scope corrected, not loosened:** the per-contact and per-row loop pattern applies to the row paths and the release reader. `LoadContactWorks` is held to the property the story deletes there, no per-work target list (no `_dynamicBodies`, no `MatchesTarget`), with positive controls on the old form. The loop pattern also gained `_dynamicBodies.Count`, with a control.
- **Converted tests.**
  - The first unfiltered project run (`.tools/eco-logs/g1-tests-project-1.log`, before the new tests) had 8,583 tests and 14 failures: the 13 known "`CSHARP_STATIC_GATE_BINLOGS` is required" refusals, plus `WorkshopBumperTests.WorkRequiresUniquePhysicalStaticOwnerAndDynamicTarget`, which asserted the deleted static-owner refusal. It is now `WorkRequiresAnAdmittedOwnerADynamicTargetAndUniqueOwnership` (R20): the dynamic ball as owner is admitted; an owner naming itself (ball or bumper) and the ball naming the static bumper are refused.
  - Full round 1 found two more in `tools/BundleElements.Tests`, a project not run before the round: `BundleValidatorTests.ContactDischargeRequiresExactStoreAndTypedSpeed` ("dynamic owner") and `SignalBundleValidatorTests.ContactLoadsValidateSelectedFrameFaceParameterAndGeometricDomain` (a pressure plate with the ball's dynamic mechanical). Both now assert admission (D2). A sweep of the other test projects found no further static-owner assertion.
- **Maintainability.** The first gate run failed one metric, `GasReadValidation.ValidateAdvance` CC 28, which G2's integrity changes raised. The integrity check was extracted as `IntegrityAdvancesLawfully`, a behaviour-preserving extraction. The gate then passed with 0 violations; the Gas, Balloon, ContactObservation, ContactIntegrity, ContactTouch and related classes passed 278/0/0.
- **Docs.** Sensors §3 and Multi-Domain §1 were done in G2. (Correction, E10: inaccurate. G2 had not added the touch predicate, end rule, touch events, re-arm or D7's measure to Sensors §3; they were added in the review-repair batch.) The six owned element rows are moved to present for this story's clauses, citing their tests (CAT-009:57, EL-084:89, EL-088:100, EL-101:82, EL-106:93, GAP-09:87). Stale static-owner statements are corrected in EL-094:95 and EL-101:156. Also updated: the engine-stories-index row 3, the epics planning inputs (resolution bullet) and the status, and the deferred-work per-pair entry, now owned by ENGINE-FRACTURE (D9). Two items needed no change, and are recorded so neither reads as skipped:
  - **Isolation authority:** §5 of `architecture-and-isolation.md` has no Current-status line for contact events (searched; only the backlog story list names this story).
  - **Cross-batch item 32:** applied by `docs-planning-graph-consistency` (`b618463d`, list closed; only item 28 not applied). CAT-003:39, EL-101:70 and EL-090:128 carry EL-090:42's hard-wired-path wording.
- **R4 counts (AC4, recorded, not gated; D10).** Per substep, per row kind, with R_k rows of a kind and C contact points:
  - **Before** (the replaced paths, from their structure): the trigger loop read every trigger per contact, and the per-row grouping read every contact per load, integrity and touch row. Both scale as R_k × C. In C5's fixture (C = 2 while the bouncing ball touches the plate: the resting ball on the floor plus the ball on the plate), that is 1 × 2 per kind with no unrelated rows and 65 × 2 = 130 per kind with 64.
  - **After** (the index): a contact reads only the rows on its two colliders. In C5's fixture that is 1 entry per kind for the plate contact and 0 for the floor contact, with or without the 64 unrelated rows of each kind. C5 asserts tick by tick that the counters (`RowEntries`, `RowContacts`) are equal for 0 and 64 unrelated rows. Its positive control asserts that one touch row on the floor adds exactly 4 per tick to the touch counts (one floor contact a substep), which confirms the counting basis.
  - The per-tick counter values were not printed. **Wall-clock medians before and after were not measured.** Detailed performance stays at its named qualification gate (playable-first).
- **Candidate.** `6fae4f0a` (G1 code, tests and docs; hook 151/0/0), then `d30293e7` (the two BundleElements.Tests conversions; hook 151/0/0).
- **Full round 1** on `6fae4f0a`. The compiler-proof capture (five matching binlogs) and the deferred filter: CuriousContraptions.tests 8,600/0/0, Coverage 135/0/0, E2eRunner 374/0/0, WorkerAotGuard 17/0/0, BundleElements 333 passed and 2 failed (above). Logs are in `.tools/eco-logs/g1-round/`.
- **Full round 2** on `d30293e7` (superseded by round 3 after the AC5 walk below). env.log: HEAD `d30293e7` before and after, status clean before and after.
  - Builds: restore, playtest, solution, web, CheckStagedTests and VerifyPolicy all exited 0; the binlogs are under `CSHARP_STATIC_GATE_BINLOGS`.
  - Tests: **9,461 passed, 0 failed, 0 skipped**. CuriousContraptions.tests 8,600; BundleElements.Tests 335; E2eRunner.Tests 374; Coverage.Tests 135; WorkerAotGuard.Tests 17.
  - Maintainability: violations 0. Registration check: 1,060/0/0. `git diff --check origin/main`: clean. Logs are in `.tools/eco-logs/g1-round-2/`.
- **Counts reconciled.**
  - Predicted: CuriousContraptions.tests 8,600, which is the 8,583 unfiltered (the deferral list names no method in this project) plus 14 in `ContactRowIndexTests` plus 3 world admission cases. It held exactly.
  - The other projects were predicted at main's 860; the actual is 861. The extra test is in BundleElements.Tests: G3's `BundleValidatorTests.AStorelessContactWorkIsAdmittedOnlyAtTargetSpeedZero`.
  - Against main's 9,365, the branch adds 96 tests: 95 in CuriousContraptions.tests (G2, G3 and G1) and 1 in BundleElements.Tests. The renamed tests change no count.
- **AC5 Deletes walk** on `d30293e7`, item by item from E2:
  - Static terms: gone from `ValidateContactNode`, `ValidateLoad`, the trigger, load and work readers, `ContactWorkReleases` (`Owns` deleted), `CommitContactObservations` and `MeasureContactLoads`. The engine's remaining `RigidMotionKind.Static` test is `ReadBodies`' zeroing of a static body's velocities, which is not an owner test.
  - The scans: the trigger loop, `TryRelease`'s rule loop, `Commit`'s point scan per release, `Measure`'s record loop per row, `CommitIntegrity`'s sample list per observer and `LoadContactWorks`' target lists are all gone. `Commit` still loops over the substep's L4 release rows for each pending release, to find that release's row. That loop is bounded by the admitted releases, not by contacts or rows.
  - The integrity store, single collider, Broken skip and phase-diff event, the ABI Broken-occurrence check and the required work store: done in G2 and G3.
  - `_loadContacts`: **still present** as the per-row bucket `MeasureContactLoads` fills from one row's hits. A literal AC5 search would find it, so it was renamed `_loadRowContacts` in `e9e14eb7` (no behaviour change), and the guard's replaced-name pattern now refuses `_loadContacts`, with positive and negative controls.
  - `MatchesTarget` remains as the world-byte reader that sensors, chambers and the world reader call. It resolves through `ReadTargetMembership` to `TargetAdmits`, so it is the same rule behind another entry point, not a second rule.
- **Full round 3** on `e9e14eb7`, **the reviewed candidate**. The rename commit's hook passed 151/0/0. env.log: HEAD `e9e14eb7` before and after, status clean before and after.
  - All builds exited 0 with matching binlogs.
  - Tests: **9,461 passed, 0 failed, 0 skipped**, the same per-project counts as round 2, as predicted.
  - Maintainability: violations 0. Registration check: 1,060/0/0. `git diff --check origin/main`: clean. Logs are in `.tools/eco-logs/g1-round-3/`.

## E10 Review-repair batch (20 December 2026)

Both independent reviews of `e9e14eb7` failed. The coordinator's 14 rulings are repaired in `942ae4f5` (code, tests and docs; hook 151/0/0) and `cb5d609d` (a maintainability extraction; hook 151/0/0). Decisions are R23–R27 in the contract's change log, entry 6; the triage is in the contract's Review Triage Log. origin/main stayed `312d9ad9`, so no merge.

- **Item 1, touch predicate and concentration.** The first version took concentration from points with a pre-solve gap ≤ 0; it broke C7b. The predicate became the end-of-substep gap (`EndGap` = gap + the normal row's committed approach × dt, set in `ContactObservations.CommitPoints`), the one touch predicate for touch rows, integrity re-arm and concentration. A speculative point the solve closes ends about 0.2 mm below zero; that margin is the predicate's fragility, recorded, not a tolerance. The new guard was red first on the old predicate.
- **Item 2, sweep.** After the `ExpireContactRowPairs` map: the contact-row methods hold no other per-pair or per-contact row scan; `DecodeContactRows`' loops are the once-per-tick decode; `ValidateTouchPairs` is map-based; `ReadContactWorks`' per-occurrence body scan became a body-slot map; the expiry loop over `_integrityStates` and `_touchStates` is bounded by live pairs.
- **Item 4.** `TrySourceLatch` already enforces `first.Time <= input.Time`, so the new clause is defence in depth; the test pins the refusal through the checkpoint proof.
- **Item 5, compile sweep.** The remaining observer construction sites were found by building: `ContactObservationTests`, `ContactTouchTests`, six in `GasRuntimeTests` and `SpatialQueryTests`. Each declares its repeat by what it tests: repeating strikes `EveryStrike`, gas stores `Once`.
- **Item 6.** Prediction before the run: no release (approach 3–3.5 m/s against admission 3.5), and the bounce `approach·(e·M − m)/(M + m)` within 0.03 m/s. Held.
- **Item 8, the device case's first run failed on my prediction, not the engine.** I predicted the lamp would latch in the tick after the trigger (as an integrity pulse does), and the range check `InRange(23, 240)` failed: the latch came at tick 22, the trigger's own tick. A contact trigger is read in the same tick (Sensors §3); only integrity reads next tick. The lamp-tick bounds were replaced by the causal contract: the latch's `EventOrdinal` equals the trigger's ordinal, which pins the latch to that trigger whatever tick it lands on, and the lamp tick is not before the trigger's. Same-tick against next-tick latching is not a gameplay timing feature under the fidelity policy, so no tick bound is kept.
- **Item 11, cause of GasRuntime's second occurrence** (`.tools/eco-fix/item11-dump.log`). GasRuntime's extra occurrences were re-strikes of the same body (the floor) at ticks 264 and 409, each after a bounce had ended the touch, so the pair re-armed. Balloon's were occurrence 1 on the ceiling wall at tick 86, then the anchor at ticks 276 and 309, a new pair armed on its own. Both are `Once` now and publish exactly one.
- **Item 13, sweep** (`.tools/eco-fix/item13-sweep.txt`). Every removed or renamed test name since `312d9ad9` and "static owner" wording were searched in current planning docs after the edits. The remaining hits are in dated readiness batch records and audits (`batch-m.md:95` and `:126`, `batch-l.md:136` and `:139`, `audits/elements-batch-l.md:101` and `:118`), left as history.
- **Affected suites.** After items 5, 6 and 8: 646 passed and 1 failed (the device case above); after its correction `ContactRowIndexTests` 18/0/0. The widened affected run (docs, static gate and the gas, contact and spatial classes): 774 passed; the only failures were the 10 `CSharpStaticGateTests` "`CSHARP_STATIC_GATE_BINLOGS` is required" refusals, expected outside the full round.
- **Full round 1** on `942ae4f5` (`.tools/eco-logs/eco-fix-round/`): every build 0; tests 9,482 passed, 0 failed, 0 skipped; registration passed; diff-check clean; **maintainability failed**: `GasReadValidation.ValidateOwners` CC 27 > 25, raised by item 5's repeat term. The integrity loop was extracted as `IntegrityMatchesDeclaration`, a behaviour-preserving extraction (`cb5d609d`); the gate then passed with 0 violations and the gas classes passed 272/0/0.
- **Full round 2** on `cb5d609d`, **the candidate** (`.tools/eco-logs/eco-fix-round-2/`). env.log: HEAD `cb5d609d` before and after, status clean before and after.
  - Every step exited 0: restore, playtest, solution, web restore, web, CheckStagedTests, VerifyPolicy, tests, maintainability, registration, diff-check.
  - Tests: **9,482 passed, 0 failed, 0 skipped**. CuriousContraptions.tests 8,621; BundleElements.Tests 335; E2eRunner.Tests 374; Coverage.Tests 135; WorkerAotGuard.Tests 17.
  - Maintainability: violations 0. Registration check: 1,060/0/0. `git diff --check origin/main`: clean.
- **Counts reconciled.** CuriousContraptions.tests rose by 21 from 8,600, as predicted from the new cases: `OnlyATouchingPointLendsItsConcentration` 2, `ASharpTipThatOnlyApproachesLendsNoConcentration` 2, `APulseDatedBeforeTheSourcesFirstIsRefused` 2, `AnIntegrityPairNamesTheBodyTakingAClippedExtrusionsContact` 2, `TheWorldReaderRefusesAWorkNamingItsOwnOwner` 2, `ARepeatSurvivesEveryBoundaryAndTheReaderHoldsItsRule` 5, `ADynamicTilesContactNodeFiresAndLatchesItsWiredLamp` 2, the C9 `Once` control 1, `ContactRowAdmission` repeat cases 2 and `ObserverBundle` `UndefinedRepeat` 1. The other projects are unchanged.
- **AC4 (item 9).** Values and method in the contract's [AC4 evidence](../spec-engine-contact-observations.md#ac4-evidence); raw output in `.tools/engine-contact-observations-evidence/`. Before-values cover the Work kind only: main has trigger and load rows and a store-bound integrity observer but no `LawScene` helper for them, so they were not measured there, and main has no touch rows. Main's rules visited grow as ≈ 7.6 × (N + 1) per tick (1,952 at N = 256); the candidate's index reads stay 3.597 per tick at every N. Wall-clock medians: N = 0, main 37 ms and candidate 34 ms; N = 256, main 77 ms and candidate 80 ms (slowest baseline 130 ms). Not gated.
- **Process slips (F9, non-blocking).** During the item-1 repair some edits were written before their Anvil validation and were validated afterwards. During AC4, the two throwaway-harness edits in the temporary worktrees (the `using` and `#pragma` lines) were written without an Anvil call, and the candidate harness's creation was validated by preview, not full content.

## E11 Recheck batch (20 December 2026)

Both rechecks confirmed the E10 repairs and found N1 (High) and N2–N3 (Low). Coordinator rulings of 20 December 2026; decisions R28–R30 in the contract's change log, entry 7. Candidate `b0d3432d` (hook 151/0/0). origin/main stayed `312d9ad9`, so no merge.

- **N1.** `CommitIntegrity` now picks, for a `Once` row in its first rupturing substep, the strongest body over the threshold (largest measure; on equal measures the lowest identity, which the ascending measure order gives for free), and publishes through one `PublishIntegrity` shared with `EveryStrike`. Tests through the device (it validates every committed read, so the old double publication faults there). Two Tennis balls, 0.25 m, released together with their lowest points 0.3 m above a 2 m wide integrity block (0.02 N·s):
  - **First design, rejected by its setup precondition, not by an assertion.** A Tennis ball (0.35 kg) beside a Bowling ball (4 kg), 0.1 N·s: the `EveryStrike` twin published only the Bowling ball in the first rupturing substep, so the two strikes were not simultaneous over the threshold and the case would not exercise the winner rule. Redesigned to two balls with identical geometry that differ only in mass (1 kg and 4 kg), at 0.02 N·s, so their contacts start in the same substep. The tie case passed under both designs (two Bowling balls, then two 4 kg Tennis balls). The redesign's first run also used incomplete instance parameters (the device refuses a partial set; all five declared values are now given).
  - Predicted and held: light-then-heavy, one occurrence naming the 4 kg ball (instance 3, the higher identity), count 1, at the twin's strike ordinal, read Broken with count 1; equal masses, instance 2; the `EveryStrike` control publishes (1, instance 2) and (2, instance 3) in that substep; 2 s of Advance without a fault in each.
  - Not run red-first (no reverting of the fix); by reading, the old loop published count 2 for the `Once` row in that substep, which `PhysicsGpuAbi.ReadIntegrity` refuses.
- **N2.** `CaptureIntegratedVelocities` copies each dynamic body's `MotionV`/`MotionW` (the velocities `IntegrateBodies` moved it with) right after integration; `CommitPoints` reads the end gap at them. Prediction: no behavioural change in the contact, touch and integrity suites, since a closing point carries impulse and a separating one moves clear either way. Held: the affected run had 468 passed and only the two first-design N1 failures above.
- **N3.** Two relational unit cases replace the formula copy: separating at 0.5 m/s from −0.1 mm ends with a positive end gap (predicted about +1 mm); kicked to 3 m/s ends below 3.1 mm (Push predicted to leave it near −0.1 mm; the kicked speed would open 6.2 mm). The values themselves were not printed. Both passed on first run, as predicted.
- **Full round** on `b0d3432d` (`.tools/eco-logs/eco-fix-round-3/`). env.log: HEAD `b0d3432d` before and after, status clean before and after, `node --version` v26.12.1 (pinned toolchain).
  - Every step exited 0: restore, playtest, solution, web restore, web, CheckStagedTests, VerifyPolicy, tests, maintainability, registration, diff-check.
  - Tests: **9,487 passed, 0 failed, 0 skipped**. CuriousContraptions.tests 8,626; BundleElements.Tests 335; E2eRunner.Tests 374; Coverage.Tests 135; WorkerAotGuard.Tests 17.
  - Maintainability: violations 0. Registration check: 1,060/0/0. `git diff --check origin/main`: clean.
- **Counts reconciled.** CuriousContraptions.tests rose by 5 from 8,621: the N1 theory 2, its control 1 and the two N3 cases 2.
- **Advisor check before handback, then candidate `a5c583c2`** (hook 151/0/0), superseding `b0d3432d` as the round-proven candidate:
  - The tie row could pass under any tie rule if one side's measure were larger by a ULP. Added `EqualMirrored` (instance 2 on the +x side). Predicted: instance 2 wins in both placements if and only if the tie is exact. Held, so the tie row tests the lowest-identity rule.
  - The N3 kicked case's note named a defect it cannot catch (it passes the Push velocities to `CommitPoints` itself, and a kicked point touches through its impulse). It now names the interface it pins; R29 records that the angular term is ω before the midpoint turn (exact for translation only). (Correction, E12: this bullet and R29 first said the engine wiring has no Run-level effect. That was false: velocities also change after Push with no impulse on a contact, as Finish relaxes joint and drive rows, PostBounce and Kick run, and CarryMomentum changes spin. The true statement is that no Run-level case is pinned and the wiring is held by reading, R30.)
  - Scoped run: the N1 tests and `ContactObservationsTests`, 9/0/0.
- **Full round** on `a5c583c2` (`.tools/eco-logs/eco-fix-round-4/`). env.log: HEAD `a5c583c2` before and after, status clean before and after, `node --version` v26.12.1. Every step exited 0. Tests: **9,488 passed, 0 failed, 0 skipped** (CuriousContraptions.tests 8,627, +1 for the mirrored tie; BundleElements.Tests 335; E2eRunner.Tests 374; Coverage.Tests 135; WorkerAotGuard.Tests 17). Maintainability: violations 0. Registration check: 1,060/0/0. `git diff --check origin/main`: clean.

## E12 Wording repair L1–L2 (20 December 2026)

The informed recheck of `a5c583c2` failed on two Low wording findings; the blind recheck passed and the code is approved. Coordinator ruling of 20 December 2026: one comment- and records-only commit, no behaviour change, proof reused from round 4.

- **L1.** The comments said the end gap is the pose the substep ended in. Reworded in `ContactObservations.CommitPoints`, `CaptureIntegratedVelocities`, `ContactPoint.EndGap`, `BudgetResolver.RowSpeed` and Sensors §3: the end gap is predicted to first order from the velocities L7 integrated with; exact for translation; the angular term uses the spin before the midpoint turn (`GyroscopicStep.Turn` applies ω+½hω̇), an O(h²) difference of the same order as the linear prediction's own error for a rotating point. R29 carries the same basis sentence, citing the ruling.
- **L2.** The claim that the engine wiring has no Run-level effect was false: velocities also change after Push with no impulse on a contact (Finish relaxes joint and drive rows, PostBounce and Kick run, `CarryMomentum` changes spin). Replaced in R29, the kicked-case note in `ContactObservationsTests` and E11 (correction note) by: no Run-level case is pinned; the engine wiring of integrated velocities into `CommitPoints` is held by reading (R30). No test added.
- **Proof reused from round 4 on `a5c583c2`** (`.tools/eco-logs/eco-fix-round-4/`, 9,488/0/0), because the relevant inputs are unchanged: the C# diff from `a5c583c2` (`.tools/eco-fix3/cs-diff-from-a5c583c2.diff`, 5 files, 18 insertions, 11 deletions) touches only `///` and `//` comment lines; a filter of its added and removed lines for anything that is not a comment returned nothing. The rest of the change is Markdown.
- **Checks on the comment-only tree** (`.tools/eco-fix3/`):
  - Incremental solution build with binlog (`solution.binlog`): 0 warnings, 0 errors, so the XML doc edits raise nothing.
  - Affected suites (`ContactObservation*`, `ContactTouch*`, `ContactRowIndex*`): 116 passed, 0 failed, 0 skipped.
  - Maintainability: violations 0. `git diff --check`: clean.
  - The normal hook ran on the commit.

## E13 Publication receipt (20 December 2026)

- **Approval.** SnapshotApproval on `f44227f9b82eb01188701aa3540fca5a28c39f23` by the informed reviewer `a9d93e439fef8967d`; the blind reviewer `a10a7b22662bfc1ba` also passed. Relayed by the coordinator on 20 December 2026.
- **Before the push.** `git ls-remote origin main` returned `312d9ad93b9148e54a8e33b7a9cff939d1493c25`. `git merge-base --is-ancestor 312d9ad93b9148e54a8e33b7a9cff939d1493c25 f44227f9b82eb01188701aa3540fca5a28c39f23` exited 0.
- **Push.** `git push origin f44227f9b82eb01188701aa3540fca5a28c39f23:refs/heads/main` through the normal hooks (no force, no `--no-verify`), started 2026-12-20T10:47:10Z, exit 0 at 2026-12-20T10:47:14Z; the remote reported `312d9ad9..f44227f9`, a fast-forward.
- **After the push.** `git ls-remote origin main` returned `f44227f9b82eb01188701aa3540fca5a28c39f23`.
- **Not verified.** Remote production build, Pages artifact and deployment are unverified (owner instruction, 29 October 2026: do not wait for CI). Browser qualification is pending until the post-catalogue E2E phase.
- **This receipt** is a documents-only commit on top of `f44227f9`, pushed the same way; its own SHA and readings are reported to the coordinator, not recorded here.
