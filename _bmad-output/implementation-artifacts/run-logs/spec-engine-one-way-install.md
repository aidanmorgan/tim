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
