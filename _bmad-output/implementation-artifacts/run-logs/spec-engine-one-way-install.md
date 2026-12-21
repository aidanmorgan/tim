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

## E5 G3 Latest-only Animation feed

G3 production:

- `committed-read-slot.ts` (new): `CommittedReadSlotWriter` and `CommittedReadSlotReader` over one `SharedArrayBuffer` of 32-bit words: sequence (odd while writing), length, publication low and high, then the payload; every access is one `Atomics` load or store. Growth is geometric and posts `{ committedReadSlot }` once on the port. The writer does not police publication order: the reader offers only a publication after the last it offered, and the managed admission supersedes any other.
- Simulation `worker.ts`: `publish` writes the read into the slot only when `committed` is true; the per-read `committedRead` port post is deleted. The slot is posted when the Animation port is seated.
- Animation `worker.ts`: the `committedRead` envelope is deleted; `committedReadSlot` attaches the reader. Each Service turn first offers the newest unoffered read to `CommittedRead`; `Held` stops further offers until the next `scheduleControl`; `Adopted` and `Superseded` mark it offered.
- Animation `Program.cs`: `CommittedRead` returns `CommittedReadAdmission { Adopted = 1, Held = 2, Superseded = 3 }`, with `ReadAdmissions()` exporting the values. Order: `Superseded` (projection below the applied one, or publication not after the last adopted), then `Held` (projection above, or a Prepare pending), then the existing validation and `Adopted`.
- D12: `StagePhysicalPublication` completion keeps only "awaiting completion, same revision and timed endpoint as the unconsumed autonomous Commit"; the contiguity rule is deleted.
- Registrations: `tsconfig.runtime.json`, `RuntimeTypeScript.targets` (copies, sources, web deploy), `.gitignore`, `ElementIsolation.Included`, `ArtifactGeneratedPaths.Files`.

Reading of D5 recorded: the slot carries Applied (committed) reads only. An unsuccessful publication restates the committed endpoint (`StagePhysicalPublication` requires its tick and timed endpoint to equal the latest), so it changes nothing drawn; it only advanced the consumer's publication cursor. A coalescing consumer cannot satisfy that equality anyway. `WorkshopIntegrationHarness.ForwardAnimationRead` models the slot: with no intercept it delivers committed reads only.

Contract gap found and closed (within this slice's scope; flagged for the coordinator): D5 and D12 cover the read side only, but the Animation Prepare-side checks assumed every Running read was adopted. `MatchesPlaybackEndpoint` required a Pause or completion Prepare's endpoint to equal the last adopted read, and `MatchesAuthority` bounded the revision by the adopted read's tick. Once reads stop travelling in order with controls, an ordinary Pause or completion Prepare arriving before the Service turn would be refused. RED evidence, before the fix: OW-8 threw "Animation completion requires the installed Run's committed terminal endpoint."; OW-2 threw "Animation playback Prepare changes the committed timed endpoint.", then (after the endpoint rule) "Animation Prepare authority contradicts its committed command and observed progress." (Pause endpoint tick 8 against adopted tick 7). One rule, no flag: `IPresentationServices.FollowsRunningEndpoint` admits, for predecessor Running only, an endpoint of the same epoch that is the adopted read itself (equal tick, same timed endpoint) or a later tick whose capture follows. `MatchesAuthority` then counts ticks from the Prepare's own endpoint when it follows; a Running Prepare whose endpoint does not follow (Reset) keeps only the sequence floor, because its unobserved ticks cannot be counted. Regressed or foreign endpoints are still refused; `RejectChangedReanchor` and `RejectSurplusAuthority` cases still refuse.

Tests deleted or rewritten:

- `WorkerHostStartupTests.ActualAnimationRecipientOwnsAuthoredPrepareAbortAndFreshInstallation`: the publication-not-after and projection-below refusals are now `Superseded` returns (`SupersededRead`); the D12 gap assertion is deleted; the Cadence+1 refusal stays and a projection-below case is added; the withheld terminal read is `Adopted`, then it and the disabled-battery variant are `Superseded`. The "unwitnessed completion" refusal (completion Prepare naming a terminal read the consumer never adopted) is the behaviour D5 now requires (OW-8), so it is replaced by a regressed-capture terminal endpoint, refused with the same message.
- `WorkshopObservationTests.AutonomousCompletionRequiresExact…`: the browser publication+1 gap assertion is deleted (D12).
- `AnimationHost`, `WorkshopIntegrationHarness.DeliverAnimationRead` and `NativeClient.DeliverAnimationRead` return the admission.
- Node: `workshop-animation-clock.test.ts` moves its Animation loader into `tools/runtime/animation-worker-harness.ts` (shared with the new slot test); its `committedRead` port cases become `committedReadSlot` cases (the port carries no read; the slot read reaches the host in the Service turn; a retired `committedRead` envelope is a failure). `event-ring.test.ts` and two `workshop-observation.test.ts` cases skip the slot message the seated port now carries first. `EventRingConsumerTests` guard drops the Simulation's `committed` buffer access.

Tests added:

- OW-2 `OneWayInstallTests.AReturningConsumerAdoptsTheCurrentEpochAndItsNewestRead`: withheld session (Balloon, enabled Battery) runs, switches the Battery off, pauses; eight buffered controls are delivered in order. A read offered after its Prepare and before its Commit is `Held`, then `Adopted` after the Commit; an older read is `Superseded`; after the Pause Commit the retired Run install's newest read is `Superseded` with no fault; `EventEpoch` equals the world generation. Draw leg deviation: the drawn values are evaluated by the production `WorkshopDeclaredPresentation` over the read the real worker adopted and over the stale read (Battery terminal at its From end within 1/255, the stale read at its To end; envelope at its collider radius within 0.1 mm). The real worker's own evaluation leaves through a JSImport the test process cannot run (the `BalloonArtTests` precedent), so the leg that the real worker draws these values is held by reading `Program.Service`.
- OW-8 `OneWayInstallTests.ALaggingConsumerAdoptsTheRunsCompletion`: 60 Hz Run to its tick limit with the consumer several publications behind; the completed read is `Adopted`, a lagging Running read is then `Superseded`; control: a changed-revision completed read throws "Physical completion must match its unconsumed autonomous Commit.".
- OW-6 and OW-7 in `tools/runtime/committed-read-slot.test.ts` over the shipped Simulation and Animation `worker.js`: "a throttled Animation worker holds one read" (1,200 publications: no `committedRead` on the port, one slot message, nothing handed to the throttled host, retained port bytes at 10 s equal those at 1 s); "release draws the newest committed read" (one read, the last published, not offered twice); "a held read is offered again only after the next schedule control"; "a read that outgrows the slot reaches the reader through the grown slot"; and the D6 egress case "controls reach the Animation port at once and the main thread in order after the read receipt". The D6 case cannot go RED here because G1 shipped D6.

Results on the G3 tree: solution build 0 errors, 0 warnings; affected C# classes (OneWayInstall, WorkerHostStartup, Observation, IntegrationHarness, ActivationAnimation, Rope, DeclaredPresentation, BalloonArt) 474/474 then EventRing/WorkerAbi/ElementIsolation/ArchitectureDocs/runtime filters 644/647 with the three failures being the two binlog-gated static gates (no `CSHARP_STATIC_GATE_BINLOGS` in a scoped run) and the ring guard, fixed and rerun 36/36; `E2eRunner.Tests` 391/391; node harnesses 12/12 (the new slot file 5/5 run directly); `tsc --noEmit` for `tsconfig.runtime.json` and `tools/e2e` exit 0.

G3 committed through the normal hook as `a6f380cd` (151/151).

## E6 G4 Animation failure isolation

G4 production: `workshop-client.ts` `failAnimation` handles the Animation worker's `onerror` and every refused Animation envelope (including its failure envelope). Before qualification it is `fail` as before, so `create()` still rejects and startup never waits. After qualification it terminates only the Animation worker, clears its slot and pending hint, and reports once through a new `create` callback `animationRetired(detail)`; `animationControl` then returns without posting. The session state, the Simulation worker, reads and pose rendering are untouched. The Simulation worker's Animation port already had no inbound handler (G1), so it needed no change.

Scope deviation (D7 names only `workshop-client.ts` and the port handler): recording the `WorkshopFaultDiagnostic` with `FaultSite.Presentation` needs the managed client to hear of the retirement, so `IWorkshopBrowserTransport.CreateClient` (in `IWorkshopClient.cs`), `BrowserWorkshopClient` (JSImport, wrapper and `ReceiveAnimationRetirement`) and the native test transport gain the `animationRetired` callback; `pose-client-harness.ts` passes it.

Tests added:

- `workshop-client-lifecycle.test.ts` "an Animation failure retires only the Animation consumer" (failure envelope; onerror): the Animation worker is terminated, the Simulation worker is not, status stays Ready, exactly one `animationRetired` report and no session retirement, a later read reaches the managed callback, a later `animationControl` posts nothing. Boundary "an Animation failure before qualification still rejects creation"; control "an Animation failure after creation but before qualification fails the session". The old path called `fail`, which terminates both workers, so the first case fails against it (held by reading).
- `OneWayInstallTests.AnAnimationRetirementRecordsOnePresentationFaultAndKeepsTheSession`: one `Fault`/`Presentation` diagnostic carrying the detail, transport Ready, Construct and Run still apply.

Results on the G4 tree: solution build 0 errors, 0 warnings; OneWayInstall, Observation, ActivationAnimation, BasketballResource, EventRingConsumer, WorkerAbi 327/327; node harnesses 12/12 (lifecycle 57/57 run directly); `tsc --noEmit` both projects exit 0.

G4 committed through the normal hook as `55ce764c` (151/151).

## E7 G5 First committed sample

G5 production:

- `PresentationDriverRules.HasCommittedSample(driver, curve, duration)` is the one rule for which bindings have a first committed sample: committed-state bindings drawn directly (Timed, duration 0) or followed. Excluded: event-driven (no committed state), integrated rate (phase origin 0) and timed endpoint clips with a duration (they animate in from their first end).
- `WorkshopDeclaredPresentation`: track construction moves into a static `BuildTracks`, and the query/map step into `CommittedInput`, which both `StageRead` and the new static `CommittedSamples(construction, read)` call. That gives one mapping, not a copy. Follow tracks register at the projected committed input of their endpoint and set `FollowTarget`, so `ApplyRead` queues no redundant cue. `IPresentationServices.CommittedSamples` delegates to it.
- `BrowserWorkshopClient`: an authored Prepare (`IsAuthored`: Configure, Reset) computes the samples next to `ValidateAuthoredRead`, so an endpoint whose query is absent is refused at Prepare. The `Preparation` carries them, and `CommitSchedule` publishes them keyed to the installed epoch. `FirstCommittedSamples(owner)` refuses another installation's samples.
- `MachinePart`: installed staging, and its replay at Reset, no longer write the construction projection to bindings that have a first committed sample. It passes them as already drawn (`CommittedSampleWriters`), and bindings without committed state keep the projection, so an event colour or integrated phase from the last Run is never left on screen. The D9 authoring paths are unchanged.
- `MachineWorld.ApplyFirstCommittedSamples` applies them with `ApplyDeclaredProperty` after `InstallConstructionPresentation` (Construct) and after `RestoreConstructionPresentation` (Reset), in the same continuation. An applied Construct or Reset acknowledgement is admitted only after its Schedule Commit, so the client's samples belong to the delivered epoch.

Scope deviations beyond the G5 Files list:

- `ElementPresentation.cs`: the shared predicate.
- `BrowserWorkshopClient.Schedule.cs`: the `Preparation` field, and computing at Prepare.
- `IWorkshopClient.cs`: the `FirstCommittedSamples` member. Its test implementations follow:
  - `WorkshopIntegrationClient` computes it for real from the harness's installed endpoint;
  - the four fixture fakes in `PalettePlacementTests`, `BasketballResourceTests` and `WorkshopHintTests` return none.

Ruling item: timed endpoint clips with a duration are excluded from first samples. Examples are the 0.1 s SmoothStep socket, counter and actuator indicators, about 80 bindings. The Animation worker's endpoint clip still starts at `From` and animates to the committed end over its duration, so drawing `To` at install would snap back. Starting such clips at their committed end is a separate presentation change if wanted.

Tests:

- `OneWayInstallTests.InstalledBindingsDrawTheirFirstCommittedSample` (OW-4) places real parts through `MachineWorld` on the production browser client.
  - Theory cases: Balloon 0.18, 0.36 and 0.5 m; Battery `initial_charge` 1, 0.6 and boundary 0.
  - Oracles: the compiled collider radius within 0.1 mm, and each charge mark's declared end by `Threshold` within half an 8-bit colour step.
  - Each case checks after construction, and after Reset. Before Reset the bindings are overdrawn at the mid value, as a Run sample would be.
  - The class joins the native scene collection.
- `OneWayInstallTests.AFollowStartsAtItsFirstCommittedSample` (D8 a): an evaluator installed at a quarter-period Clock read draws the committed target immediately (within 1 mrad of its held value). Its control: the target is far from the zero input.
- By reading, each new test fails on the old code: the old code draws 0.0625 m, unlit marks at charge 1, and a follow easing from 0.

Tests changed:

- `DeclaredPresentationTests.CommittedClockAndCounterUseExactDeclaredTimesAtNonzeroOrigin` asserted that an evaluator installed mid-Run starts its follow at 0 and eases toward 0.42 rad. That is the behaviour D8 removes. Its follow leg now:
  - installs at tick 30;
  - reads the target at tick 60 from a fresh evaluator, with a control that the two targets differ by more than 10 × the band;
  - accepts the tick-60 read;
  - asserts one response time (1/30 s) brings the bob to `target + (installed − target)·e⁻¹` within the original 0.03 rad band.

  The tick total before the pulse leg stays 120.
- `BalloonArtTests`: the 0.0625 m assertion after `ResetPhysicalVisuals` is deleted, together with that call. Its replacement is OW-4. The preview assertion after `EnsureConstructed` stays as the D9 boundary, and its doc is reworded.
- `deferred-work.md#first-committed-sample` is marked closed.

Results on the G5 tree:

- Solution build: 0 errors, 0 warnings.
- `CuriousContraptions.tests`, built before the new tests were added: 8610 passed, 14 failed. The 14 were:
  - 13 binlog-gated guards (CSharpStaticGate, WireSchemaGuards and GameFloatGuard, which need `CSHARP_STATIC_GATE_BINLOGS`, expected in a run without it);
  - the follow leg above, since rewritten.
- After the test edits, OneWayInstall, DeclaredPresentation and BalloonArt: 107/107.

G5 committed through the normal hook as `1f0f9499` (151/151).

## E8 Confidence round on the lane HEAD (before the merge token)

This round ran on `1f0f9499` with the compiler-proof capture of docs/delivery-workflow.md#reproducible-local-verification. It is not the authoritative round, which runs on the merged SHA once the token arrives.

- **Environment:** SDK 10.0.403, wasm-tools 10.0.114/10.0.100, Node v26.12.1. Tracked status was clean before and after.
- **Builds:** the five named binlogs, each build with 0 errors and 0 warnings. So the static gates, WireSchemaGuards and GameFloatGuardTests ran.
- **Full solution run** with the deferred-browser filter:

  | Project | Passed |
  |---|---|
  | CuriousContraptions.tests | 8631 |
  | E2eRunner.Tests | 375 |
  | BundleElements.Tests | 335 |
  | Coverage.Tests | 135 |
  | WorkerAotGuard.Tests | 17 |

  That is 9493 tests: 0 failed, 0 skipped. No blame-hang tripped, so the hang timeout was not raised. NodeHarnessTests discovers the committed `tools/runtime/committed-read-slot.test.ts` from the repository file list.
- **Registration check** (scoped filter of #new-package-registration-check, with the round's binlogs): 1060 passed, 0 failed, 0 skipped.
- **Maintainability gate:** PASS, with 0 violations.
- **`git diff --check origin/main`:** clean.

E8 was committed as `3cde1c05`.

## E9 G5 repair: timed endpoint clips take their first committed sample

E7's exclusion of timed endpoint clips was a deviation from D8. D8 excludes only event-driven and integrated-rate bindings, and the contract's binding-kind table has no row that puts endpoint clips outside the first-sample rule. Without this repair, every Reset still drew a lit socket, counter, activation or actuator indicator unlit, then ramped it in over 0.1 s. The repair, with no ruling item left:

- `PresentationDriverRules.HasCommittedSample(driver, curve)` loses its duration parameter. It now reads: not event-driven, and timed or followed, matching D8's list.
- `IAnimationBatch.SeatAt(handle, endpoint, clockTime)`, implemented in `AnimationBatch`, places a once-clip at either endpoint with no transition (Completed at phase 0 or 1). A later `DriveTo` leaves that endpoint along the declared clip. No existing call could do this: `DriveTo` always animates from the current phase.
- `WorkshopDeclaredPresentation` seats each non-event clip with a duration at the end its committed input selects, `CommittedEnd(input)`. That is the same `input >= 1` rule `CommitRead` uses, now one helper. It then sets `track.Input`, so the endpoint's own read queues no drive.
- `CommittedValue(track, input)` is the drawn settled value, shared by the follow seed and `CommittedSamples`:
  - for a clip, the end it selects;
  - otherwise, the mapped input.

Test added: `OneWayInstallTests.AnEndpointClipIsSeatedAtItsFirstCommittedSample`.
- **Setup:** a Clock pulses a Counter once, and an evaluator is installed at the next read.
- **Assertion:** the Counter indicator's first sample equals its settled end within half a colour step.
- **Control:** that end is more than 20 half-steps from the declared unlit end.
- **Why it would catch the old code (by reading):** the old code ramps in from unlit.

Tests changed. Each installed an evaluator at the read where the state changed and asserted the ramp that followed. That ramp is the animate-in D8 removes, so each test now observes it on a transition after install:
- `DeclaredPresentationTests.CommittedClockAndCounterUseExactDeclaredTimesAtNonzeroOrigin`, Counter leg: the evaluator is installed at tick 119, and the tick-120 read and pulse are accepted. The tick totals are unchanged.
- `DeclaredPresentationTests.CommittedLatchAndLampPreserveBothDirectionsAndDelayPhases`: the evaluator is installed at `reads[119]` and accepts `reads[120]`. Later publications are renumbered.
- `BothGatePresentationTests.ThreeNativeLampsFollowCommittedInputsAndSupplyThroughHideAndReset`: the output lamp is lit from the first sample. The 0.1 s clip is now asserted on the first lamp's falling edge, when its input turns off: 1 − 0.103515625 at a quarter, 0.5 at a half, with the original band.

Results:
- **`CuriousContraptions.tests` before the test edits:** 8615 passed, 16 failed. The failures were the 13 binlog-gated guards and the three tests above.
- **After the edits,** OneWayInstall, DeclaredPresentation, BalloonArt and BothGatePresentation: 109/109.

E9 was committed as `99337bea` through the hook (151/151).

## E10 Confidence round on the repaired lane HEAD (supersedes E8)

**First rerun, on `99337bea`, failed once.** All five compiler-proof builds had 0 errors and 0 warnings, maintainability passed and diff-check was clean. In the tests, 9493 passed and 1 failed: `HalfPrecisionGuardTests` read the capitalised "Half" in the new endpoint-clip test's tolerance comment as a half-precision type name. `f03238c4` rewords the comment ("within half an 8-bit colour step"). Hook: 151/151. Before the next round, HalfPrecisionGuard and OneWayInstall passed 43/43.

**Second rerun, on `f03238c4`, passed.** It used the same capture as E8. It is not the authoritative round, which runs on the merged SHA once the token arrives.
- **Environment:** SDK 10.0.403, Node v26.12.1. Tracked status was clean before and after.
- **Builds:** all five named binlogs, each build with 0 errors and 0 warnings.
- **Full solution run** with the deferred-browser filter:

  | Project | Passed |
  |---|---|
  | CuriousContraptions.tests | 8632 |
  | E2eRunner.Tests | 375 |
  | BundleElements.Tests | 335 |
  | Coverage.Tests | 135 |
  | WorkerAotGuard.Tests | 17 |

  That is 9494 tests: 0 failed, 0 skipped. No blame-hang tripped, and the hang timeout was not raised.
- **Registration check:** 1060 passed, 0 failed, 0 skipped.
- **Maintainability:** PASS, with 0 violations.
- **`git diff --check origin/main`:** clean.

## E11 Rulings after G5

21 December 2026. Decided 21 Dec 2026 by the coordinator under owner delegation. G3 to G5 are accepted. G4 reach (deviation 7), G5 reach (deviation 8) and deviations 1, 2, 5 and 9 are accepted as recorded. Deviations 3, 4 and 6 are accepted on the bases below.

**Deviation 3: the Prepare-side gap closure is the same admission rule.** A consumer that coalesced past reads must accept the next install's Prepare out of Running.
- One rule per outcome, read side (Animation `ReceiveCommittedRead`):
  - **Superseded:** projection below the applied Commit's, or publication not after the last adopted one.
  - **Held:** projection above the applied Commit's, or a Prepare pending.
  - **Adopted:** otherwise, after `StagePhysicalPublication`, `ValidateInstalledRead`, the capture-at-receipt check and the authority-regress check.
  - **D12 completion:** the one branch of `StagePhysicalPublication` for a completed read (an unconsumed autonomous Commit, the same revision and timed endpoint). Its "after the last adopted" premise is the Superseded rule. The shared "must advance" throw at the top of `StagePhysicalPublication` is the ordered main-thread consumer's rule (`BrowserWorkshopClient`). On the Animation path the Superseded rule always decides first, so the throw is never reached there. The TypeScript `newest(after)` cursor returns no outcome; it stops one read being offered every turn.
- One rule, Prepare side (`ValidatePlaybackEndpoint`): out of Running, the endpoint must follow the adopted read. `CorePresentationServices.FollowsRunningEndpoint` is that rule's only computation: same epoch, and either the same tick with the same timed endpoint or a later tick whose capture follows. Out of any other predecessor, the endpoint must equal the incumbent's, because it arrived with its own install. Completion also needs the Run's tick limit.
- `MatchesAuthority` calls the same predicate, but only to choose which ticks the revision bound counts. When the endpoint follows, it counts from the endpoint. When it does not (for example a Reset's authored endpoint), only the floor applies (revision above the incumbent's, sequence gap ≥ 0). A non-following endpoint is never refused there, so followership is refused in exactly one place. No pre-existing check was folded: before G3, `MatchesAuthority` (`003be092`, `Program.cs` 238–251) had no epoch, tick or capture test.
- Matrix and test: the contract gains the row *Prepare out of Running while lagging*.
  - OW-2 `AReturningConsumerAdoptsTheCurrentEpochAndItsNewestRead` carries the positive leg. Precondition, newly asserted: the Pause endpoint's tick is after the adopted read's. The consumer adopts `newest`, then accepts the real Pause Prepare and Commit.
  - New control: the same Pause Prepare with its endpoint captured one nanosecond before the adopted read is refused with "Animation playback Prepare changes the committed timed endpoint.". A precondition asserts that the re-encoded endpoint keeps its length, so only the capture differs.
  - The completion leg of the same rule is `WorkerHostStartupTests` (the regressed-capture completion refusal).

**Deviation 4: the slot writer checks no publication order; case 1 applies.** The reader's admission is the one validation boundary.
- Does the reader catch an out-of-order write? Yes, every write that could regress what is drawn. A write whose publication is not after the last adopted is never offered (`newest(offeredPublication)`), and the managed admission makes it `Superseded` if offered.
  - Suppose a write is out of order only with respect to a newer read that was overwritten before any Service turn. To this consumer that write cannot be told apart from an in-order one. It is a genuine committed read, later than everything the consumer drew, and `StagePhysicalPublication` and `ValidateInstalledRead` still check it (its tick must advance past the adopted endpoint).
  - The publication identities have one source, the managed `WorkshopPhysicalPublisher.Encode` (`checked(_sequence + 1)`). The Simulation `worker.ts` `publish` writes each one synchronously, in call order. A writer check would therefore restate the producer's counter as a second rule.
- Fixtures: none depends on a zero identity reaching admission.
  - The zero-identity fixtures exercise only the Simulation worker's pose ring and main-thread egress, with no Animation reader attached: `pose-ring.test.ts` (lines 46–114) and `workshop-observation.test.ts` (line 622).
  - A zero publication could never be offered anyway, since the reader starts at `offeredPublication = 0n` and offers only a later publication.
  - The fixtures that do reach a reader or admission carry real identities: `committed-read-slot.test.ts` `identity(n)`, the native OW-2 and OW-8 harness reads, and the `event-worker-harness.ts` rows taken from managed output.
  - The removed writer check therefore stays removed on the reader basis, not on account of the fixtures.

**Deviation 6: the D6 egress case fails on the old route.** By reading:
- Before G1, `scheduleControl` pushed every control, whatever its recipient, onto `egress` (`003be092` `worker.ts` 298–304), under a cap of 4 queued controls.
- `flushEgress` then stopped a control item at `if (readInFlight) return;` (`worker.ts` 221–225). An Animation-bound Prepare or Commit therefore waited behind an unreceipted browser read.
- In `committed-read-slot.test.ts` "controls reach the Animation port at once and the main thread in order after the read receipt", `publish()` puts a read in flight. The test asserts that the flight is unreceipted, sends two Animation-bound controls, and asserts at line 127 that the port carries two more `scheduleControl` messages.
  - On the old route that delta is 0, so the assertion fails.
  - Had the Animation controls been routed directly with the old cap kept, the loop at line 130 (six browser-bound controls, eight queued in all) would have thrown "Schedule drain capacity exceeded." at its fifth call.
  - Line 131 and the ordered delivery after `acknowledgeRead` cover the browser-bound half.
- The test is not strengthened, because it already fails on the old route.

**Process.** The first Anvil call for the OW-2 edit used the default workspace root (the main checkout) and was declined as invalid input. The Edit was sent in the same batch and applied, so the write landed before validation. The same diff was then validated against this worktree (allow). Every later write in this entry was validated first.

**Checks.** The test project builds with 0 warnings and 0 errors. `OneWayInstallTests` and `WorkerHostStartupTests`: 21 passed, 0 failed, 0 skipped.

## E12 Merge at the publish token and the authoritative full round

21 December 2026. The coordinator handed over the publish token after ENGINE-SENSOR-VOLUMES published (`b556498d`, receipt `9f4ca8dd`).

**Merge, the lane's only one.** `git fetch origin` and `git merge --no-commit origin/main` (`9f4ca8ddf18d9148b279ed7433f395e26498d10b`) into `c08802fd`. The merge brought ENGINE-ISLANDS-SLEEP (`f28772b1`) and ENGINE-SENSOR-VOLUMES (`b556498d`).
- Two text conflicts, both records:
  - `sprint-status.yaml`: main's published lines for sensor volumes and islands and sleep are kept; this story's line records the build.
  - `engine-stories-index.md`: main's rows 3–5 are kept; row 6 records the build.
- Files changed on both sides merged without overlap: `schemas/workshop_wire.fbs`, `RuntimeServices.cs`, `WorkshopWireTests.cs`, `WorkshopWireFlatBuffersTests.cs`, `WireConformanceTests.cs` and `IndependentResidenceGuideTests.cs`, plus `epics.md` and `deferred-work.md`.
  - In the .fbs, this lane cut `DebtObservation` to its tick, while main added the residence, sleep, drive-arrival and prismatic-phase records. They are separate hunks. The accessors are generated in the build, so no offset was written by hand.
  - In `RuntimeServices.cs`, this lane removed `ReliableStalled`, while main moved `passageSensors` into the physics scene. They are separate declarations.
- An incremental solution build of the merged tree had 0 warnings and 0 errors before the commit.
- Merge commit `50e4e10d` (parents `c08802fd` and `9f4ca8dd`). The hook ran 154/154 (output in `.tools/merge/commit-hook.log`).

**Authoritative full round on `50e4e10d`.** Script `.tools/merge/full-round.sh`; logs in `.tools/merge/round/`.
- **Environment:** HEAD `50e4e10d0b2c21f7a6e882c7f2ccdf48e5d113e5`, origin/main `9f4ca8dd`. SDK 10.0.403 with wasm-tools, Node v26.12.1. Tracked status was clean before and after.
- **Builds:** all five named binlogs (playtest, solution, web, check-staged-tests, verify-policy). The three MSBuild builds each had 0 warnings and 0 errors, and the build log holds no warning or error diagnostic.
- **Full solution run** with the deferred-browser filter:

  | Project | Passed |
  |---|---|
  | CuriousContraptions.tests | 8781 |
  | E2eRunner.Tests | 375 |
  | BundleElements.Tests | 335 |
  | Coverage.Tests | 135 |
  | WorkerAotGuard.Tests | 17 |

  That is 9643 tests: 0 failed, 0 skipped. No blame-hang tripped, and the hang timeout was not raised.
- **Registration check:** 1063 passed (653, 97, 209, 87 and 17), 0 failed, 0 skipped.
- **Maintainability:** PASS, with 0 violations.
- **`git diff --check origin/main`:** clean.

The candidate is `50e4e10d`. The merge needed no fixes, so the candidate is the merge commit itself. Fresh blind and informed reviews follow. Nothing is pushed.

## E13 Review repairs (candidate `eba9c633`)

21 December 2026. Both fresh reviews of `50e4e10d` failed. The blind review raised B1 and B2 (Medium) and three notes; the informed review raised F1 to F3 (Low) and one observation. Each ruling below was decided 21 Dec 2026 by the coordinator under owner delegation. Every item is repaired in `eba9c633` (hook 154/154).

**B1, a cadence change froze presentation.**
- The defect: both consumers floored the next installation's pulses with `max(last ordinal, First − 1)`. Ordinals counted at different rates are not comparable, so after a change to a lower rate a consumer froze for t × (old/new − 1). For example, 120 → 30 Hz at t = 100 s froze it for 300 s.
- The repair: one rule, `WorkshopPulse.InstalledFloor` (exposed as `ISchedulingServices.InstalledFloor`). The floor passes between rates as master time: it is the pulse due at the later of the installation and the deadline of the last pulse applied, at the rate it was applied at.
  - The Animation worker's `CommitSchedule` and the browser client's `CommitSchedule` each call it before replacing `_schedule`.
  - At an unchanged rate it equals the old floor, because the pulse due at a pulse's own deadline is that pulse.
- Tests in `OneWayInstallTests`:
  - `AnInstalledFloorPassesBetweenRatesAsMasterTime` (120 → 30, 60 → 60, 30 → 120). The last pulse is applied at t ≈ 100 s, after an installation 50 ms earlier. The next pulse must fall strictly after the last applied moment, so no moment is applied twice. It must also fall within one new-rate period, rounded up to a whole nanosecond by `Deadline`. At the unchanged rate the floor is the applied ordinal.
  - `ACadenceChangePresentsItsNextFrameWithinOneNewPeriod` drives the production browser client through the same three cadence pairs. It presents a frame at the first cadence at t ≈ 100 s, applies `ConfigureCadence`, and then expects the Configure endpoint to present within one new-rate period plus one 20 ms harness frame step.
  - By reading, the old floor fails the lower-rate case. The frame presented at 120 Hz leaves the floor at about 12,000, and 30 Hz reaches that ordinal only at t ≈ 400 s, so no frame is presented within the 3 frames allowed.
- The Animation worker's own Service turn leaves through JSImports the test process cannot run (the `BalloonArtTests` boundary). Its floor is the same function, so the rule test covers it, and the call site was checked by reading.

**B2, the slot's odd and torn sequences were untested.** Two new cases in `committed-read-slot.test.ts` drive the shipped Simulation and Animation workers through the slot buffer posted on the port. The Animation worker's reader is the compiled `committed-read-slot.js`.
- **Odd sequence:** the sequence is left odd, so the Service turn offers no read. Control: once the sequence is even again, the read is offered.
- **Overtaken copy:** `Atomics.load` is wrapped for that one turn. On the reader's second sequence load (its re-check after the copy) a writer completes another store, so the copy is refused. A precondition asserts exactly two sequence loads. Control: the next turn copies the read.

**Blind note, `MatchesAuthority`.** A Prepare out of Running whose endpoint does not follow the adopted read had lost its revision upper bound.
- The bound is restored inside the same computation. Ticks are counted to the endpoint when it follows; otherwise they are counted to the Run's tick limit, the most the world can have committed. The second branch that returned only the floor is deleted.
- New test `AResetOutOfALaggedRunKeepsItsAuthorityBound`:
  - A Reset out of a lagged Run names an authored endpoint that does not follow the adopted read.
  - That Prepare is refused with "Animation Prepare authority contradicts its committed command and observed progress." when its revision exceeds the owner revision plus the ticks to the limit plus the sequence gap plus 2.
  - Control: the real Reset is accepted and commits.
  - By reading, the old branch (`return gap >= 0`) accepted the overreaching revision.

**Blind note, retirement scope (`workshop-client.ts` 247).** Accepted as built. After qualification, any failure in handling Animation output retires that consumer and records one Presentation fault. That covers `onerror`, the failure envelope, a main-thread validation refusal, and a throw from the managed callback. The pending animation lease is never released, so declared animation stops, as intended. D7 and transport §2 say exactly this.

**Blind note, the dead port.** Accepted, because memory stays bounded: the slot holds one read and a closed port drops its messages. Transport §2 says so.

**Informed observation.** The in-order paths now assert `Adopted`: `WorkshopIntegrationHarness.ForwardAnimationRead`, and the three discarded admissions in `WorkerHostStartupTests` (the intercept's in-order delivery, the first read and the resumed read).

**F1 to F3.**
- F1: `BrowserWorkshopClient` now refuses with "Acknowledgement preceded its schedule Commit."
- F2: transport §2 lists "schedule control" only.
- F3:
  - Transport §2 states D7.
  - Transport §4 scopes `Faulted` to a crash of the worker that owns the session; a crashed Animation worker is retired alone.
  - `architecture-and-isolation.md` now says reads travel in the latest-read slot (interim until ENGINE-WIRE-ABI). The port carries `Prepare`, `Commit` and `Abort`, the slot buffer when it is attached or grows, and the event ring.

**Affected suites before the commit.**
- Solution build: 0 warnings, 0 errors.
- `OneWayInstallTests`, `WorkerHostStartupTests`, `WorkshopIntegrationHarnessTests`, `WorkshopObservationTests` and `WorkshopActivationAnimationTests`: 301 passed, 0 failed, 0 skipped. The 7 new cases were confirmed by a filtered run.
- `committed-read-slot.test.js`: 7 of 7 pass.

**Full round on `eba9c633`.** Script `.tools/merge/full-round.sh` with `ROUND_OUT=.tools/review/round`.
- **Environment:** HEAD `eba9c633da0e1ccaa903c1f70699b3a688412d75`, origin/main `9f4ca8dd`. SDK 10.0.403, Node v26.12.1. Tracked status was clean before and after.
- **Builds:** five binlogs. The three MSBuild builds each had 0 warnings and 0 errors, and the build log holds no warning or error diagnostic.
- **Tests:**

  | Project | Passed |
  |---|---|
  | CuriousContraptions.tests | 8788 |
  | E2eRunner.Tests | 375 |
  | BundleElements.Tests | 335 |
  | Coverage.Tests | 135 |
  | WorkerAotGuard.Tests | 17 |

  That is 9650 tests: 0 failed, 0 skipped. No blame-hang tripped.
- **Registration:** 1063 passed, 0 failed, 0 skipped.
- **Maintainability:** PASS, 0 violations.
- **`git diff --check origin/main`:** clean.
- After `git fetch`, origin/main is still `9f4ca8dd`, so no second merge is needed. Nothing is pushed.

## E14 Re-review repair: carry the applied moment (candidate `70139892`)

21 December 2026. The informed re-review passed and granted SnapshotApproval on `c1e90b67`. The blind re-review confirmed one Low finding, so that approval lapsed with this code change.

**Finding.** Two cadence changes with no evaluation between them could re-apply a moment. The consumer's floor state held a converted ordinal (the Animation worker's `_lastOrdinal`), so the second conversion started from that ordinal rather than from the moment actually applied.

**Ruling.** Decided 21 Dec 2026 by the coordinator under owner delegation. The floor state is the master time of the last applied moment itself, not a converted ordinal.

**Repair in `70139892`** (hook 154/154):
- `InstalledFloor(rate, installedAt, appliedAt)` is `Due(rate, max(installedAt, appliedAt))`. The ordinal-carrying input is deleted, leaving one rule with one form.
- The Animation worker carries `_appliedMoment`: the master time of the last moment it applied, either an evaluated pulse's deadline or a started control's time.
  - The control's start counts because the animation batch refuses a frame before an admitted control ("Frame precedes an admitted animation control."). The existing in-install skip after a control start now carries across a Commit as a moment.
  - `_lastApplied` keeps its own meaning (the pulse moment written into each output), so the output fields are unchanged.
  - The Abort skip stays an in-install rule: it skips pulses without applying anything.
- The browser client's moment is `_frameMaster`, the deadline of the last presented frame, which it already kept. No second field was added.
- Each consumer's `CommitSchedule` derives `_lastOrdinal` / `_lastPresentation` from its moment.

**Test.** New: `OneWayInstallTests.TwoCadenceChangesWithNothingAppliedBetweenNeverRepeatAMoment`.
- The last applied moment is pulse 1201 at 120 Hz. A precondition asserts it is off the 30 Hz grid.
- Two installations lag it, 120 → 30, then 30 → 120, with nothing applied between.
- After each change the next pulse falls strictly after the applied moment. The 120 Hz floor is exactly 1201.
- The rate-pair tests are kept, on the new signature.

**Affected suites.**
- Solution build: 0 warnings, 0 errors.
- `OneWayInstallTests`, `WorkerHostStartupTests`, `WorkshopIntegrationHarnessTests`, `WorkshopObservationTests`, `WorkshopActivationAnimationTests`, `DeclaredPresentationTests` and `MechanicalLinkPresentationTests`: 437 passed, 0 failed, 0 skipped.

**Full round on `70139892`.** Script `.tools/merge/full-round.sh` with `ROUND_OUT=.tools/review2/round`.
- **Environment:** HEAD `70139892efed5566e8043192c65a2ac2c19b29af`, origin/main `9f4ca8dd`. SDK 10.0.403, Node v26.12.1. Tracked status was clean before and after.
- **Builds:** five binlogs. The three MSBuild builds each had 0 warnings and 0 errors, and the build log holds no warning or error diagnostic.
- **Tests:**

  | Project | Passed |
  |---|---|
  | CuriousContraptions.tests | 8789 |
  | E2eRunner.Tests | 375 |
  | BundleElements.Tests | 335 |
  | Coverage.Tests | 135 |
  | WorkerAotGuard.Tests | 17 |

  That is 9651 tests: 0 failed, 0 skipped.
- **Registration:**

  | Project | Passed |
  |---|---|
  | CuriousContraptions.tests | 653 |
  | E2eRunner.Tests | 97 |
  | BundleElements.Tests | 209 |
  | Coverage.Tests | 87 |
  | WorkerAotGuard.Tests | 17 |

  That is 1063 tests: 0 failed, 0 skipped.
- **Maintainability:** PASS, 0 violations.
- **`git diff --check origin/main`:** clean.
- After `git fetch`, origin/main is still `9f4ca8dd`. Nothing is pushed.

## E15 Comment correction (candidate `cc2441ab`)

21 December 2026. The blind recheck passed on `70139892` and confirmed one inaccurate comment, treated as a Low under the repair policy.

- **Finding.** The doc comment on `TwoCadenceChangesWithNothingAppliedBetweenNeverRepeatAMoment` said the animation batch refuses a repeated moment and the worker would crash. `AnimationBatch.Advance` refuses only an earlier moment and accepts an equal one. Under the old floor, the effect was a duplicated cosmetic sample.
- **Repair in `cc2441ab`.** Comment-only: the two comment lines now state the duplicated cosmetic sample. Hook 154/154.
- **Proof reuse.** Under the AGENTS.md reuse clause, the full round on `70139892` (E14: 9,651/0/0, registration 1,063/0/0) stands as proof for `cc2441ab`.
  - `git diff 70139892..cc2441ab -- '*.cs'` changes only `CuriousContraptions.tests/OneWayInstallTests.cs`: two `///` comment lines out, two in.
  - Building the test project gave 0 warnings and 0 errors.
- Nothing is pushed.

## E16 Production comment correction (candidate `8f47eb48`)

21 December 2026. The informed reviewer found the same false claim in production code, in the comment on `_appliedMoment` in `CuriousContraptions.Animation.Worker/Program.cs`.

- **Finding.** The comment said the animation batch "refuses any later evaluation at or before it". `AnimationBatch.Advance` refuses only an earlier moment and accepts an equal one.
- **Repair in `8f47eb48`.** Comment-only, worded as the coordinator gave it: the animation batch refuses an evaluation before the applied moment and would re-emit one at it as a duplicated cosmetic sample, so each Commit derives its pulse floor from it. Hook 154/154.
- **Sweep.** I grepped the lane diff (`origin/main..HEAD`) for refuse, crash, monotone, "at or before", repeat, twice, duplicate and re-apply wording. No other comment or doc claims that an equal moment is refused or crashes. The remaining hits name applying a moment twice as the defect, or describe unrelated refusals.
- **Proof reuse.** Under the AGENTS.md reuse clause, the full round on `70139892` (E14: 9,651/0/0, registration 1,063/0/0) stands as proof for `8f47eb48`.
  - `git diff 70139892..8f47eb48 -- '*.cs'` changes only comment lines: one `//` line out and two in (`Program.cs`), plus E15's two `///` lines (`OneWayInstallTests.cs`).
  - Building the Animation worker project gave 0 warnings and 0 errors.
- Nothing is pushed.

## E17 Publication receipt (21 December 2026)

- **Approval.** SnapshotApproval on `a1846ffb1f49f4fbca859342433f3c7d55f3f17c` from the informed reviewer's pass 5. The blind re-review passed code candidate `70139892`, and the informed reviewer confirmed that the later changes (`cc2441ab`, `8f47eb48`) are comment-only. The proof is the full round on `70139892` (E14: 9,651/0/0, registration 1,063/0/0).
- **Before.** `git ls-remote origin main`: `9f4ca8ddf18d9148b279ed7433f395e26498d10b	refs/heads/main`.
- **Ancestry.** `git merge-base --is-ancestor 9f4ca8ddf18d9148b279ed7433f395e26498d10b a1846ffb1f49f4fbca859342433f3c7d55f3f17c`: exit 0.
- **Push.** At 2026-12-20T23:51:50Z (21 December 2026 local), ran `git push origin a1846ffb1f49f4fbca859342433f3c7d55f3f17c:refs/heads/main` with the pinned toolchain on PATH, through the hooks, with no force and no `--no-verify`. Exit 0. Output:

  ```
  To https://github.com/aidanmorgan/tim.git
     9f4ca8dd..a1846ffb  a1846ffb1f49f4fbca859342433f3c7d55f3f17c -> main
  ```

- **After.** `git ls-remote origin main`: `a1846ffb1f49f4fbca859342433f3c7d55f3f17c	refs/heads/main`.
- **Unverified.** Remote build, Pages artifact and deployment (owner, 29 October).
- **Pending.** Browser qualification stays pending until the post-catalogue E2E phase. That includes the clock-master cases and the first-frame Balloon and Battery cases (CAT-003's first committed sample).
- **Status.** Epics story, sprint status and engine stories index row 6 are set to Done. The TODO's next outcome is ENGINE-SUPPLY-DEMAND.
