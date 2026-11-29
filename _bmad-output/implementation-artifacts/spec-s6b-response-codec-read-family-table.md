---
title: 'Table-driven wire response codec (S6b)'
type: 'refactor'
created: '2026-11-23'
status: 'done'
baseline_revision: 'cf412a43b0bbf300fd23c8468f7f7c3b7a7fe069'
review_loop_iteration: 0
followup_review_recommended: false
context:
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/_bmad/custom/project-engineering-contract.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
warnings: [oversized]
deferred: []
---

<intent-contract>

## Intent

A new committed response family currently extends separate vector construction, field emission and decode sequences. One static, strongly typed table gives each family one codec row and keeps the response shell focused on envelope and ownership.

## Boundaries & Constraints

- Keep every currently supported family, accepted field value, canonical default and typed refusal. Preserve envelope-first shape admission using generated `WorkshopResponseVerify.Verify`, required `physical_commit`, and the semantic validation order on each direction. Keep the existing distinct rejection precedence at family decode and wrapper boundaries.
- Keep each response kind and its exact identity, capture, scene and schedule rules, including the E66 autonomous terminal endpoint. A tick-zero admission may omit motion. A missing motion vector at a nonzero tick retains the current `MissingField` refusal. Keep exact presentation ownership on scene-bearing responses.
- Create vectors before the response table starts. Emit inline structures at their generated field-add sites. Use one immutable table of static typed delegates and stack or value storage for traversal. Preserve nullable motion, empty or omitted vector behavior and existing builder reuse without new per-tick heap allocation.
- Keep the schema, generated accessors, `OpenFrame`, read/domain rules, ACK/Schedule authority, other codecs and runtime/TypeScript routes outside the owned family dispatch. Use generated APIs as the sole shape authority. Avoid a parallel inventory, handwritten schema counts or layouts, reflection, element-specific behavior, alternate production paths and output-byte assertions.

## I/O & Edge-Case Matrix

| Row | Input | Expected behavior |
|---|---|---|
| R1 | Distinct populated admission, committed, moving and scene-bearing responses | Current conformance samples preserve individual family values, typed identities and defaults. |
| R2 | Committed response with every family populated together | Each family is present and decodes to its independently authored values. Motion is checked by decoded interval and owned samples. |
| R3 | Known response envelope with invalid generated shape, or with required physical identity absent | Generated verification refuses before domain admission. Frame faults retain their existing typed reasons. |
| R4 | Tick-zero read without motion and nonzero tick without motion | Tick zero preserves null. The nonzero tick reports the existing typed `MissingField` and message. A valid committed interval decodes through the body binding. |
| R5 | Compact applied/refused/memory acknowledgement, scene-bearing admission and completed autonomous endpoint | Preserve exact kind, zero/nonzero identity rules, owner and capture validation, and decoded fields. |
| R6 | Independent semantic defects crossing decode and wrapper phases | Preserve the first typed refusal and its message on the same inputs as the baseline. |

</intent-contract>

## Code Map

Baseline and policy revision `cf412a43b0bbf300fd23c8468f7f7c3b7a7fe069`, sole parent `676e2d81e58fa803f8c484eda759f73f0fe9ba8e`. Isolated `slice-s6b-response-codec` checkout. Single structural engine-tier slice. S6 Query's exact approval and original evidence are in [E1](run-logs/spec-s6b-response-codec-read-family-table.md#e1-entry-and-published-query).

**Status.** The implementation owner's candidate passed 8102 native tests with zero failures or skips. Independent engine-tier review and the normal hooked commit follow. [E10](run-logs/spec-s6b-response-codec-read-family-table.md#e10-authoritative-native-round-and-handoff)

Owned scope:
- `engine/gpu/WorkshopWireFlatBuffers.cs`. Keep helpers in this existing Core-owned source. Extract current inline loops as family helpers and replace only family dispatch and response assembly. Existing family partials supply unchanged routines.
- `CuriousContraptions.tests/WireConformanceTests.cs`, `WireFaultTests.cs` and `WorkshopWireTests.cs` in the same project. Reuse existing sample constructors and assertions. Keep scoped tests in those files unless a reusable full-family fixture needs its own file. Record the exact path before an addition and run the registration check if triggered.
- `TODO.md`, `docs/planning/invest/delivery-batches.md` S6 record, `_bmad-output/implementation-artifacts/sprint-status.yaml`, this contract and its run log. Keep later S6c–S6g product and contract changes for their serial dispatches. Update `deferred-work.md` only if triage establishes a qualifying item.

### Capability probe

- `WorkshopRead`, `PhysicsPresentationRead` and the current response codec supply 24 families. In baseline decode order they are bodies, capture latches, activations, timers, energy stores, contact works, electrical, drive targets, ropes, rope guides, compliant surfaces, transmissions, electrical logic, actuator drives, contact loads, activation memory, motion, retentions, chamber regions, finite-work actuators, gas stores, integrity observers, airflow and coordinate travel. This describes the supported domain families. The generated verifier alone decides the field layout.
- Wire shape and kinds are present through `OpenFrame`, `ValidateResponseHeader`, `WireConformanceTests.VerifierFailuresAreRefusedInCSharp`, `MalformedFramesAreRefusedOnBothSidesForTheSameCheck`, both directional response conformance theories and `CSharpRefusesCommandOwnershipOnAnAutonomousEndpointEncodedByTypeScript`. `WireDecodeTests.AnAppendedFieldIsRefusedAtEveryRootInANestedTableAndInASave` already proves the generated verifier's current extra-field refusal. Missing direct coverage is recorded below.
- `WorkshopMessages.ValidatePhysicalRead`, `ValidateCapture`, `ValidateScheduleIdentity` and `ValidatePresentationOwners` retain their contracts. Installed response admission, motion, defaults and scene ownership use the conformance admission/moving/scene samples and `WorkshopWireTests` response-header controls. [Probe and trace](run-logs/spec-s6b-response-codec-read-family-table.md#e2-planning-trace).
- Direct edits are the Core response shell in `engine/gpu/WorkshopWireFlatBuffers.cs`, conformance and populated fixture in `CuriousContraptions.tests/WireConformanceTests.cs`, the motion comparison in `CuriousContraptions.tests/WireFaultTests.cs`, and refusal fixtures in `CuriousContraptions.tests/WorkshopWireTests.cs`. Existing generated builder and accessor calls remain the wire interface. The same `FullFamilyRead` input is called by the new case and the unpublished `.tools/s6b-evidence/` timing harness.
- Unchanged consumers are the Core reusable publisher and command codec, browser client and native receipt path, simulation worker egress, Animation worker ingress, nested transfer observations, application codecs and emitted TypeScript conformance. No new prerequisite or owner decision identified. The independent probe is cited in [E4](run-logs/spec-s6b-response-codec-read-family-table.md#e4-independent-capability-probe). The bounded later-slice assignments are in the [S6 delivery record](../../docs/planning/invest/delivery-batches.md#s6-table-driven-capability-plumbing).

## Tasks & Acceptance

1. Capture AC1 and AC4 on the published production source with the pinned environment. Stage the one full-population semantic fixture for reuse as the scratch AC4 input. Record only the original receipt paths and run data.
2. Rewire the owned codec through one static table. Make all nested vectors before starting the root. Preserve body-to-motion and wrapper dependencies with the existing decode phases. Keep the response shell and validators outside family code.
3. Complete the R1–R6 oracles in the named existing test classes. Give each new case an independent value or signal and a control. An omitted row or a row mapped to the wrong family must be observable directly through the public codec.
4. Measure AC1/AC4 on the candidate, capture matching compilers, pass E9 and affected checks, then run the authoritative native solution once for the handoff. Record independent review, affected repairs as needed and final scope before a normal hooked candidate commit.

- AC1. Given the scratch CA1502 capture at threshold 14, when measured before and after, the candidate's `EncodeResponse`, `DecodeResponseRecord` and all added dispatch helpers produce no warning at that threshold. Record actual baseline values.
- AC2. Given the normal maintainability gate, when run for the handoff and final candidate, both E9 canaries pass with zero violations.
- AC3. Given the matching compiler logs and only the generated browser deferral, when the entire native solution runs, every project exits with zero failures and zero skips. Compare to 8098. The four planned new cases give 8102, with any approved change in coverage explained by named case in the run log.
- AC4. Given the identical warmed, full-family committed response and reused builder, when five baseline and five candidate runs time 10,000 native encode/decode round trips per run, the median of the candidate run medians must be no higher than the slowest baseline run median. Keep identical pinned inputs, optimization and measurement method. Repeat only for changed relevant inputs or an unresolved criterion.

### Planning verdict

Scoped Pass on the engine-tier plan at the published baseline. Independent E5 recheck closed its four planning findings. [E5](run-logs/spec-s6b-response-codec-read-family-table.md#e5-planning-audit-closure)

## Implementation Notes

Retained implementation owner `ctx_01a95f2931f0` / `task_526451be804b`, fresh Orca Codex session. Keep existing typed record conversion, canonical envelope and error mapping, scene and memory payloads, and validation ownership. For the existing detailed stage order, see [E2](run-logs/spec-s6b-response-codec-read-family-table.md#e2-planning-trace).

The owned diff replaces the manual family traversals with a single route through typed spans and static delegates. It retains one generated shape boundary and the established wrapper order. The product diff stays within the Core codec and the three named test files, with no package, schema, project or caller registration edit. [E8](run-logs/spec-s6b-response-codec-read-family-table.md#e8-table-implementation-and-matched-scratch-captures)

## Spec Change Log

- Dispatch rederivation applies published S5c and ACK authorities and removes obsolete 25df3cd5 assumptions. [E2](run-logs/spec-s6b-response-codec-read-family-table.md#e2-planning-trace)

## Review Triage Log

- Planning audit identified gaps in empty-emission, dual-defect and semantic-motion evidence and in optional partial registration. Corrections are in R1/R4/R6 and owned scope. [E5](run-logs/spec-s6b-response-codec-read-family-table.md#e5-planning-audit-closure)

### 2026-11-29 — Review pass 1
- Verdicts: six findings, medium six. [E11](run-logs/spec-s6b-response-codec-read-family-table.md#e11-first-implementation-review-and-proof-repair)
- `[medium] [patch]` Blind, optional family emission. Extend the existing compact control to verify the omitted optional vectors.
- `[medium] [patch]` Blind, second wrapper boundary. Add the late-family compound refusal control.
- `[medium] [patch]` Verification Gap, optional timer and peer families. Shares the compact control repair.
- `[medium] [patch]` Verification Gap, malformed timer before missing motion. Check both single fault and competing fault.
- `[medium] [patch]` Verification Gap, early energy wrapper before chamber decode. Extend the existing staged-refusal case.
- `[medium] [patch]` Element-Free Engine, late-phase ordering proof is Incomplete. Shares the energy-wrapper/chamber control.

### 2026-11-29 — Review pass 2
- Verdicts: one finding, medium one. [E13](run-logs/spec-s6b-response-codec-read-family-table.md#e13-affected-review-and-ordering-control)
- `[medium] [patch]` Blind, retention decode before energy wrapper. Extend the existing compound refusal test with both defects present.

### 2026-11-29 — Review pass 3
- Verdicts: zero findings. Affected independent re-review passed. [E15](run-logs/spec-s6b-response-codec-read-family-table.md#e15-affected-review-complete-and-receipt-reconciliation)

## Design Notes

1. Behavior follows S6 O1, decisions 24h and 42, and REQ-08/12/14. Existing outer wire messages continue to carry the same committed domain values and typed failures.
2. Each static row binds one family's typed create, generated Add and decode operation. Offset scratch is scoped to one call. Value-state decoding materializes wrappers at the existing refusal boundaries.
3. Generated accessors and schema declare the wire. Domain values and typed IDs carry owners and semantics. Element packages declare no codec rows.
4. Runtime egress constructs reusable-builder response vectors, then the root. Verified ingress admits headers, decodes family state, validates ownership and returns through existing callers.
5. Worker and schedule publishers still own lifecycle and committed state. Every malformed response is refused at ingress before returning any admitted state.
6. Semantic cases cover compact, distinct, full, defaults, motion, terminal and refusal ordering. Exact canonical fields detect schema-value loss; no simulation tolerances or buffer equality are required.
7. Delete the three manually coordinated family traversal sequences. Prior shape-restatement deletions stay in force.
8. All prerequisites are present. Browser, AOT execution, remote build, deployment and device/release performance remain at their existing gates.

## Verification

Applicable engineering rules are E2, E3, E4, E5, E7, E8 and E9, and element-free D1–D5. E1's dependency and element-independence invariants remain in force. E6 and D6–D7's law, asset and evaluator work are outside the affected codec.

Use the pinned environment and five captures from [local test authority](../../docs/delivery-workflow.md#local-test-authority). AC1 uses the same scratch analyzer method as Query, AC2 uses `dotnet run --file tools/anvil/VerifyPolicy.cs -- --maintainability --project-root .`, and AC4 uses the fixture and method recorded in the run log. Capture full output, exits and durations. Use Orca completion events for long commands. Scoped tests select the three owned fixtures plus `WorkshopWireFlatBuffersTests` and `WorkshopWireDecodeBoundaryTests`. Run registration before relying on a new file. Check ownership, normal hook protection and whitespace.

The implementation owner executes the optimized Debug scratch captures, the five official compiler captures, E9, the affected selection and the authoritative Debug native round. The original commands and compiler paths are in [E8](run-logs/spec-s6b-response-codec-read-family-table.md#e8-table-implementation-and-matched-scratch-captures) and [E9](run-logs/spec-s6b-response-codec-read-family-table.md#e9-matching-builds-and-affected-proof). Source, generated input, dependency, compiler/configuration or environment changes invalidate the affected captures and matching native results. Changes to the reference fixture, relevant codec paths, warmup or timing method invalidate the AC4 comparison.

The implementation owner recaptured Playtest and standard Debug for the proof repairs and ran the named changed cases. The final E9 and native round are assigned to the coordinator. Use the current set in `compiler-order-repair/`, including the original three unaffected captures. The earlier scoped receipts are in [E12](run-logs/spec-s6b-response-codec-read-family-table.md#e12-retained-owner-proof-repair). The production codec and reference fixture still match E8. [E14](run-logs/spec-s6b-response-codec-read-family-table.md#e14-retention-refusal-precedence)

| Row | Named proof | Control and boundary | Executed evidence |
|---|---|---|---|
| R1 | `WireConformanceTests.TypeScriptDecodesEveryResponseCSharpEncoded` and `CSharpDecodesEveryResponseTypeScriptEncoded` | Existing AdmissionRead, CommittedRead, MovingRead and PopulatedRead use distinct nondefault rows and empty families. In the existing compact acknowledgement control, use `WireSchemaLayout` by field name to assert explicit empty vector emission for ropes, energy stores, chamber regions, finite work, gas, integrity, airflow and coordinate travel, and omission of all 16 other response-family vectors by schema field name, including timers. The test pins emission presence and never restates a slot, count or schema member inventory. | [E9](run-logs/spec-s6b-response-codec-read-family-table.md#e9-matching-builds-and-affected-proof), [E12](run-logs/spec-s6b-response-codec-read-family-table.md#e12-retained-owner-proof-repair) |
| R2 | `WireConformanceTests.EveryCommittedReadFamilyRoundTripsTogether` (new) | Populate all domains with distinct typed values and assert each directly, reusing existing valid samples. Check independent wire-side fields through existing generated semantic conformance or accessor use when paired misrouting could round-trip. Missing, swapped or defaulted families fail. Reuse this fixture for AC4. | [E9](run-logs/spec-s6b-response-codec-read-family-table.md#e9-matching-builds-and-affected-proof), [E12](run-logs/spec-s6b-response-codec-read-family-table.md#e12-retained-owner-proof-repair) |
| R3 | `WireConformanceTests.MalformedFramesAreRefusedOnBothSidesForTheSameCheck`, `VerifierFailuresAreRefusedInCSharp`, `WireDecodeTests.AnAppendedFieldIsRefusedAtEveryRootInANestedTableAndInASave`, and `WireConformanceTests.MissingPhysicalCommitIsAResponseVerifierFault` (new) | Intact generated fixture is admitted. Missing required field gives `VerifierRejected` before semantic response admission. Do not recreate an undefined-slot rule. | [E9](run-logs/spec-s6b-response-codec-read-family-table.md#e9-matching-builds-and-affected-proof) |
| R4 | `WireFaultTests.MotionRoundTripsItsIntervalAndOwnedSamples`, `CommittedReadWithoutMotionIsRejected`, `WorkshopWireTests.UndefinedResponseKindWithZeroIdentitiesRefusesBeforeReadAdmission` and `WorkshopWireTests.ACommittedReadWithoutMotionIsRefusedOnDecode` (new), with `CanonicalAcknowledgementRefusesInvalidReadyTimerProvenance` as a control | Competing invalid header and absent motion discriminate order. Tick-zero Read has no motion; committed response preserves the direct `MissingField` wording. With both absent motion and invalid Ready timer provenance at tick one, the earlier `OutOfRange` says `Ready timer retained provenance.`. Valid motion binds to its body/tick. In `MotionRoundTripsItsIntervalAndOwnedSamples` compare the remaining read fields with motion omitted from both operands, and keep the explicit decoded motion interval/sample oracles. | [E9](run-logs/spec-s6b-response-codec-read-family-table.md#e9-matching-builds-and-affected-proof), [E12](run-logs/spec-s6b-response-codec-read-family-table.md#e12-retained-owner-proof-repair) |
| R5 | Both response conformance theories plus `CSharpRefusesCommandOwnershipOnAnAutonomousEndpointEncodedByTypeScript` and `WorkshopObservationTests.ReadOwnershipAndResultAreCheckedWithoutAnEmbeddedScene`, `DemonstrablyFuturePhysicalCaptureRefusesBeforeAuthorityOrPresentation` and `AutonomousCompletionRequiresExactTerminalContentAndAcceptsActualCancelAuthority` | Compare ack variants, installed scene owner controls, physical reads and the E66 completed endpoint with zero command and publication identities. | [E9](run-logs/spec-s6b-response-codec-read-family-table.md#e9-matching-builds-and-affected-proof) |
| R6 | `WorkshopWireTests.EarlyReadWrapperRefusesBeforeLateFamily` (new) | Use generated builders for an admitted twin with canonical capture and retention rows. An undefined retention mode alone preserves the `OutOfRange` wrapper and the cause `Undefined observation discriminant.`. A duplicate capture pair together with that same late defect preserves the wrapper and the earlier cause `Capture identities must be unique and ordered.`. The admitted chamber and energy control, undefined chamber phase alone, and duplicate valid energy-store identity alone distinguish the two errors. The energy/chamber compound reports `Energy store identities must be unique and ordered.`. Undefined retention with duplicate valid energy-store identities reports `Undefined observation discriminant.` before energy wrapper construction. Generated shape verification precedes these semantic refusals. | [E14](run-logs/spec-s6b-response-codec-read-family-table.md#e14-retention-refusal-precedence) |
| AC1 | CA1502 scratch capture at threshold 14 | Baseline 23/19. The candidate emits no warning on either entry point or any added dispatch helper. | [E8](run-logs/spec-s6b-response-codec-read-family-table.md#e8-table-implementation-and-matched-scratch-captures) |
| AC2 | Maintainability and balanced coupling | Both canaries passed with zero violations in handoff and final gate. | [E16](run-logs/spec-s6b-response-codec-read-family-table.md#e16-final-scope-authoritative-native-round-and-close) |
| AC3 | Complete native solution | Matching Debug captures and the generated browser deferrals. Query 8098 plus the four named cases gives 8102. | Final candidate 8102/0/0 in 732.00 s. [E16](run-logs/spec-s6b-response-codec-read-family-table.md#e16-final-scope-authoritative-native-round-and-close) |
| AC4 | Matched full-family native reference runs | Candidate median 9695.80 ns/round trip against the slowest baseline run median of 11701.45. | [E8](run-logs/spec-s6b-response-codec-read-family-table.md#e8-table-implementation-and-matched-scratch-captures) and [E15](run-logs/spec-s6b-response-codec-read-family-table.md#e15-affected-review-complete-and-receipt-reconciliation) |

## Auto Run Result

- One static, strongly typed dispatch table for every committed read family. The existing codec owns envelope and generated-shape checks, canonical defaults, physical identity and refusal order.
- Four product paths contain the runtime table and semantic C#/TypeScript proof. Five records contain publication continuity, scoped delivery and original evidence references.
- Seven proof findings were repaired and independently re-reviewed. Final scope and simplification passed with nine owned paths and both maintainability canaries. [E16](run-logs/spec-s6b-response-codec-read-family-table.md#e16-final-scope-authoritative-native-round-and-close)
- Final native 8102/0/0 in 732.00 s. AC1 passed at threshold 14. AC4 was 9695.80 ns per round trip against 11701.45. Browser qualification is deferred and remote/release qualification remains unverified. [E16](run-logs/spec-s6b-response-codec-read-family-table.md#e16-final-scope-authoritative-native-round-and-close)
