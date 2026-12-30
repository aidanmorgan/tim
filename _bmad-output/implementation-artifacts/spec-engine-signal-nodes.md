---
title: 'Rows of the one compiled signal network, and run length per level (ENGINE-SIGNAL-NODES, ENGINE-RUN-LENGTH)'
type: 'feature'
created: '2026-12-24'
status: 'in-review'
baseline_revision: '7a349f88 (published main, 24 December 2026)'
review_loop_iteration: 2
followup_review_recommended: true
context:
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/_bmad/custom/project-engineering-contract.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
  - '{project-root}/docs/design/sensors-controllers-and-events.md'
  - '{project-root}/docs/design/multi-domain-simulation.md'
warnings: ['oversized']
deferred: []
---

## Planning record

- **Two stories, one candidate.** The coordinator dispatched both stories whole on 24 December 2026, with no planning round, on branch `engine-signal-nodes` in worktree `lane-signal-nodes`. Sources: [ENGINE-SIGNAL-NODES](../planning-artifacts/epics.md) with its self-edge slice and planning inputs, and [ENGINE-RUN-LENGTH](../planning-artifacts/epics.md).
- **Evidence:** [run log](run-logs/spec-engine-signal-nodes.md).

<intent-contract>

## Intent

**Problem:** only a contact load could be thresholded. No node could detect an edge or combine levels, a count kept rising past its target, a timer could not re-arm and signal, and a burst opened its store by a hard-wired path. Every Run ended at one fixed length.

**Approach:** each item is a declared row of the one compiled network, evaluated by one rule in one sweep per tick. Run length is level data with one owner, the cadence settings.

## Boundaries & Constraints

**Always:**
- Levels, edges and counts are decided once per tick from committed state, and never depend on declaration or wiring order.
- The threshold rule never branches on the domain it reads. A new scalar is one kind, one descriptor and one reader.
- Refusals are typed, and hold at bundle validation and again at runtime admission.

**Never:**
- An element name or element-specific branch in engine code; a second opening rule for an outlet; a hold, slop or phase rule stated twice.
- A default filled in for a save that names no run length.

## I/O & Edge-Case Matrix

| Input | Outcome |
| --- | --- |
| Threshold value reaches *on* for the assert hold | Level asserts; a declared `Crossing` pulses in that tick |
| Value stands exactly at *off* | Still asserted; releases only strictly past it |
| Threshold already past *on* in the built state | Asserted at tick 0, no pulse, no hold |
| Contact-load release hold below 0.1 s | Refused (`ContactLoadReleaseBelowFloor`) |
| Hold unreadable, negative or over 300 s | Refused (`ThresholdHoldOutsideRange`) |
| Supply already on when the Run starts | Edge node emits nothing |
| Count and Reset in one tick | Count 0, no emission |
| More pulses than the target | Count stays at the target; one emission |
| Zero-duration timer | Elapses at the first boundary strictly after its pulse |
| Loop of nodes that all answer in their tick | Refused (`InstantaneousCycle`); admitted through a timer |
| Self-edge on And, Or or a contact | Admitted, never powers itself |
| Self-edge on Xor, Nor or Nand | Refused (`NonmonotoneFeedback`) |
| Strike above threshold, outlet wired | Outlet opens in the next tick |
| Outlet input unwired | Never opens |
| Run length ≤ 0, over 300 s or non-finite | Refused at every boundary |
| Goal hold not shorter than the Run | Refused (`GoalHoldNotShorterThanRun`) |

</intent-contract>

## Code Map

### Files
- `CuriousContraptions.Abstractions`: `ScalarObservationValues` (kinds, declarations, threshold rule data), `ActivationTimerValues` and `ActivationValues` (occurrence routes, memory), `SignalContactControl` and `SignalContractValues` (contact controls, nodes), `PhysicalRequestValues` (`GasOutlet` target), `CadenceValues` (`RunLength`), `AdmissionRefusal` 69 to 76, `SupplyCycles`.
- `engine/gpu`: `ActivationNetwork` (the two stages and the sweep), `ActivationGraph` (compiled order and slots), `ActivationSources`, `ActivationWork`, `ActivationOrigins`, `ActivationReadValidation`, `ActivationTimers`, `ScalarObservations` (the one reader); `SupplyRoute` (self-edge). `engine/gpu/ActivationMemory.cs` is deleted.
- `CuriousContraptions.Bundle`: `ThresholdBundleValidation`, `SignalBundleValidation`, `SupplyBundleValidation`, `GasCouplingDomain`.
- `CuriousContraptions.Simulation`: `WorkshopGpuDevice`, `WorkshopPhysicsEngine.Requests`; the direct observer-to-store path is deleted.
- `engine/gpu/PuzzleDefinition.cs` requires `run_seconds`; `content/puzzles.json` states it in every level.
- Packages whose declarations moved to the new rows: PressurePlate, SystemClock, LinearPusher, Balloon.
- `schemas/workshop_wire.fbs` and its generated bindings.

### Decisions

Each is **Decided 24 December 2026 by the coordinator under owner delegation**.

- **D1 One sweep.** Nodes run once per tick in dependency order. At one instant the lowest emitter identity wins. The equal-time ancestry proof is deleted. *Why:* a player cannot see that order, and results no longer depend on how a level was wired.
- **D2 Local reads.** A committed read is checked row by row against its declaration, latch, direct sources and tick. It does not replay how the state came about. Narrowed after the blind review (B1): a held pulse must also agree with its emitter's own latch in the same checkpoint. Three declared properties decide it: whether the emitter's latch can clear, whether the holder keeps its first pulse, and whether the emitter's output is a Level.
  - *Refused.* A pulse held from an emitter that is clear and never clears; a first-pulse holder dated differently from such an emitter, or later than any emitter's latch; any holder dated earlier than an emitter that never clears; a lamp, memory, count or latching timer showing nothing although a pulse source wired to it is latched and no Reset wired to it can have pulsed; a timer still counting at its due boundary on a pulse dated before the previous boundary; a cause that reaches its emitter by none of its wires.
  - *Also refused (second round, B).* A memory that is lit, or a count above 0, when a Reset source that never clears is latched later than the held Set or the last counted input: equal dates pass, because an input dated at a boundary may arrive in the tick after it. A dark physical request when a source that never clears first pulsed inside the committed tick, except a pulse that acts before the tick's physics (integrity), which is already spent.
  - *Emitters that never clear.* Contact, orientation, passage, timer, oscillator, integrity and edge nodes, and a count or memory with no Reset wired.
  - *Not refused, because real Runs commit it.* A count or threshold that is clear, or latched again later, while its pulse is still held; a memory or a count dark when a wired Reset may have pulsed; a spent physical request; a re-armed timer; a lamp dark under a level, which may have stood since admission.
  - *Limit of the cause rule.* It is exact when the direct sources take no inputs. When one does, it may have passed the cause on, and following that chain is the ancestry proof this decision removed, so the cause is accepted.
- **D3 Threshold.** Asserts at or past *on*, releases strictly past *off*, each after its hold, converted to ticks rounding up. The first tick that differs starts the hold. Re-arm needs its own level. The initial level comes from the admitted world. A consumer's grant is its rated power times the granted share of its tick's request, so a full grant reads exactly the rating (A); a standing draw commits its grant as its debit (coordinator ruling at the merge, run log E11); it reads 0 W when unpowered or unwired, and is refused for a consumer without a standing draw. A grant does not exist before a tick has been supplied, so its level is clear at admission and the first tick sets it, without a hold, a pulse or a published change (C). `ScalarObservation.MeasuredByTick` declares this. A store with no capacity reads 0.
- **D4 Edge.** A node samples its own package's supply node and starts from the first tick's state without a pulse. On a contact it samples the supply passed, not the closure: closing an unpowered contact is no transition.
- **D5 Supply names.** An oscillator and an edge node name a local supply node, so either a public input or an internal contact may gate them.
- **D6 Count.** Saturates; any Reset in the tick wins.
- **D7 Boolean.** From 2 to 256 named inputs; an unwired input reads false.
- **D8 Timers.** Re-arming timers may signal. Every timer is due no earlier than the first boundary strictly after its pulse, so only timers may break a signal loop.
- **D9 Contacts.** One control per supply contact: a node state, fixed open or closed, or one per option of a Choice, resolved at compile. A stop contact is a threshold over the distance to that stop. `CommittedContactClosed` (26) reads closure whatever the supply.
- **D10 Wiring.** An outlet is a physical-request target (`GasOutlet`). A strike in tick N opens it in tick N+1. Observers name no store.
- **D11 Presentation.** A binding may read any node's committed phase.
- **D12 Last input.** Memory keeps the time of the last counted input, which orders a later one.
- **D13 Run length.** Lives on the cadence settings: over 0 and up to 300 s, rounded up to a whole sixtieth of a second. Levels, saves and the wire carry it explicitly, and are refused without it. 30 s is only the starting value of a new construction.
- **D14 Tick 0.** Only a level may be latched in the admitted state.

### Left with named owners
- **Gas mass rate, liquid, acoustic, optical, temperature and phase-fraction scalars:** the domain story that commits each one adds its kind.
- **Angular windows and `Blocked`:** ENGINE-JOINT-KINDS, as further observation kinds reading 1 or 0.
- **Goal-window admission:** `engine-goal-count-window-hold`; no goal window exists yet.

## Tasks & Acceptance

- [x] Owner decisions 24an and 24ao recorded, docs only (`12f3c9a2`)
- [x] Self-edge row, S1 to S8 (`3e3a9b07`): `SupplySelfEdgeTests`
- [x] Threshold, edge, count, boolean, timer and contact rows (`96826ab0`): `SignalNodeRowTests`, `SignalNodeNetworkTests`
- [x] Observer-to-outlet wiring, and the direct path deleted (`96826ab0`): `IntegrityOutletWiringTests`
- [x] Run length per level (`40122b35`): `RunLengthTests`
- [x] Probes, their repairs, design text and element cards (follow-up commit; run log E3 to E5)
- [x] First review round: F1 to F9 and B1 to B5 repaired (run log E8)
- [x] Independent re-review of the repairs: SnapshotApproval on `01f3865a` (run log E14)

## Spec Change Log

- **24 December 2026, first review round.** D2 narrowed (B1). D3 gains the consumer's grant (F1) and the empty store (B3). D4 names what an edge on a contact samples (F3). D13 requires a run length in every level (F5, B2). The consumer grant leaves "Left with named owners".
- **24 December 2026, second review round.** D2 refuses three more contradictory states (B). D3 forms the grant from the paid share (A) and starts a grant level from the first tick (C).
- **24 December 2026, merge with main `85929552`.** D3: a standing draw commits its grant, so the share is the granted one. This replaces the paid share of the second round for standing draws only; airflow, drives and stores keep the paid amount.

## Review Triage Log

First round, 24 December 2026: the informed review of `2178ec1b` and the blind review of `a6d22017` both ended Fail. All findings are repaired; the rulings are the coordinator's, under owner delegation. Severity is given where the ruling states it.

| Finding | Repair |
| --- | --- |
| F1 (Medium) A consumer's committed grant had no threshold scalar | Kind, descriptor, reader and refusal delivered (D3) |
| F2 (Medium) No production-path test for hinge angle, gas pressure and store fraction thresholds | Three tests in `SignalNodeRowTests` and `IntegrityOutletWiringTests` |
| F3 An edge on a contact was untested | Test, with an unpowered closed contact as control (D4) |
| F4 A deleted refusal was listed as covered elsewhere, and a date rule was untested | Run log E5 corrected; `ContactObservationTests.ASourcesLatestPulseIsNeverOlderThanItsFirst` |
| F5 D13 did not match the level loader | Superseded by B2 |
| F6 The goal-window acceptance had no owner in the text | Split in `epics.md`; the window half is `engine-goal-count-window-hold`'s |
| F7 Stale element cards | CAT-063, TH-22, TH-36, EL-094; RAD-01 left the *Unblocks* list |
| F8 Text that predates owner decisions 24an and 24ao | `epics.md`, `role-cards.md`, `bmad-loop-protocol.md` |
| F9 Formatting | Fixed |
| B1 (Medium) A read accepted a held pulse whose source never fired | D2 narrowed |
| B2 (Medium) A level without a run length was given 30 s | Required field, written into all 15 levels |
| B3 (Low) A store with no capacity read NaN | Reads 0 |
| B4 (Low) A timer's bound compared ticks with physical ordinals | Compared in physical ordinals; tested at 60, 120 and 240 Hz |
| B5 (Low) `MemoryRequest` was dead | Deleted |

Second round, 24 December 2026, on `a09b749d`. The informed recheck closed F1 to F9 and the blind recheck B2 to B5. The rulings are the coordinator's, under owner delegation.

| Finding | Repair |
| --- | --- |
| R2-1 (Low) `engine-stories-index.md` said run length unblocks 33 | 32, as `epics.md` names |
| A (Medium) A fully powered consumer could read just below its rating | Read as the paid share of the rating (D3); `SignalNodeRowTests.AFullyPaidLoadReadsItsWholeRating` |
| B (Low) Three contradictory states were accepted | Refused (D2); `SignalNodeNetworkTests.ACommittedReadShowsWhatAResetAndARequestDid` |
| C (gap) Every grant read 0 W at admission, so a Run could start with a falling pulse | The first tick sets the level (D3); `SignalNodeRowTests.AGrantLevelStartsFromTheFirstMeasuredGrantWithoutAPulse` |
| Found while repairing A (coordinator ruling): three or more loads that add up exactly to a source's rating could leave one a rounding step short | `ProportionalAllocation` grants every request in full when the budget covers their total; `ElectricalSupplyTests.LoadsThatAddUpToTheRatingAreEachPaidInFull`, `SignalNodeRowTests.CoilsThatAddUpToTheRatingEachReadFullPower` |
| A1 (Low, informed review) and C (Low, blind review), on `5787964d`: each idle or tiny request hid one more rounding step of a real shortage, so the budget check could stop a Run | Coordinator ruling: each request is rounded down one step of its own size, and their compensated sum is compared with the budget's next value up. `ElectricalSupplyTests.IdleAndTinyLanesDoNotHideAShortage`, `ElectricalSupplyTests.TheCommittedReadAcceptsEveryGrantTheAllocatorMakes`, `FanIntegrationTests.IdleFansDoNotStopARunOnAFullyLoadedBattery` |
| A2 (Low), on `5787964d`: the allocator's summary misstated who pays the rounding | Corrected to match run log E9 |
| Accepted (coordinator ruling, 24 December 2026, under owner delegation): in a source's last supplied tick an airflow or drive lane may do a rounding step of work unpaid | Within the game-grade tolerance; the blind review confirmed that it never repeats in a shipped part |
| Found in the merge with main `85929552`: three 5 W coils on a 15 W shaft-paid source left the last one a rounding step below its rating on every tick, because such a source holds only one tick's work | Coordinator ruling: a standing draw commits its grant, and the source still pays no more than it holds. New engine code after both approvals. `ShaftSupplyTests.CoilsThatAddUpToAGeneratorsRatingEachReadFullPower`, `SupplyDemandTests.DrawsClaimNoMoreThanTheirSourceHeldApartFromRounding`, `SignalNodeRowTests.CoilsReadFullPowerOnlyWhileTheirBatteryCanPayThem` |
| R4-1 (Low), both reviews of `3abfcf52`. The informed review ended Fail on it alone, its five items passed; the blind review passed the code and tests: summaries and one design sentence still said a standing draw's debit is what its source paid | Corrected in `4dbc91ac`, comments and one design sentence only; the 3e-7 bound's note names the draws it covers |
| Test gain: the random networks lacked topples and breaks | Added, with a check that every pulsing kind, threshold crossings included, lit a lamp |

## Verification

The full local round and its totals are in the [run log](run-logs/spec-engine-signal-nodes.md). A Chrome trial of eight machines on the Release bundle is recorded there too (E14). It is not browser qualification, which stays pending until the post-catalogue phase.
