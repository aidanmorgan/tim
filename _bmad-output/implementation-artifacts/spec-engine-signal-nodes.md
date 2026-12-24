---
title: 'Rows of the one compiled signal network, and run length per level (ENGINE-SIGNAL-NODES, ENGINE-RUN-LENGTH)'
type: 'feature'
created: '2026-12-24'
status: 'in-review'
baseline_revision: '7a349f88 (published main, 24 December 2026)'
review_loop_iteration: 0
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
- `CuriousContraptions.Abstractions`: `ScalarObservationValues` (kinds, declarations, threshold rule data), `ActivationTimerValues` and `ActivationValues` (occurrence routes, memory), `SignalContactControl` and `SignalContractValues` (contact controls, nodes), `PhysicalRequestValues` (`GasOutlet` target), `CadenceValues` (`RunLength`), `AdmissionRefusal` 66 to 73, `SupplyCycles`.
- `engine/gpu`: `ActivationNetwork` (the two stages and the sweep), `ActivationGraph` (compiled order and slots), `ActivationSources`, `ActivationWork`, `ActivationOrigins`, `ActivationReadValidation`, `ActivationTimers`, `ScalarObservations` (the one reader); `SupplyRoute` (self-edge). `engine/gpu/ActivationMemory.cs` is deleted.
- `CuriousContraptions.Bundle`: `ThresholdBundleValidation`, `SignalBundleValidation`, `SupplyBundleValidation`, `GasCouplingDomain`.
- `CuriousContraptions.Simulation`: `WorkshopGpuDevice`, `WorkshopPhysicsEngine.Requests`; the direct observer-to-store path is deleted.
- Packages whose declarations moved to the new rows: PressurePlate, SystemClock, LinearPusher, Balloon.
- `schemas/workshop_wire.fbs` and its generated bindings.

### Decisions

Each is **Decided 24 December 2026 by the coordinator under owner delegation**.

- **D1 One sweep.** Nodes run once per tick in dependency order. At one instant the lowest emitter identity wins. The equal-time ancestry proof is deleted. *Why:* a player cannot see that order, and results no longer depend on how a level was wired.
- **D2 Local reads.** A committed read is checked row by row against its declaration, latch, direct sources and tick. It does not replay how the state came about.
- **D3 Threshold.** Asserts at or past *on*, releases strictly past *off*, each after its hold, converted to ticks rounding up. The first tick that differs starts the hold. Re-arm needs its own level. The initial level comes from the admitted world.
- **D4 Edge.** A node samples its own package's supply node and starts from the first tick's state without a pulse.
- **D5 Supply names.** An oscillator and an edge node name a local supply node, so either a public input or an internal contact may gate them.
- **D6 Count.** Saturates; any Reset in the tick wins.
- **D7 Boolean.** From 2 to 256 named inputs; an unwired input reads false.
- **D8 Timers.** Re-arming timers may signal. Every timer is due no earlier than the first boundary strictly after its pulse, so only timers may break a signal loop.
- **D9 Contacts.** One control per supply contact: a node state, fixed open or closed, or one per option of a Choice, resolved at compile. A stop contact is a threshold over the distance to that stop. `CommittedContactClosed` (26) reads closure whatever the supply.
- **D10 Wiring.** An outlet is a physical-request target (`GasOutlet`). A strike in tick N opens it in tick N+1. Observers name no store.
- **D11 Presentation.** A binding may read any node's committed phase.
- **D12 Last input.** Memory keeps the time of the last counted input, which orders a later one.
- **D13 Run length.** Lives on the cadence settings: over 0 and up to 300 s, default 30 s, rounded up to a whole sixtieth of a second. Levels, saves and the wire carry it explicitly.
- **D14 Tick 0.** Only a level may be latched in the admitted state.

### Left with named owners
- **Consumer grant, gas mass rate, liquid, acoustic, optical, temperature and phase-fraction scalars:** the domain story that commits each one adds its kind.
- **Angular windows and `Blocked`:** ENGINE-JOINT-KINDS, as further observation kinds reading 1 or 0.
- **Goal-window admission:** `engine-goal-count-window-hold`; no goal window exists yet.

## Tasks & Acceptance

- [x] Owner decisions 24an and 24ao recorded, docs only (`12f3c9a2`)
- [x] Self-edge row, S1 to S8 (`3e3a9b07`): `SupplySelfEdgeTests`
- [x] Threshold, edge, count, boolean, timer and contact rows (`96826ab0`): `SignalNodeRowTests`, `SignalNodeNetworkTests`
- [x] Observer-to-outlet wiring, and the direct path deleted (`96826ab0`): `IntegrityOutletWiringTests`
- [x] Run length per level (`40122b35`): `RunLengthTests`
- [x] Probes, their repairs, design text and element cards (follow-up commit; run log E3 to E5)
- [ ] Independent review

## Spec Change Log

None.

## Review Triage Log

Awaiting the independent reviewers.

## Verification

The full local round and its totals are in the [run log](run-logs/spec-engine-signal-nodes.md). Browser behaviour is unverified and stays pending until the post-catalogue phase.
