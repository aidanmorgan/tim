---
title: 'S6 ACK and schedule ownership'
type: 'bugfix'
created: '2026-11-28'
status: 'done'
baseline_revision: '0f571f61566e9acac444cd53d9a14b447d009fcc'
review_loop_iteration: 2
followup_review_recommended: false
context: [docs/engine-contracts.md, docs/testing-guidance.md, _bmad/custom/element-free-engine-design.md, _bmad/custom/element-free-engine-review.md]
deferred:
  - summary: >-
      Qualify the inherited command-age and worker reliable-stall boundary.
    evidence: >-
      Browser watchdog flags aged pending commands and retained ACKs. Simulation has a separate read
      receipt ledger and no command-age signal. Scope and owner are recorded in run-log E18.
    location: >-
      CuriousContraptions.web/wwwroot/workshop-client.ts, CuriousContraptions.Simulation/Program.cs
    severity: medium
---

<intent-contract>

## Intent

**Problem:** The browser ACK consumer can complete a malformed command's reliable lease, omit ownership admission on identical read content, and install proposed topology before its matching Schedule Commit. These defects affect valid held replies as well as current delivery.

**Approach:** Resolve the admitted read owner, prepare all applicable admission without observable mutation, publish the admitted result, and complete only its exact lease. Matching Schedule Commit is the topology writer.

## Boundaries & Constraints

**Always:** A held terminal result retains its result and sequence. The reply read can be committed under a different scene/schedule from the one at dispatch. Validate it against its own admitted owner. Preserve the current cursor, authored construction and presentation history on rejected input. Normal scheduling and the existing reliable capacity semantics remain authoritative.

**Never:** Unbounded ownership history, a parallel installation path, wire format changes without an established prerequisite, or surface, oscillator or Query behavior changes. Native verification only at this gate.

## I/O & Edge-Case Matrix

| Scenario | Input / State | Expected Output / Behavior | Error Handling |
|----------|--------------|---------------------------|----------------|
| M1 exact lease | Two leases with one malformed or foreign ACK and one valid ACK | Valid sequence completes only its own lease and reports its own result | Malformed sequence retains its charge and publishes no receipt |
| M2 topology | Applied Construct ACK before matching Commit, with normal schedule-first control | Schedule Commit installs exact topology and a subsequent valid ACK completes | Early ACK is refused before state, receipt or lease completion |
| M3 unchanged content | Same committed physical read with matching versus foreign projection | Exact owner admits the valid ACK; semantic presentation continuity is preserved | Foreign projection is refused even if physical read is identical |
| M4 late admission | Exact lease and admitted schedule with an otherwise invalid late history preparation | The valid control updates admitted read and receipt | Refusal preserves cursor/history and own lease with no receipt |
| M5 held reply | Old reply held across Reset and a different Construct, plus rejection of a command issued on an older topology | A valid old terminal result completes its own lease and cannot overwrite the newer read; a response may carry the worker's then-current committed read | Foreign retired projections and malformed held reads are refused |

</intent-contract>

## Code Map

- Checkout `/Users/aidan/orca/workspaces/tim/slice-s6-ack-admission` started clean at published `0f571f61566e9acac444cd53d9a14b447d009fcc`. Engine tier applies. The original capability probe covers the worker, ABI, wire and presentation boundaries. [E2 capability probe](run-logs/spec-s6-ack-schedule-ownership.md#e2-capability-probe-and-planned-scope)
- Browser ordered ingress pins the installed read owner, phase, physical witness and exact reliable identity. Managed take stages cursor and history, records the admitted result and completes only its exact seat. The sole matching Schedule Commit owns installed scene, construction, schedule and declaration-dependent state.
- Simulation's command executor and router own original terminal formation and reserve its FIFO egress before dispatch release. The shared run tick, schedule coordinator and physical publisher preserve the earlier Read and current Prepared, Applied, Presented and Abort obligations. Browser and Animation validate the installed typed scene and retain their independent witnessed progress.
- E116 repairs use the existing Commit-owned compiled scene and construction in the Browser UI and declared presentation partials. `WorkshopMessages.cs` and `WorkshopWireFlatBuffers.cs` share the typed response header guard. `WorkshopWireTests.cs` isolates undefined kind with zero sequence and publication, and checks public motion and timer refusals. [E116 final scope findings](run-logs/spec-s6-ack-schedule-ownership.md#e116-final-diff-scope-fail-and-bounded-simplification)

| Directory | Owned candidate paths |
| --- | --- |
| `CuriousContraptions.Abstractions` | `ClientPresentationServices.cs`, `ClockServices.cs`, `CommandServices.cs`, `CompiledRuntimeContracts.cs`, `PresentationServices.cs`, `RuntimeCodecs.cs`, `RuntimeServices.cs`, `ScheduleValues.cs`, `SchedulingServices.cs`, `WorkerServices.cs`, `WorkshopMessageValues.cs` |
| `CuriousContraptions.Animation.Worker` | `Program.cs` |
| `CuriousContraptions.Animation.Worker/wwwroot` | `worker.ts` |
| `CuriousContraptions.Core` | `CoreClockServices.cs`, `CoreCommandCodec.cs`, `CorePresentationServices.cs`, `CoreSchedulingServices.cs`, `CoreServices.cs`, `RuntimeSources.props`, `WorkshopScheduleInstallation.cs`, `WorkshopScheduleInstallation.cs.uid` |
| `CuriousContraptions.Simulation` | `CuriousContraptions.Simulation.csproj`, `Program.Schedule.cs`, `Program.cs` |
| `CuriousContraptions.Simulation/wwwroot` | `worker.ts` |
| `CuriousContraptions.tests` | `BasketballResourceTests.cs`, `ComposableAnimationMappingTests.cs`, `EventRingConsumerTests.cs`, `EventRingProducerTests.cs`, `MechanicalLinkPresentationTests.cs`, `MechanicalLinkSchedulingTests.cs`, `RopeTests.cs`, `RunControlTableTests.cs`, `WireConformanceTests.cs`, `WireSchemaTextTests.cs`, `WorkerHostStartupTests.cs`, `WorkshopActivationAnimationTests.cs`, `WorkshopIntegrationClient.cs`, `WorkshopIntegrationHarness.cs`, `WorkshopIntegrationHarnessTests.cs`, `WorkshopObservationTests.cs`, `WorkshopSimulationTests.cs`, `WorkshopWireTests.cs` |
| `CuriousContraptions.web/wwwroot` | `event-ring-cursor.ts`, `workshop-client.ts` |
| `Checkout root` | `TODO.md` |
| `_bmad-output/implementation-artifacts` | `deferred-work.md`, `spec-s6-ack-schedule-ownership.md` |
| `_bmad-output/implementation-artifacts/run-logs` | `spec-s6-ack-schedule-ownership.md` |
| `docs` | `engine-contracts.md`, `shared-clock-cadence.md` |
| `engine` | `MachineWorld.Gpu.cs` |
| `engine/gpu` | `BrowserWorkshopClient.DeclaredPresentation.cs`, `BrowserWorkshopClient.Schedule.cs`, `BrowserWorkshopClient.Ui.cs`, `BrowserWorkshopClient.cs`, `IWorkshopClient.cs`, `WorkshopClientCursor.cs`, `WorkshopCommandExecutor.cs`, `WorkshopCommandRouter.cs`, `WorkshopCompiledScene.cs`, `WorkshopDeclaredPresentation.cs`, `WorkshopMessages.cs`, `WorkshopObservation.cs`, `WorkshopPoseHistory.cs`, `WorkshopSchedule.cs`, `WorkshopSimulation.cs`, `WorkshopTickLoop.cs`, `WorkshopWireFlatBuffers.Compiled.cs`, `WorkshopWireFlatBuffers.Observation.cs`, `WorkshopWireFlatBuffers.cs` |
| `schemas` | `workshop_wire.fbs` |
| `tools/runtime` | `event-ring.test.ts`, `event-worker-harness.ts`, `pose-client-harness.ts`, `pose-ring.test.ts`, `worker-contracts.ts`, `workshop-animation-clock.test.ts`, `workshop-animation-output.test.ts`, `workshop-client-lifecycle.test.ts`, `workshop-observation.test.ts` |

- Root scope authorizes the serial prerequisite only. E66 admits one autonomous endpoint discriminator in the current response kind byte. Surface admission, oscillator, Query, catalogue and campaign work retain their existing owner and stage. [E66 wire capability](run-logs/spec-s6-ack-schedule-ownership.md#e66-autonomous-endpoint-capability-and-ordered-fault-recheck)
- Retained fresh implementation owner began at Orca `ctx_97e69728d386`. The latest retained continuation owns only the current bounded repair. Applicable engineering rules are E1–E9, D1–D7, and project's canonical capture, finite wait and semantic test guidance. The full historical change and evidence map is retained in [E117 retained history and acceptance evidence](run-logs/spec-s6-ack-schedule-ownership.md#e117-retained-native-history-and-proof).

## Tasks & Acceptance

**Execution:**
- BrowserWorkshopClient, its schedule partial and WorkshopObservation — stage exact ACK admission and move every topology/active-scene writer to matching Schedule Commit.
- Simulation Schedule Prepare and browser transport — preserve ordered matching Commit and ACK, with exact command identity and bounded per-lease read owner.
- Existing native and emitted runtime tests — exercise typed results, client/renderer-facing state, exact leases and lifecycle at the production boundaries.

**Acceptance Criteria:**
- AC1. Given a matched Schedule Commit and a subsequent valid ACK, when a normal transition runs and reads continue, then current topology and presentation stay coherent and a future unsolicited read fails to install.
- AC2. Given a refused taken ACK and an independent valid command, when the valid ACK arrives and two leases are occupied, then capacity refuses a further command without consuming its sequence, and the valid lease can be reused without clearing the first refusal.
- AC3. Given a pending proposal and an incumbent-scene transition or abort, when Prepare and Commit are processed, then each admits only its matched owner and the browser preserves ordinary Reset, Run, completion and disposal.

## Spec Change Log

- Pass two reopens the Step-lifecycle answer only. Preserve the admitted ACK owner, one egress order, sole Commit writer, and passing current refusal controls. The real last Step completes at the already defined Run limit and crosses the exact Step Presented barrier. [E14](run-logs/spec-s6-ack-schedule-ownership.md#e14-engine-tier-pass-two-and-bounded-replan).

- 2026-11-28, E66 — rederived the missing autonomous no-command wire discriminator after the independent capability recheck. The immutable reliable ownership and lifecycle intent is unchanged. [Planning decision](run-logs/spec-s6-ack-schedule-ownership.md#e66-autonomous-endpoint-capability-and-ordered-fault-recheck).

## Review Triage Log

The original disposition by review lens and case is retained in [E117 retained history and acceptance evidence](run-logs/spec-s6-ack-schedule-ownership.md#e117-retained-native-history-and-proof). Current independent fixture review is [E115 review Pass](run-logs/spec-s6-ack-schedule-ownership.md#e115-pass-thirty-one-affected-review-pass). The final scope reviewer required two narrow product simplifications and this record compaction. [E116 final scope findings](run-logs/spec-s6-ack-schedule-ownership.md#e116-final-diff-scope-fail-and-bounded-simplification)

## Design Notes

- Exact ACK identity, installed scene/schedule and cursor applicability are separate. An originally admitted held result completes only its own seat and can be retained as inapplicable to newer display. [E2 capability probe](run-logs/spec-s6-ack-schedule-ownership.md#e2-capability-probe-and-planned-scope)
- Matching Commit alone replaces scene, construction and installed schedule. Prepare freezes candidate identity and recipient obligations. Exact Abort and retirement remove only their unresolved owner. [E66 wire capability](run-logs/spec-s6-ack-schedule-ownership.md#e66-autonomous-endpoint-capability-and-ordered-fault-recheck)
- Current response admission stages typed lease, declaration, physical/ordered capture and history before publishing a receipt. Shared typed domain validation covers unchanged read content and the earlier physical witness. Every retained reference is scoped to the current installation, actual pending declaration or bounded reliable seats. [E115 review Pass](run-logs/spec-s6-ack-schedule-ownership.md#e115-pass-thirty-one-affected-review-pass)
- The final Step owns a command sequence and exact Presented. Autonomous Completed owns zero command and publication IDs at Prepare, followed by one exact next physical Read after Applied and Presented. [E66 wire capability](run-logs/spec-s6-ack-schedule-ownership.md#e66-autonomous-endpoint-capability-and-ordered-fault-recheck)
- The registered reachable Pause traverses the real shared producer and both emitted transport roles. At literal maximum, use finite real-interface proof and no authority-seed path. [E81 authority proof ruling](run-logs/spec-s6-ack-schedule-ownership.md#e81-root-decision-on-finite-maximum-authority-proof)
- Discard before receipt on malformed data. Preserve already assigned capture and valid terminal output across clock reseed and actual retirement. Inherited ACK-age-to-worker stall remains P0-032.

## Implementation Notes

- Retire the old finally-based lease release, ACK-side topology install, same-read ownership bypass, fictitious autonomous command sequence and native presentation/tick alternatives. The one current owner verifies typed information before commits and receipts.
- A received held result pins one finite ordered owner. Actual physical delivery and logical ACK authority are independent. A separate bounded declaration map follows accepted cuts until their exact physical witness and cannot authorize unknown control rows or unsolicited physical changes.
- Current writes are Anvil-validated. Normal hook and authoritative solution checks are part of final qualification. Bounded final scope simplifications and historical detail are linked in [E116 final scope findings](run-logs/spec-s6-ack-schedule-ownership.md#e116-final-diff-scope-fail-and-bounded-simplification) and [E117 retained history and acceptance evidence](run-logs/spec-s6-ack-schedule-ownership.md#e117-retained-native-history-and-proof).

## Verification

| Row | Executed native or shipped-runtime test | Discriminating control and boundary | Run |
| --- | --- | --- | --- |
| M1 | `MalformedAcknowledgementRetainsOnlyItsOwnLease`, `PreparedCommandRejectsEarlyAcknowledgementAndMatchingAbortAllowsLaterInstall`, `InjectedStepAcknowledgementBeforePresentedRetainsItsLease`, `DelayedPreparedAfterCancelCannotSettleTheNextCandidate` | An early ACK retains its seat. Actual Cancel sends Abort and a delayed Prepared cannot settle the next candidate. | [E113 pinned verification](run-logs/spec-s6-ack-schedule-ownership.md#e113-pass-thirty-raw-receipts-and-shared-native-tick-verification) |
| M2 | `ConstructionAcknowledgementRequiresItsMatchingScheduleCommit`, `CommittedCommandAcceptsOnlyItsCoherentAppliedAcknowledgement`, `StepAcknowledgementCannotInventAnotherPhysicalCommit` | A matching Commit owns the seed and exact physical identity. Same-tick ACK cannot restamp it or invent another physical commit. | [E113 pinned verification](run-logs/spec-s6-ack-schedule-ownership.md#e113-pass-thirty-raw-receipts-and-shared-native-tick-verification) |
| M3 | `IdenticalAcknowledgementReadRequiresItsAdmittedSchedule`, `SaveCannotPublishRunningUnderABuildingSchedule`, `TransientWorkerRefusalsRetainTheirResultsWithoutChangingInstalledPlayback`, `ObsoleteCancelCompletesItsOwnLeaseWhileResetPrepares`, `IncompatibleRunningAcknowledgementsKeepTheirLease`, `HeldPauseAcknowledgementCannotClearAFaultThatFollowsItsArrival`, `RelabelledMemoryAfterFaultCannotPublishPaused`, `AppliedSaveMustOwnExactlyItsNextRevision` | Applied Save takes exactly the next dispatch revision. A same-revision Step fault latches through a held pre-fault Pause without advancing publication order. True fault, memory, Cancel and transient outcomes retain their leases and phase rules. | [E113 pinned verification](run-logs/spec-s6-ack-schedule-ownership.md#e113-pass-thirty-raw-receipts-and-shared-native-tick-verification) |
| M4 | `LiveHistoryAdmitsAnExactEarlierAckAndRefusesItsRestamp`, `LateAcknowledgementHistoryRefusalDoesNotPublishOrComplete`, `SameReadAcknowledgementAfterClockChangeKeepsResetPresented` | Real late history refuses the restamped earlier physical endpoint after a genuine nonwriter moved ordered state ahead. Exact and earlier-ingress controls preserve cursor, lease and presentation ownership. | [E113 pinned verification](run-logs/spec-s6-ack-schedule-ownership.md#e113-pass-thirty-raw-receipts-and-shared-native-tick-verification) |
| M5 | `HeldAcknowledgementUsesTheReadOwnerAtArrival`, `AnAppliedHeldAcknowledgementKeepsItsOwnResultAcrossResetAndConstruct`, `HeldContactWorkReadRequiresItsProducingDeclaration`, `HeldStoresRequireTheirDeclaredOwners`, `AcknowledgementEmbeddedSceneMustMatchItsExactDeclarations` | Retired genuine replies retain original results. Foreign projections, store owners and same-ID changed canonical declarations refuse. | [E113 pinned verification](run-logs/spec-s6-ack-schedule-ownership.md#e113-pass-thirty-raw-receipts-and-shared-native-tick-verification) |
| AC1 | `FutureReadCannotInstallWorkshopTopology`, `FutureReadAndAcknowledgementCannotInstallEpoch`, `CommittedRunAcknowledgementCanCarryLaterProgressUnderItsOwnSchedule`, `StoppedAcknowledgementCannotLeaveItsAdmittedAnchor`, `OrdinaryReadsCannotOpenOrCompleteInstalledPlayback`, `InitialCommitOwnsTheFirstPhysicalRead`, `ReadOwnershipAndResultAreCheckedWithoutAnEmbeddedScene`, `ResetAcknowledgementUsesOrderAtCommitAfterDrainingAnOlderRead`, `ReadAndNonInstallingAcknowledgementShareScheduleProgress` | Read and ACK enforce the same post-anchor capture and authority/physical tick deltas. Owned Applied/None relabelled Faulted refuses. Genuine rejected physical output and faults remain visible. | [E113 pinned verification](run-logs/spec-s6-ack-schedule-ownership.md#e113-pass-thirty-raw-receipts-and-shared-native-tick-verification) |
| AC2 | `MalformedAcknowledgementRetainsOnlyItsOwnLease`, `AnAppliedHeldAcknowledgementKeepsItsOwnResultAcrossResetAndConstruct` | A malformed lease stays charged. A valid retired delivery releases its own seat and two fresh commands reuse both seats. | [E113 pinned verification](run-logs/spec-s6-ack-schedule-ownership.md#e113-pass-thirty-raw-receipts-and-shared-native-tick-verification) |
| AC3 | `ScheduleCommitUsesItsPreparedCommandAndAuthoredScene`, `PreparedCommandRejectsEarlyAcknowledgementAndMatchingAbortAllowsLaterInstall`, `PausedStepPrepareRefusesAnExactPauseImpostor`, `CompletedStepKeepsItsCommandAndPresentedBarrier`, `AutonomousCompletionRequiresAnAdmittedTerminalRunRead`, `AutonomousCompletionKeepsItsIncumbentSceneWhileAProposalWaits`, `ActualStepFaultAndDisposalRetainTheirTerminalResults`, `QueriesFollowCommittedRunPauseStepAndResetWithoutConsumingTheUi`, `AutonomousCompletionRequiresExactTerminalContentAndAcceptsActualCancelAuthority`, `SameSceneIdentityCannotAdmitDifferentCanonicalDeclarations`, `ResetPrepareRequiresTheCanonicalAdmissionRead`, `DisposalAfterStepCommitRetiresWithoutAbort`, `ScheduleAbortAttemptsBothRecipientsAndPreservesTheirFailures`, `ScheduleCommitRequiresAndRunsInstallationBeforePublishing` | The gate requires the install callback, both Prepared, both Applied and an eligible Presented before sealing the final Step trace. Reset rejects independent wrong revision, pose, enable and balance values. Cancel attempts both Abort sends. After Commit, even Applied and Presented already in flight leave Step indeterminate and keep the exact Dispose ACK available. | [E113 pinned verification](run-logs/spec-s6-ack-schedule-ownership.md#e113-pass-thirty-raw-receipts-and-shared-native-tick-verification) |

| Repair boundary | Named executed proof | Scope |
| --- | --- | --- |
| Ordered and bounded transport | `SuccessfulPausePreparesOnlyAfterTheIncumbentTickPublishes`, `ManagedTerminalBarriersPreserveEarlierReadThroughEmittedEgress`, `AnotherPreparedCommandCannotPublishAClaimedInvalidReadFault`, emitted `completing an older ACK cannot clear another aged request or exceed two leases` | Actual reachable Pause goes from registered command to shared native producer, emitted worker, emitted Browser and registered native callback and held take. Existing fault/Busy controls keep typed order and lease credits. The literal maximum uses finite production interfaces and a separate actual joined reachable path. [E81 authority proof ruling](run-logs/spec-s6-ack-schedule-ownership.md#e81-root-decision-on-finite-maximum-authority-proof) [E113 pinned verification](run-logs/spec-s6-ack-schedule-ownership.md#e113-pass-thirty-raw-receipts-and-shared-native-tick-verification) |
| Declared control and physical witness | `BrowserRefusesAppliedRelabelsOfAuthenticDeclarationRefusals`, `IntermediatePhysicalCaptureMustFitBetweenBothWitnessedTicks`, `IntermediatePhysicalWitnessRetiresOnlyItsFirstStaggeredCut` | Both ordered arrival and held take reject false control effects. Actual physical witness accepts inclusive upper capture and rejects reversed capture before receipt. Independent route cuts retain their own exact commit obligation. [E113 pinned verification](run-logs/spec-s6-ack-schedule-ownership.md#e113-pass-thirty-raw-receipts-and-shared-native-tick-verification) |
| Real recipient and authored state | `ScheduleCommitUsesItsPreparedCommandAndAuthoredScene`, `PreparedResetAbortPreservesTheNativeAnimationEndpoint`, `RunCommitRebindsTheNativeEvaluatorBeforeItsHeldTerminal`, `AutonomousCompletionRequiresAnAdmittedTerminalRunRead` | Actual matching Prepare, Abort and independent Commit deliveries preserve the incumbent or install their exact admitted owner. Autonomous completion requires one exact next physical publication. [E113 pinned verification](run-logs/spec-s6-ack-schedule-ownership.md#e113-pass-thirty-raw-receipts-and-shared-native-tick-verification) |
| Presentation, lifetime and events | `SameReadAcknowledgementAfterClockChangeKeepsResetPresented`, `AnUndrainedBurstGrowsBeforeCommitAndPublishesEveryRecord`, `DisposalAfterStepCommitRetiresWithoutAbort` | Hold only EventRing drain in the normal tick path, require first eligible sample and keep exact introduced and retired lease ownership. Named delayed transport qualification is P0-032. [E113 pinned verification](run-logs/spec-s6-ack-schedule-ownership.md#e113-pass-thirty-raw-receipts-and-shared-native-tick-verification) |
| E116 Commit-owned scene and construction | `StartupFailureRetiresTheOriginalSessionWithReadableDetail`, `ScheduleCommitUsesItsPreparedCommandAndAuthoredScene`, `SameConstructionProjectionReplacementRequeuesHiddenOwnerVisibility`, `DeclaredPropertyRejectsForeignChannelAndResetCannotReviveOldWorld`, `GoalFeedbackOwnsOccurrenceAcrossProjectionRetryAndReset` | Startup has explicit guards, matching Commit owns the installed scene, and declared visibility and goal feedback use the current construction across retained and retired identities. [E118](run-logs/spec-s6-ack-schedule-ownership.md#e118-bounded-final-scope-repair-and-verification) |
| E116 and E120 response admission | `UndefinedResponseKindWithZeroIdentitiesRefusesBeforeReadAdmission`, `CanonicalAcknowledgementRefusesInvalidReadyTimerProvenance`, `TypeScriptDecodesEveryResponseCSharpEncoded`, `CSharpDecodesEveryResponseTypeScriptEncoded` and `AnAppendedFieldIsRefusedAtEveryRootInANestedTableAndInASave` | Undefined kind 255 with both identities zero refuses a valid payload and takes precedence over missing motion. A canonical ACK with its own sequence reaches the missing-field or timer refusal. Canonical ACK, Read and autonomous round trips and structural verification remain covered. [E121](run-logs/spec-s6-ack-schedule-ownership.md#e121-isolated-response-kind-proof-and-verification) |

The complete historical acceptance and repair evidence rows are at [E117 retained history and acceptance evidence](run-logs/spec-s6-ack-schedule-ownership.md#e117-retained-native-history-and-proof). The original baseline held 7,771 passing local tests. The first changed-candidate round of 7,788 is historical. Current evidence uses the original per-command native and pinned Node receipts, not counts added across overlapping scoped selections.

**Implementation owner:** Capture matching pinned Debug Playtest, solution and web logs, reuse unchanged standalone captures, and run both E9 canaries, applicable registration and affected native/emitted checks. Inspect original command results after the Orca terminal exit. Changes to compiled inputs or toolchain invalidate their matching evidence.

**Coordinator:** Inspect the owned cumulative diff, carry only matching independent evidence, run final E9 and the authoritative native solution with the existing generated browser deferral, then the ordinary pre-commit hook. The approver reviews the exact clean candidate. Browser and remote build, artifact and deployment qualification retain their named gates.

## Auto Run Result

The pinned Debug solution round passed 8,054 tests with zero failures or skips in 739 s. Three matching Debug compiles had zero warnings or errors. Both final E9 canaries and the independent affected review and 81-path scope check passed. Matching E121 receipts record 835 registration checks, 221 affected native cases and 132 emitted cases. E118 retains the matching product proof. The approver verifies the exact committed scope and normal hook receipts. [E125](run-logs/spec-s6-ack-schedule-ownership.md#e125-authoritative-native-round-and-close-note)
