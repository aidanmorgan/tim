---
title: 'Physics commits alone (ENGINE-ONE-WAY-INSTALL)'
type: 'refactor'
created: '2026-12-20'
status: 'in-review'
baseline_revision: '003be09274fd0accdd68b04f7f4d1b6634df6dc0'
review_loop_iteration: 0
followup_review_recommended: false
context:
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/_bmad/custom/project-engineering-contract.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
  - '{project-root}/docs/design/worker-transport-and-lifecycle.md'
  - '{project-root}/docs/design/architecture-and-isolation.md'
  - '{project-root}/docs/design/animation-and-rendering.md'
warnings: []
deferred: []
---

<a id="one-way-install-planning-record"></a>
## Planning record

- **Planned 20 December 2026** by the planning agent the coordinator launched, in worktree `lane-one-way-install`, branch `engine-one-way-install`, at origin/main `20a1f40f`. Source: [epics.md, Story ENGINE-ONE-WAY-INSTALL](../planning-artifacts/epics.md#story-engine-one-way-install-physics-commits-alone). Its *Outcome*, *Contract*, *Acceptance* and *Deletes* are this contract's; acceptance is split into rows OW-1 to OW-8, one test each. [Engine stories index](../../docs/planning/elements/readiness/engine-stories-index.md), order 6, rulings C13 and C35. Carry-forward: [`deferred-work.md#first-committed-sample`](deferred-work.md#first-committed-sample) is closed by OW-4; no other entry touches these paths.
- **Authority.** docs/design governs: [worker transport §2](../../docs/design/worker-transport-and-lifecycle.md#wire-and-admission) and §7, [architecture rule 5 and the context table](../../docs/design/architecture-and-isolation.md#target-invariants). The story's *Present today* line references are stale: the receipt wait lives in `CuriousContraptions.Core/WorkshopScheduleInstallation.cs`, not `Program.Schedule.cs`. The story's planning note records this, the lag-report reading (D4) and the harness reading (D11).
- **Review tier: engine** (worker transport, Core scheduling, wire schema, TypeScript glue, shared presentation). The capability probe is below, done by the planner from the current checkout, each claim cited by symbol.
- **Planning audit, 20 December 2026: Fail.** An independent auditor confirmed ten findings (F1–F10), and the coordinator accepted every finding and its repair. This revision applies all of them. Status stays `draft` until the re-audit passes; the coordinator then sets `ready-for-dev`. Evidence for the re-audit against [element-free-engine-review §2](../../_bmad/custom/element-free-engine-review.md): eight answers, IDed acceptance with planned tests, no open required-now decision, no cut or waiver.
- **Planning re-audit, 20 December 2026: Pass** on `c8750554` (independent auditor). The coordinator set `ready-for-dev`; implementation proceeds in the same worktree ([run log](run-logs/spec-engine-one-way-install.md)).
- **Code anchors** are symbols on `20a1f40f`; line numbers are hints only.

<intent-contract>

## Intent

**Problem:** Every install (Construct and Configure, Run, Pause, Resume, Step, Reset, completion) sends Prepare and waits up to 250 ms for Prepared receipts from the browser and the Animation worker, then commits and waits again for Applied and, for Step, Completed and Reset, for a browser Presented receipt; a late receipt after the physical commit retires the session. Between installs, a committed read the main thread has not receipted for 500 ms stops the run with `ReliableStalled`, every committed read is copied and posted to the Animation port with no coalescing, and an Animation worker failure terminates the whole session. On construction and Reset a presentation binding driven by committed state first draws its zero-input value (CAT-003's Balloon envelope at 0.0625 m against a 0.18–0.5 m collider).

**Approach:** Physics commits alone. Prepare, Commit and Abort stay as one-way controls; no receipt kind remains and nothing flows from a presentation consumer back to the simulation. The read stall is deleted; the main thread's read flight stays as egress flow control only. The Animation worker reads committed state from a one-way latest-read slot in shared memory and adopts the newest epoch. An Animation worker failure retires only that consumer. Every installed committed-state binding is drawn from its first committed sample, computed by the one shared binding mapping.

## Boundaries & Constraints

**Always:**
- One-way ([context table](../../docs/design/architecture-and-isolation.md#target-invariants)): committed state and schedule controls flow Simulation → Animation and Simulation → main; the Animation port carries nothing toward the Simulation worker. Main → Simulation carries commands only; Main → Animation carries commands plus the cosmetic Presented wavefront acknowledgement, which is not the deleted schedule receipt. The main thread's read receipts are not a context-table channel: they are egress flow control only ([transport §2 and §3](../../docs/design/worker-transport-and-lifecycle.md#wire-and-admission)), pacing the next main-bound read, and can never delay, stop or fault a transition (D3).
- Recipients still validate every control and read they take (typed refusal of corrupt input). A recipient's failure is its own; it can never delay, abort or retire a physics transition.
- The 100 ms physical-debt stop with `Capacity` ([transport §5](../../docs/design/worker-transport-and-lifecycle.md#clocks-histories-and-performance)) is kept.
- Element-free: the slot, the admission rule and the first-sample mapping name epochs, publications, drivers, bindings and bodies, never a part.
- Tests per [testing guidance](../../docs/testing-guidance.md#float-comparison-and-effort-rules): production C# through defined interfaces (`WorkshopIntegrationHarness`, `WorkshopTickLoop`, `MachineWorld`); node harnesses only for TypeScript glue; exact equality only for identities, counts and authored values; each tolerance names its defect; no hashes; no production constant copied into a test (package values are read from the declaration under test).

**Never:**
- A receipt, credit, "taken" flag or acknowledgement from a consumer to the Simulation worker; a timeout on a consumer; a retained `ScheduleControlKind` member, wire byte or field that only receipts fed.
- A fallback, compatibility path, alias, or second rule chosen by flag or environment.
- Restarting a failed Animation worker (a new consumer needs its own bootstrap; not in this story).
- The shared pose feed for the Animation worker and generated slot layouts: ENGINE-WIRE-ABI, which replaces D5's slot.
- Browser runs, mutants, skipped tests, performance gates.

## I/O & Edge-Case Matrix

| Scenario | Input / State | Expected Output / Behavior | Error Handling |
|---|---|---|---|
| Withheld Animation consumer | Controls and reads to Animation buffered, never delivered | Every install commits at once; reads advance | No timeout exists |
| Consumer returns | Buffered controls delivered in order, then the slot | Consumer installs the newest epoch; takes only the newest read | Older read `Superseded`, discarded |
| Read before its Commit | Slot read's projection is above the last applied Commit's, or a Prepare is pending | Read `Held`, re-offered after the next control | None |
| Read from a retired install | Unadopted read of install k offered after install k+1's Commit (an ordinary Pause) | Read `Superseded`, discarded | None; it never reaches `Owns` |
| Completion while lagging | Consumer several publications behind the completed read | Completed read `Adopted` (D12) | A completed read that does not match the unconsumed autonomous Commit is refused |
| Prepare out of Running while lagging | Consumer adopted an earlier Running read; the Pause (or completion) Prepare names a later endpoint | Prepare accepted when its endpoint follows the adopted read: same epoch, and the same tick with the same timed endpoint or a later tick whose capture follows (`FollowsRunningEndpoint`) | An endpoint that does not follow (capture before the adopted read's, earlier tick, other epoch) is refused with its typed error |
| Main thread hitch | Read flight unreceipted 600 ms; browser-bound controls queue | Run advances; queue drains in order on receipt | No count cap; bounded by construction (D6) |
| Qualified Animation worker fails | `onerror` or failure envelope | Animation consumer retired; session runs; fault diagnostic recorded | Later Animation controls post nothing |
| Animation worker fails before qualification | Startup failure | `create()` fails, as today (D7) | Startup never hangs |
| Slot growth | Read larger than slot capacity | New slot buffer, geometric growth, posted once on the port | Allocation failure retires the session, as storage failure does today |
| First sample equals rest | Battery `initial_charge` 0 | First committed sample equals the rest projection | None |
| Integrated-rate binding | Driver drawn as an integrated phase | Phase starts at its origin 0 | Outside the first-sample rule (D8) |

</intent-contract>

## Code Map

### Capability probe

- **Present (symbol, exercising test):** install candidate and commit, `WorkshopScheduleInstallation.Prepare`/`Commit` (`WorkshopIntegrationHarnessTests`); one-in-flight coalesced main egress, Simulation `worker.ts` `flushEgress`/`publish` (`workshop-observation.test.ts` "authority reservation brackets coalesced reads and controls drain only earlier reads"); recipient chain admission, `WorkshopProposalAdmission.Stage` (`WorkshopObservationTests`); install-owned read check, `WorkshopSchedule.Owns` (`WorkerHostStartupTests.ManagedTerminalBarriersPreserveEarlierReadThroughEmittedEgress`); per-binding committed mapping, `WorkshopDeclaredPresentation.StageRead` (`DeclaredPresentationTests.QueuedCommittedRatesSampleTheirOwnInteriorsAndHoldAfterTheEndpoint`); MachineWorld Reset presentation, `RestoreConstructionPresentation` (`PalettePlacementTests.SpringboardResetRestoresSpanAfterCommittedImpact`); a store's initial energy, capacity × `initial_charge`, `WorkshopPhysicsCompiler.ElectricalSourceFor`, read by `WorkshopDeclaredPresentation.QuerySource` (*present, untested* at construction: OW-4 adds it); physical debt, `ExceedsPhysicalDebt` (`WorkshopTickLoopTests`).
- **Missing, delivered here** (this story owns the capability, so no split): the one-way latest-read slot (D5); `CommittedReadAdmission` (D5); `IPresentationServices.CommittedSamples` and `BrowserWorkshopClient.FirstCommittedSamples` (D8); Animation failure isolation (D7); completion admission under coalescing (D12).
- **Direct consumers that change:** listed under Files. **Open owner decisions:** none; D1–D12 decided under delegation.

### Decisions

All decided 20 Dec 2026 by the coordinator under owner delegation (engine design delegation, 3 December 2026).

- **D1 Protocol.** Keep Prepare, Commit and Abort as one-way controls; delete `Prepared`, `Applied` and `Presented`. Reason: transport §7 names exactly these three "with no physics-blocking … wait"; recipients keep their candidate, commit and abort code. `IWorkshopScheduleInstallation.Prepare` and `Commit` become synchronous (send, return); `Receive` is deleted.
- **D2 Schedule fields.** Delete `WorkshopSchedule.PriorAnimationApplied` and `PriorPresentationApplied` and their 16 wire bytes (`WorkshopScheduleWire.ScheduleBytes` 144 → 128); `FirstAnimation` and `FirstPresentation` are the first pulse after `InstalledAt` (`WorkshopPulse.FirstAfter` loses its prior parameter). Reason: only receipts fed them; each consumer keeps its own floor, `max(last ordinal, First − 1)`, since pulse ordinals are absolute.
- **D3 Read stall.** Delete `Stalled`, `DebtReason`, `StallNanoseconds`, `Oldest`, `WorkshopRejection.ReliableStalled` and the `WorkshopDebtDiagnostic` fields `Reason`, `OldestUnreceipted` and `AgeMilliseconds` (schema `DebtObservation` keeps `tick`; its only stop reason left is `Capacity`, which the stop's rejection already carries). The ledger keeps `Publish`, `Receipt` and `Idle` over two counters (retired < p ≤ published), so withheld receipts cannot grow memory. Reason: story *Deletes*; the stall bounded the queue, nothing does now; Simulation `worker.ts` already checks the receipt equals the posted flight byte for byte.
- **D4 Lag report.** Presentation lag is reported locally by the renderer, from the read's capture stamp, through the existing browser `WorkshopPresentationDiagnostic` evidence (`SelectedAt` against the `Latest` mapped capture). No wire field. Reason: [transport §2](../../docs/design/worker-transport-and-lifecycle.md#wire-and-admission) "report presentation lag locally" governs the story's "reported on the read".
- **D5 Latest-only Animation reads.** A one-way latest-read slot in a `SharedArrayBuffer` (`committed-read-slot.ts`): Simulation writes the newest committed read under a whole-word seqlock; the Animation worker copies it in its Service turn. No per-read message. Reads already carry their install's projection (`WorkshopCommandExecutor.Populate`), and the projection strictly increases on every Prepare (`Program.Schedule.cs` `Installation.Prepare`, checked by `WorkshopProposalAdmission.Stage`), so it is the per-install epoch; the world generation advances only on Configure and Reset. Animation keeps the projection of its last applied Commit, and its `CommittedRead` returns `CommittedReadAdmission { Adopted, Held, Superseded }`: `Superseded` when the read's projection is below the applied projection or its publication is not after the last adopted one; `Held` when its projection is above the applied projection or a Prepare is pending (re-offered after the next control); otherwise `Adopted`, after the existing `ValidateInstalledRead` checks. A retired install's read is therefore discarded before `Owns` could refuse it. Reason: the context table forbids any Animation → Simulation credit; only a shared slot bounds the queue one-way. Interim layout, replaced by ENGINE-WIRE-ABI's shared feed (story: "until `ENGINE-WIRE-ABI` moves the animation worker onto the shared feed").
- **D6 Egress.** Animation-bound controls post on the port at once, never behind the browser read flight. Browser-bound controls stay ordered in the shared egress with reads and acknowledgements; the literal `queuedScheduleControls >= 4` cap is deleted. Reason: with no receipt wait one install already queues several controls, so the cap would turn a main-thread hitch into a session fault; the queue is bounded by construction, because installs need commands, whose acknowledgement reservations are capped at two, plus one autonomous completion per Run.
- **D7 Failure isolation.** After qualification, any failure in handling Animation output retires only that consumer in `workshop-client.ts`: the worker's `onerror`, its failure envelope, a main-thread validation refusal of its output, or a throw from the managed output callback. Retirement terminates the worker, records one `WorkshopFaultDiagnostic` with `FaultSite.Presentation` and keeps the session; `animationControl` then posts nothing. The client's pending animation lease is never released, so declared animation stops, as intended. The Simulation side keeps writing the slot and posting to the dead port; memory stays bounded (one slot read; a closed port drops its messages). The Simulation worker's Animation port has no inbound handler. The diagnostic keeps the `Fault` kind on purpose: a crashed consumer is still a defect that the browser phase's close checks must flag, although the session keeps running. A failure before qualification still fails `create()`, as today, so startup never waits on a worker that will not qualify (the `workshop-client.ts` startup path and `BrowserWorkshopClient`'s create wait). Reason: OW-3; declared animation stops, pose rendering continues; no restart (Never).
- **D8 First committed sample.** `IPresentationServices.CommittedSamples(ICompiledScene, WorkshopRead)` returns each committed-state binding's value from the one `StageRead` mapping (event-driven and integrated-rate bindings excluded: the first has no committed state, the second draws a phase whose origin is 0). Used by (a) `WorkshopDeclaredPresentation`, whose Follow tracks start at it instead of `PresentationDriverRules.InitialValue`; (b) `BrowserWorkshopClient`, which computes it at each authored install's Commit (`WorkshopSchedule.IsAuthored`: Configure, which Construct uses, and Reset) and exposes `FirstCommittedSamples(GpuBodyId)`; (c) `MachineWorld`, which applies them with `ApplyDeclaredProperty` after the Construct and Reset deliveries, while `MachinePart`'s installed staging and the `_restoreAuthored` replay no longer write committed writers. Reason: story *Contract*; one mapping, one writer method.
- **D9 Authoring staging.** A part with no installed endpoint (`EnsureConstructed`/`PreparePreview` palette and guidance previews, `ValidateArtwork`, a resize drag's newly selected binding before its Construct) keeps the declared rest projection. Reason: no committed state exists there; it is authoring art, never a consumer's draw, and OW-4 proves an installed part never draws it. `PumpDeclaredVisibility`'s `InitialValue` is not drawn (the visibility kind applies only `Visible`) and is unchanged.
- **D10 Second package.** OW-4 runs on Balloon (CAT-003, `CommittedGasRadius`) and Battery (`CommittedCharge`, default `initial_charge` 1, so its marks are lit at construction while the zero-input draws them unlit). Reason: the story names "a declared body"; Batch M's "two packages" proposal is met with two drivers; Cannon cannot discriminate (its store starts at 0).
- **D11 Harness.** The story's "withheld in a node harness" rows (OW-1, OW-2) run in the native `WorkshopIntegrationHarness`, which runs the production scheduler and the real Animation worker assembly (`WorkerHostStartupTests.AnimationHost`); node harnesses prove the TypeScript slot and failure isolation (OW-3, OW-6, OW-7). Reason: [testing guidance](../../docs/testing-guidance.md) prefers production C# through defined interfaces; a node harness would stub the managed scheduler under test. OW-8 runs in the native harness too.
- **D12 Completion under coalescing.** `CorePresentationServices.StagePhysicalPublication` admits a completed read when its publication is after the last adopted one and it matches the endpoint of the unconsumed autonomous Commit (revision and timed endpoint, as today); the rule that a completed publication is exactly cursor + 1 is deleted. Reason: a coalescing consumer lags several publications, so contiguity would fault it at every completion; OW-8.

### Deletes (forward-only; no fallback, shim, alias or second path)

- `WorkshopScheduleInstallation`: `ReceiptSlot`, `Retirement` and `Drain`, the receipt and presentation state, `ReceiptLimit` (250 ms) and its waits, `Receive`, `ReceiveSlot`, `RequireEligiblePulse`, the Applied and Presented awaits and the post-commit retirement path; `Retire` only aborts an uncommitted candidate.
- `ScheduleControlKind.Prepared`, `Applied`, `Presented`; `ScheduleControlHeader.ValidateReceipt` and the receipt route of `Validate`; `WorkshopSchedule.RequiresPresentation`; `WorkshopScheduleWire.ResultBytes` and its `PayloadBytes` arm; D2's fields and bytes.
- `Program.ScheduleResult` (JSExport) and the receipt role; Simulation `worker.ts` inbound `scheduleControl` (browser envelope and Animation port `onmessage`); the per-read `committedRead` post; `queuedScheduleControls`.
- Animation worker: `Respond`, the receipt sender of `ReceiveScheduleControl`, the `control` JS import.
- Browser: `SendScheduleResult`, `_awaitingPresented`, `_lastPresentationApplied`, `CommittedInstallation.Presentation`, `AcknowledgementOwner.AwaitingPresentation` and the `owesOwnPresentation` rule, the presentation-owed cursor case in `ReceiveRead`; `IWorkshopBrowserTransport.ScheduleResult`, `JsScheduleResult`, `workshop-client.ts` `scheduleResult`; `fail(client)` on Animation failure.
- D3's ledger members, enum value and diagnostic fields; the stall arm of `RunLoopHost.DebtExceeded`; the hand copy `ReliableStalled: 13` in `tools/e2e/workshop-driver.ts`.
- `StagePhysicalPublication`'s contiguous-completion rule (a completed publication is exactly cursor + 1), replaced by D12.
- `MachinePart.InitialSample` on installed staging; the Follow track's `InitialValue` start.

### Files (owned scope)

- **Core and abstractions:** `CuriousContraptions.Core/WorkshopScheduleInstallation.cs`, `CoreSchedulingServices.cs`, `CorePresentationServices.cs` (`StagePhysicalPublication` completion rule, D12); `CuriousContraptions.Abstractions/SchedulingServices.cs`, `ScheduleValues.cs`, `CommandServices.cs` (`IReliableReadLedger`, `ReliableStalled` uses), `RuntimeServices.cs` (enum), `RuntimeDiagnostics.cs` (`WorkshopDebtDiagnostic`), `WorkerServices.cs` (`DebtExceeded`), `PresentationServices.cs` (`CommittedSamples`, `CommittedReadAdmission`).
- **engine/gpu:** `WorkshopSchedule.cs` (`Validate`, `Create`, wire), `WorkshopCadence.cs` (`WorkshopPulse.FirstAfter`), `WorkshopReliableReadLedger.cs`, `WorkshopSimulation.cs` (`StopSimulation` reason set), `WorkshopWireFlatBuffers.Observation.cs`, `WorkshopObservationProjection.cs` (debt projection), `WorkshopDeclaredPresentation.cs`, `BrowserWorkshopClient.cs`, `BrowserWorkshopClient.Schedule.cs`, `BrowserWorkshopClient.DeclaredPresentation.cs`, `BrowserWorkshopClient.Ui.cs` (`_lastPresentationApplied`), `IWorkshopClient.cs` (transport seam).
- **engine:** `MachinePart.cs` (`StageParameters` callers, `StageInstalledPresentation`), `MachineWorld.Gpu.cs` (`InstallConstructionPresentation`, `RestoreConstructionPresentation`).
- **Workers:** `CuriousContraptions.Simulation/Program.cs` (`DebtExceeded` keeps `ExceedsPhysicalDebt` only, `StopForDebt`), `Program.Schedule.cs`; `CuriousContraptions.Animation.Worker/Program.cs`.
- **Schema:** `schemas/workshop_wire.fbs` (`DebtObservation`) and the regenerated C# and TypeScript.
- **TypeScript:** `CuriousContraptions.Simulation/wwwroot/worker.ts`, `CuriousContraptions.Animation.Worker/wwwroot/worker.ts`, `CuriousContraptions.web/wwwroot/workshop-client.ts`, `workshop-observation.ts` (enum mirror, `DebtDiagnostic`), new `committed-read-slot.ts`; `tools/runtime/worker-contracts.ts`; `tools/runtime/RuntimeTypeScript.targets` if it lists sources; `tools/e2e/workshop-driver.ts` (debt-line reader and its `ReliableStalled: 13` copy).
- **Tests:** new `CuriousContraptions.tests/OneWayInstallTests.cs`; `WorkshopIntegrationHarness.cs` (no receipts; withhold hooks), `WorkshopIntegrationHarnessTests.cs`, `WorkshopObservationTests.cs`, `WorkshopActivationAnimationTests.cs` (`NativeClient` transport), `WorkshopWireTests.cs`, `TypedTransportCommandTests.cs`, `WorkshopTickLoopTests.cs`, `WorkerHostStartupTests.cs` (`AnimationHost` binding), `WorkshopSimulationTests.cs` (`ReliableStalled` row), `WireConformanceTests.cs`, `MechanicalLinkPresentationTests.cs` and `MechanicalLinkSchedulingTests.cs` (`FirstAfter`), `PalettePlacementTests.cs` (receipt use), `BalloonArtTests.cs`; new `tools/runtime/committed-read-slot.test.ts`; `tools/runtime/workshop-client-lifecycle.test.ts`, `event-worker-harness.ts`, `workshop-animation-output.test.ts`, `workshop-animation-clock.test.ts`; `tools/workshop-close-findings.test.ts` (stall line); `tools/e2e/clock-master.test.ts` (the `ReliableStalled` case rewritten to the new behaviour; it stays in the browser deferral).

### Element-free design answers

1. **Behaviour:** physics transitions never wait for or fault on presentation; latest-only Animation reads; consumer failure isolated; first committed sample on construction and Reset. Retained: recipient validation, Run/Reset authored state, the 100 ms physical-debt stop.
2. **Reusable:** one-way controls; a latest-value slot (bytes, sequence); `CommittedReadAdmission`; the per-binding committed mapping (driver → value), whose domain is every committed-state driver.
3. **Declared:** nothing new; packages keep their bindings.
4. **Execution:** command → candidate → Prepare sent → commit → Commit sent → consumers adopt; read → slot → admission → evaluator; install Commit → `CommittedSamples` → `MachineWorld` writes.
5. **Owners:** Simulation owns commits; each consumer owns its adoption and lag; `MachineWorld` is the sole writer of drawn properties; Reset restores authored state, then its first committed sample.
6. **Generality:** two drivers (gas radius, charge) with variations (three radii; charge 1 and 0.6, control 0); every transition kind in OW-1; all three admission outcomes.
7. **Deleted:** the Deletes list.
8. **Uncertain:** none required now; D5's layout is converted by ENGINE-WIRE-ABI.

### Overlap with the active lanes

- **ENGINE-ISLANDS-SLEEP** (publishes first): `WorkshopWireTests.cs` (its hunks at about 1182–1575 sit near our schedule wire cases at about 256–383 and 1700–1780); `sprint-status.yaml` (its line sits directly above ours: an adjacent-line conflict on merge); `TODO.md`, `epics.md` and engine-stories-index rows 5 and 6; and one production file, `CuriousContraptions.Core/RuntimeSources.props`, which islands-sleep edits and this slice edits only if it adds or removes a Core source (none planned).
- **ENGINE-SENSOR-VOLUMES** (publishes first): `schemas/workshop_wire.fbs` and the regenerated C# and TypeScript (D3 edits `DebtObservation` only), `WireConformanceTests.cs`; `epics.md`, the index (row 4), `TODO.md`, `sprint-status.yaml`.
- Both resolve at the one merge of main at dispatch; re-check this file list against the published names then.

## Tasks & Acceptance

**Execution (staged; each group compiles and its tests pass before the next):**

- **G1 Installs without receipts (D1, D2, D6).** `WorkshopScheduleInstallation`, `ScheduleValues.cs`, `SchedulingServices.cs`, `WorkshopSchedule.cs`, `WorkshopCadence.cs`, `Program.Schedule.cs`, Animation `Program.cs` (no `Respond`), `BrowserWorkshopClient*` (no results, no Presented ownership), `IWorkshopClient.cs`, `workshop-client.ts`, Simulation `worker.ts` routing (Animation controls direct; no inbound control; cap deleted); harness and tests. Proves OW-1.
- **G2 Read stall deleted (D3, D4).** Ledger, enum, diagnostic, schema, projections, TypeScript mirrors, `Program.cs` debt; tests. Proves OW-5.
- **G3 Latest-only Animation feed (D5).** `committed-read-slot.ts`, both `worker.ts` files, Animation `CommittedRead` admission, the `StagePhysicalPublication` completion rule (D12), `AnimationHost` binding; tests. Proves OW-2, OW-6, OW-7, OW-8.
- **G4 Failure isolation (D7).** `workshop-client.ts`, the Simulation `worker.ts` port handler; node test. Proves OW-3.
- **G5 First committed sample (D8–D10).** `PresentationServices.cs`, `CorePresentationServices.cs`, `WorkshopDeclaredPresentation.cs`, `BrowserWorkshopClient.DeclaredPresentation.cs`, `MachinePart.cs`, `MachineWorld.Gpu.cs`, `BalloonArtTests.cs`; tests. Proves OW-4.

**Acceptance Criteria** ([story acceptance](../planning-artifacts/epics.md#story-engine-one-way-install-physics-commits-alone), split):

- **OW-1** Given the Animation consumer withheld (its controls and reads buffered by the harness, never delivered), when Run, Pause, Step, Resume, autonomous completion and Reset are issued, then each returns `Applied`, the projection strictly increases with every committed install, the world generation advances on Configure and Reset only and holds across Run, Pause, Step, Resume and completion, and the committed tick advances during Run; no install waits on any consumer.
- **OW-2** Given a withheld session with a Balloon and an enabled Battery, whose `enabled` run control is switched off during Run so that its terminal's `CommittedSupply` differs between an earlier read and the latest, when the buffered controls are delivered in order and the slot is offered, then the real Animation worker reports the current world generation (`EventEpoch`); admits the newest read `Adopted` and an older one `Superseded`; holds a read offered before its Commit (`Held`, then `Adopted` after the Commit); marks `Superseded`, with no fault, a stale Running read of install k offered after the Commit of install k+1 (an ordinary Pause); and draws, against independent declared values, the envelope at its compiled collider radius and the Battery terminal at its declared `From` end (supply off), where the stale read would draw its `To` end.
- **OW-3** Given a running session, when the Animation worker posts a failure envelope (second case: fires `onerror`), then the Simulation worker is not terminated, the session stays ready, reads keep reaching the managed client, one fault diagnostic is recorded, and a later `animationControl` posts nothing. Boundary: an Animation worker failure before qualification still rejects `create()` (no hang).
- **OW-4** Given Balloon (radius 0.18, 0.36 and 0.5 m) and Battery (`initial_charge` 1 and 0.6; control 0) placed through `MachineWorld`, when the Construct delivery and later the Reset delivery are installed, then before any Animation worker sample the envelope is drawn at its compiled collider radius, and each Battery mark at its declared `To` end when `initial_charge` is at least the mark's `Threshold`, else its `From` end (the store starts at capacity × `initial_charge`, `WorkshopPhysicsCompiler.ElectricalSourceFor`); at charge 0 the drawn values equal the rest projection (boundary).
- **OW-5** Given a Running session advancing on schedule, when main-thread read receipts are withheld for 600 ms of master time, then every due tick commits, no debt stop occurs and the ledger is not idle (receipts really withheld); after the receipt the ledger is idle; control: a 150 ms simulation stall still stops once with `Capacity`. Lag leg: the first presentation after a late read reports `PresentationQuality.Stale` with `Latest` naming the read's own tick and capture; a read 200 ms late, inside the clock mapping's 500 ms lifetime, has its `Latest` capture mapped at least 200 ms minus one presentation period before `SelectedAt`; a read 600 ms late, past that lifetime, has `Mapped` null (the mapping rule is unchanged).
- **OW-6** Given the shipped Simulation and Animation workers in a node harness, when Animation service is throttled for 10 s of Run at 120 Hz (1,200 publications), then no committed read is posted on the port, the reads pending for the worker number at most one, and the retained read bytes at 1 s equal those at 10 s. Inline egress case (D6): with the browser read flight unreceipted, the Prepare and Commit bound for Animation reach the port at once, while two commands' installs and an autonomous completion queue their browser-bound controls without throwing, and on the receipt every queued item reaches the main thread in its queued order.
- **OW-7** Given OW-6 at 10 s, when service resumes, then the first Service turn hands the managed host exactly one read, whose publication is the last published.
- **OW-8** Given a Run to its tick limit while the Animation consumer lags (reads held back, so it is several publications behind when completion arrives), when the completion Commit and the completed read are offered, then the completed read is `Adopted` and the consumer reaches Completed with no fault; control: a completed read whose endpoint differs from the unconsumed autonomous Commit is refused with a typed error.

### Acceptance-to-test table

| Row | Test | Defect excluded; tolerance |
|---|---|---|
| OW-1 | `OneWayInstallTests.InstallsCommitWithTheAnimationConsumerWithheld` | a renderer that never answers stops Run, Step, Reset or completion (today a 250 ms timeout); identities and ticks exact |
| OW-2 | `OneWayInstallTests.AReturningConsumerAdoptsTheCurrentEpochAndItsNewestRead` | a returning consumer stuck on an old epoch, replaying stale reads, taking a read before its Commit, crashing on a retired install's read, or refusing a Pause Prepare that follows its adopted read while accepting one that does not; Balloon radius within 0.1 mm (the defect gap is at least 117 mm), Battery channels within 1/255 (gap at least 33/255, the blue channel's 115 → 82), identities exact |
| OW-3 | `workshop-client-lifecycle.test.ts` "an Animation failure retires only the Animation consumer" | a cosmetic worker crash ending a puzzle run; message and state counts exact |
| OW-4 | `OneWayInstallTests.InstalledBindingsDrawTheirFirstCommittedSample` (theory: Balloon × 3 radii, Battery × 3 charges) | the zero-input flash after construction and Reset; tolerances as OW-2 |
| OW-5 | `WorkshopTickLoopTests.WithheldReadReceiptsLeaveTheRunAdvancing` (production `WorkshopTickLoop`, schedule and ledger) plus `WorkshopObservationTests.ALateReadReportsItsLagThroughItsCapture` (200 ms, 600 ms) | a renderer hitch ending a puzzle run; lag leg within one presentation period (a renderer reporting a stale frame as current) |
| OW-6 | `committed-read-slot.test.ts` "a throttled Animation worker holds one read" | an unbounded port queue and heap growth during a long Run, and a main-thread hitch faulting the control queue; counts, order and byte totals exact (retained bytes are counted structurally, since a garbage-collected heap reading is not deterministic) |
| OW-7 | `committed-read-slot.test.ts` "release draws the newest committed read" | a released worker replaying old reads before the newest; exact |
| OW-8 | `OneWayInstallTests.ALaggingConsumerAdoptsTheRunsCompletion` | a lagging renderer faulting when a puzzle run completes; identities exact |

**Tests deleted (behaviour removed):** the `TypedTransportCommandTests` stall cases; the Prepared, Applied and Presented receipt cases of `WorkshopObservationTests`, `WorkshopWireTests` (about 1700–1780 and the receipt route cases near 256), `WorkshopIntegrationHarnessTests` and `WorkshopActivationAnimationTests` (`SendPresented`); the `ReliableStalled` row of `WorkshopSimulationTests`; the stall line of `workshop-close-findings.test.ts` (rewritten to the new debt line). `BalloonArtTests`' 0.0625 m assertions after construction and Reset are replaced by OW-4. The implementer records each deletion and what covers it in the run log.

## Spec Change Log

- **20 December 2026, rulings after G2.** Decided 20 Dec 2026 by the coordinator under owner delegation ([run log E4](run-logs/spec-engine-one-way-install.md#e4-rulings-after-g2)).
  - OW-5 lag leg accepted as reworded above: past the clock mapping's 500 ms lifetime, `Stale` with `Latest` naming the read's own tick and capture is the local lag report. [Transport §2](../../docs/design/worker-transport-and-lifecycle.md#wire-and-admission) requires lag reported locally, not measured in milliseconds without limit. The mapping rule stays unchanged.
  - D3 gap receipts accepted: one validation, at the boundary. The Simulation `worker.ts` `acknowledgeRead` byte-matches each receipt against its posted flight, so the ledger keeps two counters with no gap check. `workshop-observation.test.ts` "worker binds the receipt to its posted flight" (Queued, ForeignSession, BlockedQueued, BlockedForeign) proves an unposted or mismatched receipt never reaches the ledger.
  - OW-5 control's `Capacity` reason accepted as held by reading `Program.cs` `StopForDebt`, plus `WorkshopSimulationTests.AFaultStopInvalidatesPendingCommitAndRetainsLastRead(Capacity)`; the WASM `RunLoopHost` is not reachable from the test project.
  - G1's Anvil lapses are recorded and non-blocking.
  - G3 to G5 proceed before the merge token; edits to `RuntimeSources.props`, `WorkshopWireTests.cs` and the .fbs stay small.
- **20 December 2026, G3 Prepare-side gap (implementer, for the coordinator's notice).** D5 and D12 cover the read side only. Without ordered reads, the Animation's Pause and completion Prepare checks refused an endpoint newer than the last adopted read. One rule closes it: for predecessor Running, the Prepare's endpoint is the adopted read or a later tick of the same epoch whose capture follows (`IPresentationServices.FollowsRunningEndpoint`), and the authority bound counts ticks from that endpoint. Regressed and foreign endpoints are still refused. Evidence: [run log E5](run-logs/spec-engine-one-way-install.md#e5-g3-latest-only-animation-feed).
- **20 December 2026, D5 reading.** The slot carries committed (Applied) reads only; an unsuccessful publication restates the committed endpoint and changes nothing drawn.
- **21 December 2026, rulings after G5.** Decided 21 Dec 2026 by the coordinator under owner delegation ([run log E11](run-logs/spec-engine-one-way-install.md#e11-rulings-after-g5)).
  - The G3 Prepare-side gap closure is accepted as the same admission rule: `FollowsRunningEndpoint` is the one computation of "this endpoint follows the adopted Running read". The matrix gains the row *Prepare out of Running while lagging*; OW-2 carries its positive leg and a not-following control.
  - The slot writer checks no publication order. The reader's admission is the one validation boundary: a publication not after the last adopted one is `Superseded`. The managed publisher is the one source of publication identities and advances them by one (`WorkshopPhysicalPublisher.Encode`).
  - The D6 egress case is justified by reading against the old `worker.ts` route; G4 and G5 reach and the remaining recorded deviations are accepted.
- **21 December 2026, review repairs.** Decided 21 Dec 2026 by the coordinator under owner delegation ([run log E13](run-logs/spec-engine-one-way-install.md#e13-review-repairs-candidate-eba9c633)).
  - A consumer's pulse floor passes between cadences as master time (`WorkshopPulse.InstalledFloor`, one rule for the Animation worker and the browser client). A cadence change therefore neither freezes a consumer nor applies a moment twice.
  - A Prepare out of Running whose endpoint does not follow the adopted read keeps its revision bound, with ticks counted to the Run's tick limit, inside the same authority computation.
  - D7 states the full retirement scope: any failure handling Animation output after qualification retires that consumer, the pending animation lease stops declared animation, and the Simulation's writes to the dead port stay bounded.
- **21 December 2026, re-review repair.** Decided 21 Dec 2026 by the coordinator under owner delegation ([run log E14](run-logs/spec-engine-one-way-install.md#e14-re-review-repair-carry-the-applied-moment-candidate-70139892)). The floor state is the master time of the last applied moment, never a converted ordinal: `InstalledFloor(rate, installedAt, appliedAt) = Due(rate, max(installedAt, appliedAt))`. The Animation worker carries the moment of its last evaluated pulse or started control; the browser client carries its last presented frame's moment.

## Review Triage Log

## Design Notes

- Slot layout (D5, interim until ENGINE-WIRE-ABI): header words sequence (odd while writing), length and publication, then the payload. The reader checks the sequence before and after its copy; a torn copy waits for the next turn. Growth posts `{ committedReadSlot: SharedArrayBuffer }` on the port, and the reader replaces its reference.
- Recipient chain validation (`WorkshopProposalAdmission.Stage`) stays: controls reach every live consumer in order, so a returning consumer reaches the newest epoch by applying them in order; only reads coalesce.

## Risks

- **Browser acknowledgement ownership.** Deleting `AwaitingPresentation` changes `CaptureAcknowledgementOwner`, cancel-target and fault-owner rules in `BrowserWorkshopClient.cs`; re-derive them from the no-Presented protocol and keep their other `WorkshopObservationTests` cases passing.
- **Read before Commit.** The slot is faster than the port; `Held` covers it, and OW-2's ordering leg fails if a path misses it.
- **First-sample timing.** `MachineWorld` applies first samples in the continuation that installs Construct or Reset presentation, before the next drawn frame; OW-4 asserts before any Animation sample.
- **Scale.** Many test files change; most changes delete receipt plumbing. Keep G1 green before G2.
- **Hand layout.** D5 adds a hand-coded TypeScript layout that ENGINE-WIRE-ABI converts (its *Depends on* already names this story).

## Verification

**Commands:**
- Incremental build of the affected projects, then the full local solution round once at the end, with `--no-build --no-restore` reuse, zero failures and `Skipped: 0` ([local test authority](../../docs/delivery-workflow.md#local-test-authority)).
- The `tools/runtime` node harnesses through their existing runner (part of the full round).
- `dotnet run --file tools/anvil/VerifyPolicy.cs -- --maintainability --project-root .` before handoff.
- [New-package registration check](../../docs/delivery-workflow.md#new-package-registration-check): the slice adds test files and changes a wire table, so it runs.

**Deferred:** browser qualification (the rewritten `clock-master.test.ts` case and first-frame Balloon and Battery cases queue for the post-catalogue E2E phase); remote build, Pages and deployment unverified (owner, 29 October).
