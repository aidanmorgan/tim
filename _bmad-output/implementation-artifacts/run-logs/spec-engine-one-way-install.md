# Run log: ENGINE-ONE-WAY-INSTALL

Append-only. Contract: [spec-engine-one-way-install.md](../spec-engine-one-way-install.md). Entries are cited by anchor; nobody reads this file in full.

## E1 Readiness

20 December 2026. The planning re-audit passed on `c8750554` (independent auditor). The coordinator dispatched the implementer in worktree `lane-one-way-install`, branch `engine-one-way-install`, base main `20a1f40f` plus planning commits `4f79f472`, `e1079592` and `c8750554`. Readiness set: contract `status: 'ready-for-dev'`, sprint-status `engine-one-way-install: ready-for-dev`, engine-stories-index row 6 "Ready for dev". Merge-once discipline: main is not merged until the publish token (ENGINE-ISLANDS-SLEEP and ENGINE-SENSOR-VOLUMES publish first).

## E2 G1 Installs without receipts

20 December 2026. Group G1 (D1, D2, D6) on base `003be092`, not merged with main. Production: `ScheduleControlKind` is Prepare 1, Commit 3, Abort 5 (2, 4 and 6 undefined, refused at the typed boundary); `IWorkshopScheduleInstallation` is synchronous with `Receive` deleted; Commit runs the install and Retire aborts only a Pending candidate; the schedule drops both prior fields (144 → 128 bytes, reserved zero fields at schedule offsets 108 and 120) and `FirstAfter(rate, installedAt)` starts the pulse after the install; `CompleteRun` commits then publishes consecutively; the browser client loses `AwaitingPresentation` and sends no Presented; the Animation host accepts controls with no reply (`control` import deleted); the Simulation worker posts Animation controls straight to the port and has no inbound control handler.

Harness seams: `HoldPreparedCandidate()` (one-shot hold between a candidate's Prepare controls and its Commit; Retire fails it) replaces the Prepared/Applied holds; `BeforeTerminalIngress` gates a terminal before ingress; the NativeClient's `HoldPreparation` also holds acknowledgement egress behind the held browser Commit (`_heldEgress`), modelling D6 ordered egress.

Tests deleted or rewritten (behaviour removed), with what covers the remaining behaviour:

- `WorkshopWireTests.PresentedMustBeAnExactEligiblePulseInBothReceiptStages`: deleted. Covered by `ScheduleControlsAreOnlySimulationToConsumer` (kinds 2, 4, 6 and consumer senders refused).
- `WorkshopWireTests.RetirementDrainsOnlyPreviouslyIssuedReceiptStages` → `RetirementAbortsOnlyAnUncommittedCandidateAndNeverDelaysTheNext`.
- `WorkshopWireTests.SharedPulseRejectsUnrepresentableDeadlinesAndDoesNotRewindOnInstall` → `...AndStartsAfterTheInstall` (prior-applied floor removed, D2).
- `WorkshopWireTests.SharedScheduleCommitBindsIdentitiesRoutesAndReservedFields`: reserved offsets for the 128-byte schedule; its Presented route line moved to the refusal theory.
- `WorkshopObservationTests.DelayedPreparedAfterCancelCannotSettleTheNextCandidate` → `CancelledCandidateNeverDelaysTheNextInstall`.
- `WorkshopObservationTests.CancelledPrepareDebtAllowsRunningTicksAndThenDrainsAtAutonomousCompletion` → `CancelledResetLeavesTheRunToCompleteAutonomously`.
- `WorkshopObservationTests.CompletedStepKeepsItsCommandAndPresentedBarrier` (2 cases) → `CompletedStepKeepsItsCommandUntilItsCommitInstalls` (trace flush false before the Simulation Commit, true after it).
- `WorkshopObservationTests.InjectedStepAcknowledgementBeforePresentedRetainsItsLease`: deleted (refused only because Presented was owed). Early acknowledgement before Commit: `PreparedCommandRejectsEarlyAcknowledgementAndMatchingAbortAllowsLaterInstall`.
- `WorkshopObservationTests.DisposedRunOwesOnlyItsUnreceivedApplied`: deleted (no receipt exists).
- `WorkshopObservationTests.DisposalAfterStepCommitRetiresWithoutAbort` (2 cases): deleted (its window was the post-Commit receipt wait). Committed-never-aborted: `RetirementAbortsOnlyAnUncommittedCandidateAndNeverDelaysTheNext`.
- `WorkshopObservationTests.ResetOwnsTheConflictingCommandGuardUntilPresentation` (4 cases) → `ResetOwnsTheConflictingCommandGuardUntilItsCommit` (2 cases): the Simulation's Busy window is Prepare to Commit.
- `WorkshopObservationTests.SameReadAcknowledgementAfterClockChangeKeepsResetPresented` (3 cases → 2): the reseed case needed a Busy neighbour during the removed post-Commit wait; the terminal is held at ingress instead of by Presented.
- `WorkshopObservationTests.AutonomousCompletionOwnsResetGuardAfterLocalPresentation` (2 cases): deleted (Commit and publication are now consecutive).
- `WorkshopObservationTests.AutonomousCompletionRequiresExactTerminalContentAndAcceptsActualCancelAuthority`: refusal checks run inside the publication callback; the forged completion carries the pre-Cancel revision (a read equal to the real completion is valid).
- `WorkshopObservationTests.RefusedDrainingPauseCanBeTheFirstWitnessOfAnIncumbentCommit` and `FaultedResetCapacityCompletesItsLeaseBeforeTheTypedFaultPublishes`: deleted (their Capacity refusal was the removed receipt-debt rule). New behaviour: `CancelledCandidateNeverDelaysTheNextInstall`, `RetirementAbortsOnlyAnUncommittedCandidateAndNeverDelaysTheNext`.
- `WorkshopIntegrationHarnessTests.WiredGateOpensWhileControlStaysClosedAndLifecycleRestoresAuthoredState`: Step completes with no pulse wait, and the first pulse follows the install.
- Receipt-count negative controls around refused Prepares: removed; the refusal and unchanged committed projection remain, and success controls assert Commit controls.
- `WorkerHostStartupTests`: accepted controls replace receipts; first admission is a synchronous Prepare/Abort.
- `EventRingConsumerTests` guard lists: the Animation worker's control view and the client's `scheduleControl` buffer removed; the Simulation worker's ordered browser control and direct Animation control listed.
- `tools/runtime/workshop-observation.test.ts` TerminalReceipt routes BrowserSchedule, AnimationSchedule, AnimationMixedReceipt, AnimationUnexpectedPort: deleted (no inbound control, D1/D7).

OW-1 `OneWayInstallTests.InstallsCommitWithTheAnimationConsumerWithheld` added (tennis ball scene, Hz60). Results on the G1 tree: affected classes 357/357; node harnesses 11/11; maintainability PASS (violations 0). The static-gate and wire-schema guard tests need `CSHARP_STATIC_GATE_BINLOGS` and run in the final round.

G1 committed through the normal hook as `8ff99cc7`; the hook's csharp-gate built with binary logs and ran its scoped selection, 151/151, 0 build errors.

## E3 G2 Read stall deleted

20 December 2026. Group G2 (D3, D4) on `8ff99cc7`, not merged with main.

Corrections to E2 (audit against the base names):

- The base name of the Reset guard test was `ResetOwnsTheConflictingCommandGuardUntilTerminalArrival(bool relabel, bool presentedLocally)` (4 cases), not `...UntilPresentation`.
- `SameReadAcknowledgementAfterClockChangeKeepsResetPresented` keeps all 3 cases after G2's rework: the reseed neighbour is now a refused Pause (`Rejected/WrongPhase`), which seeds a read without the removed post-Commit wait. E2's "3 → 2" is superseded.
- Mechanical signature updates without an E2 line: `FirstAfter(rate, installedAt)` and the schedule `Create` signature in `DeclaredPresentationTests`, `IndependentResidenceGuideTests`, `MechanicalLinkPresentationTests` and `WorkshopTickLoopTests`.
- `RopeTests`: `HoldAnimationPrepared` became `HoldPreparedCandidate`; its receipt-count control was removed (no receipt exists).
- `WorkshopActivationAnimationTests` (NativeClient harness): `SendPresented`, `SendReceipt`, `ScheduleResult` and the receipt holds were removed.

G2 production: `IReliableReadLedger` is `Idle`, `Publish(PublicationSequence)` and `Receipt`; `WorkshopReliableReadLedger` keeps two counters (retired < P ≤ published) and nothing in it stops a run. `Stalled`, `DebtReason`, `Oldest`, `UnreceiptedRead`, the 500 ms bound and `WorkshopRejection.ReliableStalled = 13` are deleted (13 is undefined on the wire, commented like 6). `WorkshopDebtDiagnostic(SimulationTick CommittedTick)`; schema `table DebtObservation { tick:uint64; }`, regenerated from the one .fbs by the build. The Simulation's `RunLoopHost.DebtExceeded` is physical debt only, and `StopForDebt` stops with `Capacity`. TypeScript mirrors (`workshop-observation.ts`, `tools/e2e/workshop-driver.ts`) drop 13 and the debt fields.

Contract deviation (D3): a receipt for an unpublished gap inside the published range (receipt 2 with publications 1 and 3) now retires up to 2 instead of being refused. Two counters cannot know which publications inside the range were posted; the worker byte-matches each receipt against its posted flight before the ledger sees it, so the ledger-level gap refusal is redundant.

Tests deleted or rewritten:

- `TypedTransportCommandTests`: `AnUnreceiptedReadStallsOnlyPastTheBound`, `ThePartlyReceiptedLedgerAgesFromItsOldestUnreceiptedRead`, `TheRunLoopStopsForAStalledLedger`, `TheRunLoopKeepsRunningWhileReceiptsFlow` and the `LedgerHost` class: deleted (the stall rule is removed); the run-loop behaviour is now OW-5 in `WorkshopTickLoopTests`. `AReceiptRetiresItsReadAndClearsTheStall` → `AReceiptRetiresItsRead`; `AReceiptForAnUnpublishedGapRetiresNothing` → `AReceiptInsideThePublishedRangeRetiresUpToIt` (the D3 deviation above).
- `WorkshopSimulationTests.AFaultStopInvalidatesPendingCommitAndRetainsLastRead`: the `ReliableStalled` case removed; Capacity and Transport remain.
- `WorkshopWireFlatBuffersTests.Response_RetiredDeviceLossRejectionIsUndefined` → `Response_RetiredRejectionsAreUndefined` (6 and 13 refused on encode and decode; neighbours admitted). `WorkshopObservationTests` enum projection refuses 13 as well as 6.
- `WireConformanceTests`: the debt sample is `WorkshopDebtDiagnostic(new(5))`.
- `tools/e2e/clock-master.test.ts` (browser-deferred, typechecked): the ReliableStalled stop case → `A withheld reliable-read receipt never stops the real worker`. `tools/workshop-close-findings.test.ts` (browser-deferred, typechecked): the debt line carries only its tick.

OW-5 added: `WorkshopTickLoopTests.WithheldReadReceiptsLeaveTheRunAdvancing` (production `WorkshopTickLoop`, schedule and ledger; receipts withheld 600 ms of master time; RED with the old composition: 1 debt stop) and control `ASimulationStallStillStopsOnceWhileReceiptsAreWithheld`. The test host composes `DebtExceeded` from the virtual worker, as the Simulation's `RunLoopHost` now does; that host lives in the WASM worker and is not reachable from the test project, so the control proves one stop but not its `Capacity` reason. `Capacity` is established by reading `Program.cs` `StopForDebt`, and `WorkshopSimulationTests.AFaultStopInvalidatesPendingCommitAndRetainsLastRead(Capacity)` covers the stop itself. The worker's flight byte-match before `Reads.Receipt` is in `CuriousContraptions.Simulation/wwwroot/worker.ts` `acknowledgeRead`. Stale "reliable-read stall" comments in `worker.ts`, `workshop-client.ts`, `schemas/README.md` and `tools/runtime/workshop-client-lifecycle.test.ts` were corrected.

Lag leg deviation (D4): `WorkshopObservationTests.ALateReadReportsItsLagThroughItsCapture` (200 ms, 600 ms). The clock mapping's 500 ms `MappingLifetime`, with the rule that an older capture cannot borrow a newer calibration, makes a 600 ms-late capture unmappable by design. In both cases the first presentation after the late read reports `PresentationQuality.Stale` and names the read's own tick and capture in `Latest`. The 200 ms read, inside the lifetime, has a `Latest` capture mapped at least 200 ms minus one presentation period before `SelectedAt`. The 600 ms read has `Mapped` null, so the renderer reports it Stale but cannot state its lag magnitude. OW-5's lag leg is therefore Incomplete pending the owner's ruling: either accept Stale as the local lag report past the mapping lifetime, or change the mapping rule (a design change outside this slice). The 200 ms case is a chosen substitute, not the contract scenario.

Results on the G2 tree: solution build 0 errors; affected classes (Observation, WireFlatBuffers, TypedTransport, WireConformance, Simulation, TickLoop, Wire, IntegrationHarness, OneWayInstall, EventRing, ArchitectureDocsConsistency) 675/675, 0 skipped; node harnesses 11/11; `tsc --noEmit` for `tools/e2e` and `tsconfig.runtime.json` exit 0.

G2 committed through the normal hook as `bf00cda5` (151/151; the hook's selection includes `CSharpStaticGateTests` with binary logs).

## E4 Rulings after G2

20 December 2026. Decided 20 Dec 2026 by the coordinator under owner delegation; G1 and G2 accepted.

1. OW-5 lag leg accepted: past the clock mapping's 500 ms lifetime, `PresentationQuality.Stale` with `Latest` naming the read's own tick and capture is the local lag report (transport §2 requires lag reported locally, not measured without limit). Both cases stay; OW-5 is reworded in the contract; the mapping rule is unchanged.
2. D3 gap receipts accepted: one validation, at the boundary (`worker.ts` `acknowledgeRead` flight byte-match), so the ledger keeps two counters with no gap check. The defect the old ledger test caught is carried by `tools/runtime/workshop-observation.test.ts` "worker binds the receipt to its posted flight" (Queued, ForeignSession, BlockedQueued, BlockedForeign): an unposted or mismatched receipt reaches no `AcknowledgeRead` and is a typed failure. No new test needed.
3. OW-5 control's `Capacity` reason accepted as held by reading `Program.cs` `StopForDebt` plus `AFaultStopInvalidatesPendingCommitAndRetainsLastRead(Capacity)`.
4. G1's Anvil lapses recorded, non-blocking; every write is validated first from now on.
5. G3 to G5 proceed before the merge token, keeping edits to `RuntimeSources.props`, `WorkshopWireTests.cs` and the .fbs small; then one confidence round on HEAD. The authoritative round follows the single merge.
