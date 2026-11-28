---
title: 'S6 prerequisite: exact compiled compliant-surface source admission'
type: 'bugfix'
created: '2026-11-28'
status: 'done'
review_loop_iteration: 0
followup_review_recommended: false
baseline_revision: '0f571f61566e9acac444cd53d9a14b447d009fcc'
integration_revision: 'e4a198276a4e14633a9d841d720c05d2400ad9a9'
context:
  - '{project-root}/_bmad/custom/project-engineering-contract.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
  - '{project-root}/docs/testing-guidance.md'
warnings: [oversized]
deferred: []
---

<intent-contract>

## Intent

**Problem.** Compiled scene admission can accept a committed surface-deflection presentation binding whose exact source frame has no compliant surface. The presentation evaluator then discovers the missing source when reading a committed observation.

**Approach.** Close EFE2 at existing compiled physical-observation admission. Require the admitted surface row on the exact frame the generic committed query reads, and prove that invalid scenes are refused atomically through current native and wire boundaries.

## Boundaries & Constraints

**Always.** Keep the typed one-surface-per-static-frame contract. Registered Trampoline construction, committed deflection and authored lifecycle still use the current compiler, ABI, evaluator and mappings. Current decode uses typed `WireFaultReason.OutOfRange`.

**Never.** No new selector, schema, ABI, generic scanner, alternate admission path, package identity in engine code, change to numeric expectations, oscillator work or S6 Query change. Keep later qualification at its named gates.

## I/O & Edge-Case Matrix

| ID | Input / state | Expected behavior | Error handling |
| --- | --- | --- | --- |
| M1 | Registered construction with a deflection binding and an admitted surface on its exact frame | Compile and decode command/response with the matching typed frame, then retain normal committed bed sag | Accept |
| M2 | The same valid binding and owner with no surface at that frame and no surface elsewhere | Refuse at compiled construction and command/response decode | Compiled `ArgumentException`, wire `OutOfRange` |
| M3 | The same binding and owner with a valid surface only on a different frame | Refuse despite the valid other surface | Same typed refusal |

</intent-contract>

## Code Map

**Resumption.** Original historical baseline is `0f571f61566e9acac444cd53d9a14b447d009fcc`. Current published integration parent is `e4a198276a4e14633a9d841d720c05d2400ad9a9` with **8054/0/0**. The ten parked paths are preserved before reconciliation. E19's ACK/schedule defects were repaired by the published prerequisite. The retained owner reconciles the Surface behavior to the current route. [E21](run-logs/spec-s6-compiled-surface-admission.md#e21-published-ack-and-preserved-surface)

- Engine product scope is `engine/gpu/WorkshopCompiledScene.cs` and `engine/gpu/WorkshopMessages.cs`. Reuse exact typed static-frame correspondence in `InvalidMechanicalObservationBinding` and scene-aware committed ownership in `ValidatePresentationOwners`. No change to the admitted surface law, ABI, encoder schema, animation evaluator or clock.
- Native proof scope is `CuriousContraptions.tests/CompiledSceneBoundaryTests.cs`, `WorkshopObservationTests.cs` and `WorkshopSimulationTests.cs`. Keep the compiled, wire, reordered-read, stroke and unchanged-presentation/device controls. Reconcile the former WorkshopActivationAnimationTests cases to the existing NativeClient transport fixture and WorkshopObservationTests owner controls, with no fixture rewrite.
- Delivery scope is this contract, its [run log](run-logs/spec-s6-compiled-surface-admission.md), and `TODO.md`. Retain the published ACK receipts and preceding EFE2 proof history. Affected intent is [CAT-065](../../docs/planning/requirements.md#current-cat-065), [current integration](../../docs/planning/invest/current-consumers.md#cat-065-i) and [REQ-12/14](../../docs/delivery-workflow.md#standing-requirements).

### Capability probe

- Engine tier. The affected static uniqueness, compiler/ABI frame propagation and exact query are covered by `TrampolineTests.TheCompiledDeclarationRefusesInvalidSurfaces`, `TheCompiledSceneWireCarriesTheCompliantSurface` and `TheCommittedDeflectionFollowsTheLoadAndTheBedVisualSagsByIt`. The compiled source correspondence remains narrower and this slice delivers it.
- Present on the published parent: `CorePresentationServices.ValidateInstalledRead` → `ValidateSceneRead` → `WorkshopMessages.ValidatePresentationOwners` serves ordered Read and ACK using the actual installed or captured `ReadOwner`. E19's lease ordering, projection and installation ownership are covered by published ACK M1–M3, including `ConstructionAcknowledgementRequiresItsMatchingScheduleCommit`, `MalformedAcknowledgementRetainsOnlyItsOwnLease` and `ReadAndNonInstallingAcknowledgementShareScheduleProgress`. `ICompiledScene` needs no new validation method and `BrowserWorkshopClient` needs no additional decode or commit path.
- Present: codec's scene-bearing path calls the same committed owner validation. For installed compact delivery a supplied scene is checked as a claim against the installed declaration, with no authority to install it. Preserve `AcknowledgementEmbeddedSceneMustMatchItsExactDeclarations` and the foreign-scene refusal contract exactly as published. The no-capture default-read rule already rejects uninstalled nonempty surface observations.
- Narrower: `ValidatePresentationOwners` omits committed compliant surfaces. Physics projects a complete unique frame set, sorted by `GpuBodyId`; admitted declaration rows use `CompliantSurfaceId` ordering. Preserve exact count and matching frame, the inclusive declared stroke and unloaded physical admission zero. An installed tick-zero response owns those rows. Root confirmed the published exact-claim carriage contract in E23. No additional solver, ABI, wire or presentation capability is needed.

## Tasks & Acceptance

**Execution**

- [x] Reconcile the two exact engine validator changes and the three native proof files from the parked patch against the published ACK parent. Keep the captured ordered owner and Schedule Commit implementation on all overlap.
- [x] Preserve the compiled exact/absent/same-root different-frame controls and unchanged router commit. Preserve semantic scene-bearing response checks, rejected offered-time samples, declaration ordering, frame-specific inclusive stroke, and current default read behavior.
- [x] Add only directly affected compact installed/held controls using current native delivery seams. Prove invalid Read before publication and invalid ACK before receipt/lease mutation, and verify a valid held result still completes its own lease after a different surface scene is installed.
- [x] Prove domain encoder refusal, canonical unloaded zero, and initial simulation rejection alongside the valid Construct control. [E28](run-logs/spec-s6-compiled-surface-admission.md#e28-encoder-canonical-zero-and-construct-admission-proof)
- [x] Verify, independently review and final-scope the reconciled candidate. The approver checks the matching commit and normal hook receipts. Root owns publication.

**Acceptance criteria**

- AC1. Given an installed constructed scene with a committed read, when a current Construct command carries either invalid binding from M2/M3, then the real native router reports the typed refusal, preserves the installed scene and decoded committed state, and the usual next read/lifecycle operation still works.
- AC2. Given an ordinarily registered Trampoline, when a real load compresses it, then the existing committed-deflection and visible sag control still passes with its current semantic and numerical criteria.

- AC3. Given an admitted scene containing compliant surfaces, when a current response is encoded and decoded, then the read contains a unique observation for every exact declared frame regardless of surface-ID order, including unloaded rows at installed tick zero. An omitted or substituted frame gives `OutOfRange` at scene-bearing decode.
- AC4. Given active declared presentation, when either invalid read is offered at a newer publication, then `Accept` refuses before publishing samples or consuming the publication, and the valid read at the same publication is accepted. A surplus observation with the genuine bound frame still present must also refuse.
- AC5. Given a scene-less response with no installed epoch or capture, when a positive frame deflection observation is added, then the existing empty-read contract refuses it, while the normal empty response round-trips.

- AC6. Given an exact declared frame, when an advanced observation reports the declared maximum stroke it is accepted; a larger deflection and a positive fresh admission deflection refuse before publishing the response or a presentation update. Unloaded admission is exactly zero by contract.
- AC7. Given a current compact Read or ACK and an admitted installed or captured scene, when surface observations omit a declared frame or substitute a different frame, then existing installed ownership refuses before ordered read, receipt or lease completion. The exact owner admits the current Read and a valid held ACK still completes its own lease after a newer surface topology installs. Retain the published embedded-scene claim check and Schedule Commit ownership.
- AC8. Given a scene admitted by the production simulation, when an otherwise valid advanced device read replaces the declared frame, then the simulation returns `Faulted/InvalidRead` and preserves the previous commit. The exact-frame control advances.

## Spec Change Log

- Published ACK prerequisite resolves E19 and supplies the existing shared consumer path. Keep exact compiled frame and committed surface admission, covered wire and native semantics, and root publication. Adopt the published client and compact carriage rules. [E21](run-logs/spec-s6-compiled-surface-admission.md#e21-published-ack-and-preserved-surface)

- Owner-authorized direct closure after E7, with original intent preserved. KEEP exact compiled admission and its three cases, single validation paths, the existing affine mapping criteria and root publication. [E8](run-logs/spec-s6-compiled-surface-admission.md#e8-owner-ruling-and-bounded-replan)

## Review Triage Log

### 2026-11-28 — First engine-tier review

- Verdicts: 4 findings — high 1, medium 0, low 1, false 2, maybe-false 0. [E7](run-logs/spec-s6-compiled-surface-admission.md#e7-first-review-and-scope-decision)
- [false] [reject] An incorrect first-row-only scan escapes the new single-surface case — the matching two-bed construction and Run use both compiled tracks on different exact frames.
- [low] [patch] The E6 deferral count is 15 C# methods — correct the record with the retained owner. Filter and executed evidence remain valid.
- [high] [patch] An otherwise valid compiled scene can arrive with a malformed committed surface read — D4/D7 and E3/E4; root authorized a bounded repair in the current slice; see E8.
- [false] [reject] Existing tight bed-sag comparisons are incidental simulation precision — the assertion is the declared affine presentation output evaluated from the committed input and isolates a mapped-property interface contract.

### 2026-11-28 — Affected repair review

- Verdicts: 8 findings — high 4, medium 4, low 0, false 0, maybe-false 0. [E12](run-logs/spec-s6-compiled-surface-admission.md#e12-affected-review-and-final-closure)
- [medium] [patch] The refusal test samples only the old time, so it can miss a leaked future frame.
- [medium] [patch] The first positive deflection can round back to the rest sample. Observe the actual later mapped visual change within the existing finite window.
- [high] [patch] Matching-frame deflection past the declared stroke can move the bound visual below its back. Enforce the existing bound on the resolved declared row.
- [high] [patch] Applicable scene-less client reads can publish a malformed frame population. Validate against the installed scene before observable commits.
- [medium] [patch] Two valid observations never probe the lower half of a three-row lookup. Cover three distinct frames in different declaration order.
- [medium] [patch] The production simulation's advanced read refusal needs a discriminating current candidate/control at its device boundary.
- [high] [patch] Deflection above stroke reaches scene-bearing decode and presentation admission. Same root cause as the prior maximum-stroke finding.
- [high] [patch] Positive admission deflection alters the authored unloaded state. Require zero for physical admission.

### 2026-11-28 — Remaining closure re-review

- Verdicts: 10 findings — high 8, medium 2, low 0, false 0, maybe-false 0. [E16](run-logs/spec-s6-compiled-surface-admission.md#e16-ordinary-channel-and-proof-repairs)
- [high] [patch] Forward-Only: ordinary delivery can choose payload-scene validation over installed ownership. Refuse scene carriage on both compact routes.
- [high] [patch] Engineering: a self-consistent carried scene can bypass the installed frame check before cursor and observation publication. Same route defect.
- [high] [patch] Engineering: whole-read equality compares raw committed motion bytes. Assert decoded fields.
- [medium] [patch] Engineering: a single authored stroke cannot distinguish frame-specific limits. Use different strokes.
- [high] [patch] Blind Hunter: an ordinary read or ACK can choose a carried scene and publish foreign rows. Same route defect.
- [medium] [patch] Verification Gap: a scene-wide largest stroke passes one-stroke tests. Same varied-stroke proof gap.
- [high] [patch] Verification Gap: a carried scene can replace committed observation identity. Same route defect.
- [high] [patch] Verification Gap: whole-read equality traverses motion bytes. Same decoded-proof repair.
- [high] [patch] Edge Case Hunter: a valid alternate attached scene bypasses exact installed frame admission. Same route defect.
- [high] [patch] Edge Case Hunter: malformed owner-check ACK currently completes the lease. Only validated delivery, including valid stale ACK, can complete it.

### 2026-11-28 — Compact delivery re-review

- Verdicts: 6 findings — high 5, medium 1, low 0, false 0, maybe-false 0. [E19](run-logs/spec-s6-compiled-surface-admission.md#e19-acknowledgement-scope-blocker)
- [high] [scope decision] Blind Hunter: a malformed old acknowledgement skips validation after Reset and releases its lease.
- [medium] [scope decision] Verification Gap: no late history-admission rejection control discriminates receipt-before-preparation.
- [high] [scope decision] Verification Gap: identical-read shortcut bypasses installed schedule checks for an applicable ACK with the wrong projection.
- [high] [scope decision] Forward-Only: a compact Applied Construct ACK can install its proposed scene without Schedule Commit.
- [high] [scope decision] Engineering: invalid projection with unchanged content can publish a receipt and complete its lease.
- [high] [scope decision] Edge Case Hunter: stale ACK owner validation can be skipped before receipt and completion.

### 2026-11-29 — Reconciled affected review

- Verdicts: 3 findings — high 0, medium 3, low 0, false 0, maybe-false 0. [E27](run-logs/spec-s6-compiled-surface-admission.md#e27-reconciled-review-and-proof-patch).
- [medium] [patch] Exercise malformed surface rows before initial simulation commit as well as Advance.
- [medium] [patch] Check the scene-bearing encoder refuses the malformed domain observation before transport.
- [medium] [patch] Prove canonical zero at admission also refuses negative zero.

### 2026-11-29 — Proof repair re-review

- Verdicts: 1 finding — high 0, medium 0, low 0, false 1, maybe-false 0. [E30](run-logs/spec-s6-compiled-surface-admission.md#e30-affected-review-pass).
- [false] [reject] A Construct-specific zero comparison can weaken admission without a failing test. Construct calls the tested shared predicate and its positive-deflection control proves that call is active.

## Design Notes

1. **Behavior.** Enforce source admission for CAT-065's committed presentation binding and preserve physical behavior and canonical typed refusals. REQ-12 and REQ-14 apply.
2. **Reusable law.** The source is committed f32 deflection in metres on a unique registered static frame. `PhysicsDeclarations.ValidateCompliantSurfaces` supplies that validity; no physical law changes.
3. **Declaration.** The typed frame is the compiled track owner. The compiler attaches authored surfaces to the instance body, and the admitted row uses that same body ID.
4. **Path.** Compilation and command/response decode use `WorkshopCompiledScene`; `PhysicsGpuAbi.ReadCompliantSurfaceDeflection` carries the admitted frame to `QuerySurfaceDeflection`. The existing presentation track owns the mapping and target.
5. **Ownership.** Physics owns deflection and the committed read. Compiled admission fails before native router installation; retain existing Run/Reset/save/load paths and authored state.
6. **Generality.** Use a valid different static frame carried by the same root in the negative control, so both an any-surface check and a broad ownership predicate fail the test. Test an empty surface set independently and keep real registered construction and load controls.
7. **Deletion.** Close the previously admitted invalid state in the sole admission path. No current format, field, symbol or caller is superseded.
8. **Limits.** No missing solver, wire or shared mapping capability is needed. Oscillator occurrence ownership starts from the published result of this slice. Browser/release and remote qualification retain their current owners.

**Engineering rules.** E1/D1–D5 and D7 cover element-free exact source resolution, E2 preserves f32 and typed IDs, E3–E4 cover current codec, authoritative committed state and atomic install, and E5 retains one admission path. E6 reuses the observed sag control with the current visual asset. E7–E9 apply native proof, scoped delivery and both maintainability canaries. D6’s force law and cadence stay with the existing implementation.

**Read ownership extension.** Declarations and reads already have stable but different orderings. Validate equal installed population and exact typed membership through the one owner validator, using the existing sorted and unique read representation; retain the per-row physical value rules, no new selector, persistent index or schema. Exact frame/refusal/publication and semantic property outputs establish the boundary.

**Remaining direct closure.** The shared validator admits an exact frame only within its declared stroke and complete population. Admission carries the declared unloaded state. For ordinary responses, the published Core owner validation uses the installed or capture-time scene before observable or ordered changes. Production and test ownership remain unchanged elsewhere.

**Ordinary delivery.** The published Core path validates optional attached scenes as exact claims of installed or captured declarations. Schedule Commit owns topology installation. ACKs complete their own leases after admission, including valid stale results. [E23](run-logs/spec-s6-compiled-surface-admission.md#e23-carriage-ruling-and-bounded-replan)

## Implementation Notes

Retained implementation owner `ctx_f4e3b6d6ee00` / `task_ef03c45759ce`. Checked the capability probe before edits, implemented exact typed frame admission, and inspected the full owned diff for duplicate rules and unrelated changes. [E4](run-logs/spec-s6-compiled-surface-admission.md#e4-implementation-and-affected-verification)

The same owner resumed in repair dispatch `ctx_9efe0689db03` / `task_fb63b70b518c`, added exact committed frame validation in the shared owner check and inspected the six-path owned diff against the original baseline. [E10](run-logs/spec-s6-compiled-surface-admission.md#e10-committed-read-ownership-repair-and-affected-checks)

The retained owner resumed as `ctx_acdd2abedb73` / `task_2307a4a1106f`, completed the shared read closure and inspected the ten-path owned diff. The typed scene contract resolves the cross-assembly call to the existing Core rule. [E14](run-logs/spec-s6-compiled-surface-admission.md#e14-remaining-read-closure-repair-and-affected-checks)

The retained owner resumed as `ctx_b6092d119730` / `task_5198df898daa`, enforced compact delivery and ACK lease ordering, and inspected the owned diff against the original baseline. [E17](run-logs/spec-s6-compiled-surface-admission.md#e17-compact-delivery-ack-leases-and-frame-specific-proof)

The owner resumed as `ctx_ac7f0e9b5a04` / `task_0923b657f893` on the published integration parent, reconciled only the two private validators and directly affected proof, and inspected the full eight-path owned diff. [E25](run-logs/spec-s6-compiled-surface-admission.md#e25-reconciled-surface-implementation-and-native-checks)

The retained owner resumed as `ctx_528d20607218` / `task_8efdb1df9562` for the E27 proof patch and inspected the owned diff. The two test files add encoding and signed-zero proof plus malformed device admission controls. [E28](run-logs/spec-s6-compiled-surface-admission.md#e28-encoder-canonical-zero-and-construct-admission-proof)

## Verification

### Acceptance-to-test table

| Row | Named proof | Control and boundary | Run |
| --- | --- | --- | --- |
| M1 | `CompiledSceneBoundaryTests.SurfaceDeflectionBindingsRequireTheExactFrameAtCompiledAndWireBoundaries` | Real construction and unmodified command/response with the exact frame; M2/M3 vary the source only | [Affected 548/0/0](run-logs/spec-s6-compiled-surface-admission.md#e28-encoder-canonical-zero-and-construct-admission-proof) |
| M2 | Same theory, absent source | Zero declaration and observation rows. The response with the same data and no binding is admitted | [Affected 548/0/0](run-logs/spec-s6-compiled-surface-admission.md#e28-encoder-canonical-zero-and-construct-admission-proof) |
| M3 | Same theory, different frame | A same-root sibling owns both surface and observation. The response with the same data and no binding is admitted | [Affected 548/0/0](run-logs/spec-s6-compiled-surface-admission.md#e28-encoder-canonical-zero-and-construct-admission-proof) |
| AC1 | Same theory through native router | Distinct candidate construction revision, typed refusal, preserved authoritative committed state and subsequent native read | [Affected 548/0/0](run-logs/spec-s6-compiled-surface-admission.md#e28-encoder-canonical-zero-and-construct-admission-proof) |
| AC2 | `TrampolineTests.TheCommittedDeflectionFollowsTheLoadAndTheBedVisualSagsByIt` | The existing unloaded/loaded observations and authored lifecycle controls | [Affected 548/0/0](run-logs/spec-s6-compiled-surface-admission.md#e28-encoder-canonical-zero-and-construct-admission-proof) |
| AC3 | `CompiledSceneBoundaryTests.CommittedSurfaceReadsRequireExactDeclaredFramesAtResponseBoundary` | Three admitted frames in reverse and scrambled declaration order at installed tick zero. Remove or replace a row with a static frame without a surface | [Affected 548/0/0](run-logs/spec-s6-compiled-surface-admission.md#e28-encoder-canonical-zero-and-construct-admission-proof) |
| AC4 | `CompiledSceneBoundaryTests.MalformedCommittedSurfaceReadsLeaveInstalledPresentationUnchanged` | Wait for visible lowering in a later native read, compare the offered time after rejection, then retry the same publication with valid rows | [Affected 548/0/0](run-logs/spec-s6-compiled-surface-admission.md#e28-encoder-canonical-zero-and-construct-admission-proof) |
| AC5 | `CompiledSceneBoundaryTests.UninstalledResponseRefusesCompliantSurfaceObservations` | Valid empty native response; insert only a current-schema committed surface read row and check typed decode refusal | [Affected 548/0/0](run-logs/spec-s6-compiled-surface-admission.md#e28-encoder-canonical-zero-and-construct-admission-proof) |
| AC6 | `CompiledSceneBoundaryTests.CommittedSurfaceDeflectionMustRespectStrokeAndAdmissionState` | Positive zero and exact stroke round-trip. Domain encode, typed decode and evaluator refuse negative zero and positive fresh admission. The wide limit refuses on the narrower frame | [Affected 548/0/0](run-logs/spec-s6-compiled-surface-admission.md#e28-encoder-canonical-zero-and-construct-admission-proof) |
| AC7 | `WorkshopObservationTests.SurfaceReadUsesInstalledSceneBeforePublication`, `MalformedSurfaceAcknowledgementIsRefusedAtOrderedArrival`, `HeldSurfaceAcknowledgementUsesItsCapturedScene` and published `AcknowledgementEmbeddedSceneMustMatchItsExactDeclarations` | Missing and foreign frame at ordered Read and real ACK arrival. Genuine bytes restored before take. Captured versus replacement frames differ, with valid held and exact-scene claim controls | [Affected 548/0/0](run-logs/spec-s6-compiled-surface-admission.md#e28-encoder-canonical-zero-and-construct-admission-proof) |
| AC8 | `WorkshopSimulationTests.AConstructCandidateMustAdmitItsExactUnloadedSurface` and `AnAdvancedReadWithAForeignSurfaceFrameCannotCommit` | Construct rejects a wrong static frame and positive admission deflection while preserving the incumbent and committed read. Exact unloaded Construct and exact-frame Advance commit | [Affected 548/0/0](run-logs/spec-s6-compiled-surface-admission.md#e28-encoder-canonical-zero-and-construct-admission-proof) |

For the first candidate, the implementation owner executed the five matching Debug captures, E9 (both canaries, zero metric or coupling violations) and the affected run. Proof depends on the matching sources, compiler, configuration, generated inputs, dependencies and environment. [E4](run-logs/spec-s6-compiled-surface-admission.md#e4-implementation-and-affected-verification)

The same owner ran the first candidate's full Debug solution against those captures with .NET 10.0.403, Node 26.12.1 and the generated browser deferral. All 7,774 tests passed across five projects, with zero failures and zero skips. [E5](run-logs/spec-s6-compiled-surface-admission.md#e5-full-local-round-and-handoff)

For the repair candidate, the retained owner recaptured Debug playtest, solution and web compiler proof, reused the two original standalone logs, then passed E9 and the named affected run. The coordinator owns the final full native round after independent affected review. Reuse requires matching sources, generated inputs, dependencies, configuration, compiler and environment. [E10](run-logs/spec-s6-compiled-surface-admission.md#e10-committed-read-ownership-repair-and-affected-checks)

The E14 candidate passed matching Debug playtest, solution and web captures with the two original standalone captures, E9, and the named affected suite. Reuse requires matching source, configuration, dependency, generated and toolchain inputs. The coordinator owns the final full round after independent affected review. [E14](run-logs/spec-s6-compiled-surface-admission.md#e14-remaining-read-closure-repair-and-affected-checks)

The compact-delivery candidate has three matching Debug captures, both original standalone captures, E9, and 659 named native affected passes. Reuse requires matching source, configuration, dependency, generated and toolchain inputs. This is retained historical proof from the original parent and does not replace current captures or the final changed-candidate native round. [E17](run-logs/spec-s6-compiled-surface-admission.md#e17-compact-delivery-ack-leases-and-frame-specific-proof)

The reconciled parent has three matching Debug captures, the two original standalone captures, and passing E9 and 877 named native tests. Reuse requires matching source, configuration, generated, dependency and toolchain inputs. The coordinator owns the final full native round after independent affected review. [E25](run-logs/spec-s6-compiled-surface-admission.md#e25-reconciled-surface-implementation-and-native-checks)

The E27 proof patch has fresh matching playtest and solution captures, reused matching web and standalone captures, passing E9 and the named affected run. Proof depends on matching source, compiler, configuration, generated inputs and dependencies. [E28](run-logs/spec-s6-compiled-surface-admission.md#e28-encoder-canonical-zero-and-construct-admission-proof)

Use semantic typed identities and refusals. Existing quantity-specific gameplay observations apply without new numerical bounds or extra precision probing. Use [local verification](../../docs/delivery-workflow.md#local-test-authority) and the [testing guidance](../../docs/testing-guidance.md#float-comparison-and-effort-rules).

## Auto Run Result

Planning Scoped Pass on the published baseline, no unresolved decisions. [E3](run-logs/spec-s6-compiled-surface-admission.md#e3-independent-planning)

Root authorized the direct-closure repair, and independent replanning passed. [E9](run-logs/spec-s6-compiled-surface-admission.md#e9-bounded-planning-scoped-pass)

The first repair passed 280 affected tests. The remaining read-closure plan passed independent checking. [E10](run-logs/spec-s6-compiled-surface-admission.md#e10-committed-read-ownership-repair-and-affected-checks) [E13](run-logs/spec-s6-compiled-surface-admission.md#e13-remaining-closure-planning-scoped-pass)

The E14 repair passed 656 affected tests and E9. [E14](run-logs/spec-s6-compiled-surface-admission.md#e14-remaining-read-closure-repair-and-affected-checks)

The compact-delivery repair passed 659 affected tests and E9. Independent affected review is next. [E17](run-logs/spec-s6-compiled-surface-admission.md#e17-compact-delivery-ack-leases-and-frame-specific-proof)

The compact channel, lease and per-frame proof repairs passed 659 affected checks. Independent review found additional ACK schedule and topology ownership rules requiring root's scope decision. [E19](run-logs/spec-s6-compiled-surface-admission.md#e19-acknowledgement-scope-blocker)

Root ratified a separate serial ACK/schedule prerequisite. The surface candidate is parked with its retained implementer and current affected evidence. Resume from published main after root confirms the prerequisite publication. [E20](run-logs/spec-s6-compiled-surface-admission.md#e20-parked-surface-and-ack-planning-input)

The serial ACK prerequisite is published. Root resolved the compact-carriage overlap. The bounded integration plan passed independent review. The retained owner is reconciling against the published ACK parent. [E24](run-logs/spec-s6-compiled-surface-admission.md#e24-planning-scoped-pass-and-integration) [E23](run-logs/spec-s6-compiled-surface-admission.md#e23-carriage-ruling-and-bounded-replan) [E21](run-logs/spec-s6-compiled-surface-admission.md#e21-published-ack-and-preserved-surface)

The Surface reconciliation on the published ACK parent passed 877 affected native tests and E9. Independent affected review is next. [E25](run-logs/spec-s6-compiled-surface-admission.md#e25-reconciled-surface-implementation-and-native-checks)

The test-only E27 proof patch passed 548 named affected tests and E9. Independent affected re-review is next. [E28](run-logs/spec-s6-compiled-surface-admission.md#e28-encoder-canonical-zero-and-construct-admission-proof)

**Final candidate.** Exact compiled frame admission and shared committed ownership are complete. Final scope passed on eight paths, matching native verification passed **8077/0/0**, and both E9 canaries reported zero violations. Original legacy client edits were superseded by published ACK without a new route. The approver verifies the exact clean committed SHA and its normal hook receipts. Browser, remote build, Pages artifact, deployment and release qualification retain their current gates. [E31](run-logs/spec-s6-compiled-surface-admission.md#e31-final-scope-authoritative-native-round-and-close)
