---
title: 'A drive''s sources settle: a source below 2⁻¹⁸ of its capacity is empty, and a lane''s unmet share is re-split by rating'
type: 'bugfix'
created: '2026-12-19'
status: 'done'
baseline_revision: '4334a00149cdb0367d7cf096a2afcc5fbab35c2a'
review_loop_iteration: 0
followup_review_recommended: false
context:
  - '{project-root}/docs/design/multi-domain-simulation.md'
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/_bmad/custom/project-engineering-contract.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
warnings: []
deferred: []
---

# engine-drive-source-settlement

Sprint key `engine-drive-source-settlement` ([scope](deferred-work.md#engine-drive-source-settlement); coordinator decisions O1 and O4, 19 December 2026, merged into one slice). Run log: `run-logs/spec-engine-drive-source-settlement.md`. Implementation owner: the lane-1 implementation agent launched by the coordinator (it plans, implements and hands off; the coordinator reviews).

<intent-contract>

## Intent

**Problem.** A source counts as empty only at a balance of exactly 0 (`engine/gpu/SupplyRoute.cs:374`, `ElectricalSourceRead.Available`, the L2T offer), so a battery paying a drive lane decays to `f32` dust and never empties: its route stays closed and it reads charged forever. And a drive's request is split over its closed sources by rating with nothing more, so a nearly empty high-rated source stalls a drive that has a full source beside it (split-600: the rotor stops by tick 45, run log E3 of `law-harness-supply-per-tick`).

**Approach.** Rule 1: a source whose balance is below its minimum payable work, 2⁻¹⁸ of its capacity (the store payable test applied by capacity), closes no route, offers nothing and reads unavailable; one predicate on the committed read, carried with the source's capacity, used by the route compile, the L2T offer and every reader of `Available`. Rule 2: at L2T, the part of a drive lane's share its source's reservation cannot grant is re-split once, by the same rating rule, over the drive's other closed sources whose lanes were granted in full, and each grants it from the budget its first reservation left; L4 still never re-splits a grant. Both stated in Multi-Domain §1.

## Boundaries & Constraints

**Always:**
- One empty test for routes, offers and reads (`StorePayable.Payable` on the source's balance and capacity); no second threshold, constant or exact-zero test left for sources.
- Rule 2 reuses the source reservation's one proportional allocation; it never lowers a first-round grant, never creates a lane, and grants nothing beyond a source's tick budget.
- Rule 1 lands before rule 2 in the slice (rule-2 re-split relies on rule 1's closed-route set).
- Engine code names sources, lanes and drives only (element-free); tests follow `docs/testing-guidance.md` (Runs over built views, cited literals, failure notes with the defect's predicted value).

**Never:**
- Touch the clauses lane `tqc-c` deletes: Multi-Domain §1's off-drive clause and G_rem clause (lines 24-25), `BudgetResolver.Delivers`' zero-lane case, `LedgerPayers.SubstepGrant`, `RowDebitTests`' spent-lane row; item (b) is C's.
- Widen a bound to fit an outcome; any outcome change in the full round is a finding with its gameplay reading.
- Snap a dust balance to 0 or debit it (no unpaid write-off; the dust stays in the source, unspendable).

## I/O & Edge-Case Matrix

| Scenario | Input / State | Expected Output / Behavior | Error Handling |
|----------|--------------|---------------------------|----------------|
| Source drains below 2⁻¹⁸ capacity mid-Run | a drive's PowerIn source beside a charged one | from the next tick: reads unavailable, closes no route, debited exactly 0; the other source pays the drive's whole work | none |
| Threshold boundary | initial balance 2⁻¹⁸ vs 2⁻¹⁹ of capacity | the first closes its route and pays; the second reads unavailable and pays nothing | none |
| Nearly empty high-rated source beside a full one | split-600 (law); a 0.1 N·m Motor at 20 rad/s fed by Battery A 480 W nearly empty beside B 120 W (device) | the full source's whole offer reaches the drive; it runs | none |
| Re-split capped by offer | split-600 with B 60 W | B grants at most its own offer; the rotor still stalls | none |
| Two drives on one source's leftover | A1, A2 nearly empty, B 120 W shared | B's leftover is shared, never granted twice: neither drive turns; alone, one turns | none |
| Unmet share by rating | A nearly empty, B 480 W, C 240 W | B is paid twice C while A pays | none |
| Water-filling | B full but committed to a second drive, C spare | C takes the part B cannot; the drive turns | none |
| Every lane short | A nearly empty, B holding 0.3 J under its share | nothing is re-split; the rotor stays at rest | none |
| Wire round trip | a read with a capacity | decoded read keeps capacity and its `Available` | a read whose capacity is non-finite or negative, or whose balance exceeds its capacity, is refused (`ArgumentException`); an advanced read whose capacity differs from the previous read's is refused |

</intent-contract>

## Code Map

Shape: single engine-programme repair (no element). Review tier: **engine** (production code in Abstractions, Simulation, engine/gpu and the wire schema). Planning by the implementation owner under the coordinator's one-pass direction (19 December 2026); the capability probe was done inline (run log E2), as in `law-harness-supply-per-tick`.

### Capability probe

| Capability | State | Symbol | Exercising test |
| --- | --- | --- | --- |
| Store payable test by capacity | present | `StorePayable.Payable` (`CuriousContraptions.Abstractions/EnergyStoreValues.cs:65`) | `WorkshopPhysicsEngineTests.APartlySpentStoreIsJudgedAgainstItsPreloadSoDustNeverPays` |
| Source capacity in the world record | present | `PhysicsGpuAbi.ElectricalSourceCapacityOffset` (`engine/gpu/PhysicsGpuAbi.Electrical.cs:16`) | `DriveLedgerGrantTests.AnEmptyingSourceIsNeverOverdrawn` (decoded by `ReadElectrical`) |
| Source capacity on the committed read and the wire | **narrower**: `ElectricalSourceRead` and `ElectricalSourceRecord` carry no capacity; owned here (rule 1 needs it; no split: this slice is the engine slice) | `CuriousContraptions.Abstractions/PhysicsElectricalRead.cs:6`, `schemas/workshop_wire.fbs:108` | added: `WorkshopWireFlatBuffersTests` round trip |
| Per-tick composition in law Runs | present | `SupplyRoutes.Compose` → `TickControlComposition.Compose` | `DriveRequestSplitTests.AGateWhoseConditionRunsDryStopsItsSourcePayingTheDriveFromTheNextTick` |
| Grant-time re-split | missing: rule 2 is the grant law this engine slice owns | `WorkshopPhysicsEngine.GrantTickSupply` (`CuriousContraptions.Simulation/WorkshopPhysicsEngine.Supply.cs:55`) | added: split-600 Runs |

No open owner decisions (decisions below, Spec Change Log).

### Files (owned scope)

- `CuriousContraptions.Abstractions/PhysicsElectricalRead.cs` -- `ElectricalSourceRead` gains `Capacity`, `Charged` (the one empty test) and `Available => Enabled && Charged`; `HasSameBits` compares capacity.
- `CuriousContraptions.Abstractions/EnergyStoreValues.cs` -- `StorePayable` doc covers sources (no new constant).
- `engine/gpu/PhysicsGpuAbi.Electrical.cs` -- `ReadElectrical` fills `Capacity`.
- `engine/gpu/SupplyRoute.cs` -- the source node's power test: held enable and `Charged`.
- `schemas/workshop_wire.fbs`, `engine/gpu/WorkshopWireFlatBuffers.cs` -- `ElectricalSourceRecord.capacity` encoded and decoded.
- `CuriousContraptions.Simulation/WorkshopPhysicsEngine.Supply.cs` -- rule 1's offer; rule 2's second reservation round in its own method.
- Direct consumers: `CuriousContraptions.tests/PlacedParts.cs` (`InitialElectrical`), `WorkshopReadTests.cs:18`, `WorkshopWireFlatBuffersTests.cs:396`, `WireConformanceTests.cs:1121`; `EventRecordProducer.cs:115`, `WorkshopDeclaredPresentation.cs:500` (unchanged code, now through `Available`); `tools/e2e/workshop-wire.ts` (mock rows; generated TS regenerates).
- Tests: `DriveRequestSplitTests.cs` (A1/A1d trigger, acceptance A2–A4), `LawScene.Airflow.cs` (`LimitedSource` initial fraction), `SourceStoreInstanceTests.cs` (its exact-zero trigger went stale, P7; `ComposableSignalNodesTests` did not), `WorkshopPhysicsLawTests.cs` (guard G3's reviewed generic identifiers gain the source's capacity offset and committed read, run log E7).
- Docs and records: `docs/design/multi-domain-simulation.md` §1 (a new bullet after line 26, leaving lines 24-25 to C), `TODO.md`, `sprint-status.yaml`, `deferred-work.md` (own lines), this contract and its run log.

### Design answers

- **D1 Empty test.** `ElectricalSourceRead.Charged => StorePayable.Payable(Balance.Available, Capacity.Value)`; the route compile uses the held enable with `Charged`, the engine offer uses the same static on the world's balance and capacity. Reason: one rule, the store's (Multi-Domain §1 contact work). Run log E2.
- **D2 Capacity on the read and the wire.** The decoded read must recompute `Available` from what it carries, so capacity travels in `ElectricalSourceRecord`; the encoded `available` bool stays as it is. Reason: no second rule on main. Run log E2.
- **D3 Re-split (water-filling, P9).** Rounds at L2T: each drive's still-unmet total (Σ lane share − grant) is split by `DriveRequest.Split` over its closed sources whose leftover (offer less everything granted) is above 0; each source reserves its leftover over every part split to it by `ElectricalSupply.Reserve`; grants add to the existing lanes. Rounds stop when nothing is unmet or a round grants nothing, at most one per source. Reason: order-independent, the same split and reservation, no new lane, no part stranded while a source still offers. Run log E2, E10.
- **D4 Fixtures.** `AirflowSupplyIntegrationTests:28-29` (one tick, 14400 J), `:73-75` (0.02 J credited whole in one tick) and `WorkshopPhysicsEngineTests.StepWorld` (battery-free contact scenes; its one sourced caller a 3600 J rate check) test engine arithmetic on held inputs, not device composition; unchanged. Run log E2.

## Tasks & Acceptance

**Execution:**
- `PhysicsElectricalRead.cs`, `PhysicsGpuAbi.Electrical.cs`, wire, `SupplyRoute.cs`, `Supply.cs` offer -- rule 1 -- then A1/A1d trigger and A2.
- `Supply.cs` second round -- rule 2 -- then A3, A4.
- `multi-domain-simulation.md` -- both rules, the L4 reconciliation.
- Records.

**Acceptance Criteria** (failure notes and tolerances in run log E3; each row one test):
- **A1/A1d (restated).** Given the published A1 and A1d rigs, k is the first tick after which the condition source reads unavailable (`!Available`); the guard, control and post-k assertions are unchanged. Predicted k: A1 6 (unchanged), A1d 2 (was 3: its tick-2 remainder is below 60 J × 2⁻¹⁸ = 229 µJ).
- **A2 (rule 1, law Run).** Given E3's loaded-drive rig (A 60 W / 2 J and B 120 W / 1000 J on an Or gate driving the 6 rad/s, 20 N·m revolute drive on the 0.6 kg·m² rotor against 15 N·m), when it runs 120 ticks, then A reads unavailable after tick k with 2 ≤ k ≤ 100 (predicted 47) while still holding a positive balance below 2 J × 2⁻¹⁸ = 7.63 µJ; every tick after k A is debited exactly 0 and B is debited the drive's whole tick work within 1 mJ + 10 %, the work at k + 1 at least 20 mJ. Boundary rows: A seeded at 2⁻¹⁸ of its capacity pays on tick 1; at 2⁻¹⁹ it reads unavailable before tick 1 and is never debited.
- **A3 (rule 2, law split-600).** Given A 600 W / 1 J and B 120 W / 1000 J on the A2 rig, when it runs 360 ticks (a 3 s stall guard), then the rotor spins within 2 % of 6 rad/s from tick 120 to 360, B debited the drive's whole tick work over the last 60 ticks within 1 mJ + 10 %. Control row: B 60 W (whole offer 0.5 J, 10 N·m < 15 N·m): the rotor ends below 0.5 rad/s and B is never debited above its 0.5 J tick budget.
- **A4 (rule 2, device).** Given the weakest Motor (0.1 N·m, twice its 0.05 N·m bearing friction) at 20 rad/s fed through an Or gate by Battery A (480 W, 60 J at 10⁻⁵ charge, 0.6 mJ) and Battery B (120 W, full), when it runs 4 s, then the rotor spins above 4 rad/s (predicted about 8.5 rad/s). Control: A alone holds it under 0.5 rad/s. The rule-1-only probe confirms the stall (run log E4).
- **A3 additions (review round 1).** A3 runs with A declared first and with B declared first (order independence); its rule-2 debit row: on each tick that opens with A able to pay at least 0.9 J, B pays at least 0.44 of the debits (no re-split: 0.36 to 0.38); its last-60-tick row is rule 1's (A reads empty, B pays the whole work).
- **A5 (rule 2, shared leftover).** Two drives (20 N·m, 15 N·m friction) each with its own nearly empty 24 000 W source share B (120 W): both stay at rest (0.505 J grants, 10.1 N·m); alone, one turns at 6 rad/s from tick 120; B is never debited above its 1 J offer.
- **A6 (rule 2, by rating).** A nearly empty beside B 480 W and C 240 W: while A pays, B is debited 2 ± 0.2 times C, and B and C pay at least 90 % of the debits.
- **A7 (rule 2, water-filling).** B (900 W) committed to a second drive keeps 47 mJ; C (100 W) takes the rest of the unmet part in a second round: D1 turns at 6 rad/s from tick 120. Control, C removed: D1 stays at rest.
- **A8 (rule 2's limit).** Every lane short (A 5 mJ, B holding 0.3 J): the rotor stays at rest, both sources available, B's balance kept.
- **A9 (rule 1 in the grant step).** A source seeded at 2⁻¹⁹ of capacity on a storage lane held open by the inputs is debited 0 and the store stays empty; at 2⁻¹⁸ the store is credited exactly the debit.
- **A10 (rule 1's reach).** In A4's shared run (moved from A1d at the merge with main, P22), at the tick the nearly empty Battery reads empty: one level-0 ElectricalPowered record whose magnitude is its positive residue, and its CommittedSupply light at its From end (To end the tick before).
- **A11 (read refusals).** `ElectricalSourceRead` refuses a NaN, infinite or negative capacity and a balance above capacity; `ValidateAdvance` refuses a changed capacity; wire conformance compares `capacity` across the TS boundary.
- **A12 (rule 2, drained by rule).** Two sources only: A (24 000 W) holding a balance that leaves dust twice under subtraction, its first reservation and its round-1 reservation each granting under what it offered (found in the test: 0.007000091020017862 J, 195 ULPs above 7 mJ), and B (120 W, full) on one 20 N·m drive against 15 N·m. Tick 1: the rotor at least half the 20 N·m-cap spin (0.069 rad/s) and B debited. The rotor within 2 % of 6 rad/s from tick 120 to 240. Control, B removed: under 0.05 rad/s every tick. The seed's tick length comes from the admitted cadence's GPU profile and every candidate is validated against it.

## Spec Change Log

- **19 December 2026, planning decisions. Decided 19 Dec 2026 by implementer under owner delegation:**
  - **P1** Capacity joins the committed read and the wire (D2). Rationale: the decoded read must apply the same empty test, and a wire field is the only honest carrier.
  - **P2** The re-split is one round to the drive's sources met in full, no residual carried (D3). Rationale: a source short in round 1 has no leftover budget; a second residual round changes nothing a player sees and adds a loop.
  - **P3** The Multi-Domain §1 statement goes in a new bullet after line 26, leaving lines 24-25 to tqc-c. Rationale: those lines are single physical lines C edits; a separate bullet merges cleanly.
  - **P4** A4 uses a Powered gate held against its blade's weight, not a Motor. Rationale: a free Motor's 0.05 N·m bearing friction never stalls it, and the Battery cannot be placed at 600 W / 1 J; a stalled blade does no work, so A keeps its charge as in split-600.
  - **P5** The A1/A1d trigger "reads exactly 0" becomes "reads unavailable" (rule 1 makes exact 0 stale). Rationale: the contract changes, not a bound.
- **19 December 2026, after the rule-1 probes. Decided 19 Dec 2026 by implementer under owner delegation:**
  - **P6** (supersedes P4) A4 uses the weakest Motor at 20 rad/s, not a Powered gate. Rationale: the probe (run log E4) opened the gate fully without rule 2, because its drive ramps its commanded speed on its stopping profile, so at rest it is power-limited, moves from tick 1 and drains A, after which rule 1 alone gives B the whole request. A Motor is commanded straight at its speed, so a grant g caps it at 120 Hz × g ÷ 20 rad/s: B's rated fifth gives 0.02 N·m, under the 0.05 N·m bearing friction. The rule-1-only build stalls it at 0 rad/s with A stranded at 0.6 mJ.
  - **P7** `SourceStoreInstanceTests.TheStorePaysWithinItsPowerLimitAndNeverOverdrawsItsCommittedBalance` (60 J / 480 W row) found its store by `Remaining == 0`, which rule 1 makes stale: the store now stops paying with a residue below 229 µJ. Restated to "reads unavailable", asserting the residue below the minimum payable work and held unchanged, with no debit afterwards. Gameplay reading: the Battery still runs dry and stops paying on the same work; only an invisible residue (under 4 × 10⁻⁴ % of capacity) remains.
  - **P8** The deferred browser case `tools/e2e/cat-005.test.ts` (depleted battery) keyed its final paying tick and its end state to the battery reading exactly 0, stale under rule 1 like P7. Restated to "reads unavailable" and a residue below 60 J × 2⁻¹⁸; type-checked with the pinned tsc, still deferred to the browser phase (run log E9).
- **19 December 2026, review round 1 (Fail on `c4cd8574`). Coordinator decisions, made 19 December 2026 under owner delegation:**
  - **P9** (supersedes P2) The re-split is water-filling, at most one round per source: each round splits each drive's remaining unmet amount by `DriveRequest.Split` over its sources whose leftover is above 0, each source reserves across all its requesting lanes with `ElectricalSupply.Reserve`, a source whose leftover reaches 0 drops out, and rounds stop when nothing is unmet or no source made progress. Stated in §1 `#unmet-share`. Rationale: removes the inline split (a second copy of the split rule) and the gap where a part split to a full source with no leftover is lost while another source still offers.
  - **P10** Multi-Domain §1 line 23 gains a clause linking `#unmet-share` as the same reservation repeated at L2T, not a second allocator. Merge note: line 24 (the off-drive clause) belongs to tqc-c and this clause is appended to line 23's end; a three-way merge treats edits to adjacent lines as one hunk, so a textual conflict at lines 23–24 is expected for whichever lane merges second, resolved by keeping both edits. Main has not touched the file since `4334a001` (read-only `git merge-tree` check, 19 December 2026).
  - **P11** (O-(b)) Item (b), `RowDebitTests`' spent-lane row, belongs to test-quality-cleanup sub-slice C; `deferred-work.md` and `sprint-status.yaml` say so.
- **19 December 2026, review round 1 repairs. Decided 19 Dec 2026 by implementer under owner delegation:**
  - **P12** The threshold in tests is `MathF.ScaleB(capacity, -18)`, compared with `Balance.Available` (the quantity the empty test reads), not `Remaining`. The coordinator's wording "MathF.ScaleB(2f, -18) * capacity" read literally is 2⁻¹⁷ × capacity; the intent, 2⁻¹⁸ of a 2 J capacity, is `MathF.ScaleB(2f, -18)` alone, so the capacity-scaled form is used.
  - **P13** The shared-leftover Run (A5) shows "no over-commit" by a stall: grants are not on the read and a drive spends at most its grant, so a debit bound alone cannot catch a source granting its leftover twice; with 15 N·m friction the shared 0.505 J grants (10.1 N·m) stall both drives while either alone turns, so an over-commit turns both and a first-come split turns D1. The debit bound is asserted as well.
  - **P14** A3's rule-2 debit row uses 0.44 of the debits, not "more than its rated share" (a sixth): without the re-split B already pays 0.36 to 0.38 once A is short, so the rated-share bound would not discriminate.
  - **P15** Rule 1's reach (A10) is asserted in the device row A1d, not a new rig: it already drains a Battery past its threshold on the device, so the event ring and the declared presentation read the same committed reads.
- **19 December 2026, review round 2 (recheck on `8301fe7e`). Coordinator decisions, made 19 December 2026 under owner delegation:**
  - **P16** (N1) A reservation whose requests sum to at least what its source offered it, the first or any round's, is supply-limited and drains the source: its leftover is exactly 0 by rule, not by subtracting its grants. Stated in §1 `#unmet-share` by rule. Rationale: the proportional grant can land an ULP under the offer, and a subtracted dust leftover kept a nearly empty high-rated source in every round, taking its rated part of the unmet amount while paying only dust, so the round cap could leave a drive stalled with supply in reach; one round per source now holds by construction. The discriminating Run uses two sources, so the round bound is tight.
  - **P17** (N2) The per-round `Array.IndexOf` over drive slots is replaced by a source → lanes list built once per tick.
- **19 December 2026, review round 2 repairs. Decided 19 Dec 2026 by implementer under owner delegation:**
  - **P18** A12 uses A 24 000 W beside B 120 W, not the recheck's split-600 seed (A 600 W at 6.02 mJ). With 600 : 120, B's part in a round already exceeds its leftover, so B drains in the first round and the dust costs nothing: by that arithmetic the rig cannot tell the fix from the defect (not run; no mutants before the E2E phase). At 200 : 1, B's round part (about 16 mJ) is far below its 0.983 J leftover, so a dust-kept A leaves the drive at about 0.057 J (1.1 N·m) and stalled. A's balance is the first f32 from 7 mJ whose reservation rounds down, found in the test with the engine's own split and reservation; the round-down needs L's significand to be at least the share's, which no balance near 5 mJ meets for this share.
- **19 December 2026, A12 recheck (R1 on `aaafd80b`). Coordinator decisions, made 19 December 2026 under owner delegation:**
  - **P19** (supersedes P18's seed) A12's seed must leave dust twice under subtraction: its first reservation and the reservation of that dust against A's round-1 part (the unmet amount, share less first grant, split 24 000 : 120) each grant under what was offered; both are guards. A seed that leaves dust once lets A's round-1 reservation grant exactly its dust, so A drops out and B takes its leftover in round 2: P18's seed (7 mJ + 1 ULP) passed on the defect. The first such seed is 0.007000091020017862 J, 195 ULPs above 7 mJ (the reviewer's emulation, confirmed by the test's probe: dust 4.66 × 10⁻¹⁰ J, then 2.78 × 10⁻¹⁷ J).
  - **P20** A12 asserts tick 1 directly: the rotor at least half the 20 N·m-cap spin after one tick, which needs a grant of at least 0.875 J and so B covering the unmet part up to its leftover, and B debited; the spin-up's margin before tick 120 cannot hide a dusty first tick.
  - **P21** The seed's tick length is the admitted cadence's: `WorkshopGpuProfile.Substeps` for the rig's one cadence constant, which the rig also admits with, and every tick's candidate goes through `PhysicsGpuAbi.ValidateCandidate`, which refuses a candidate whose substep count is not the profile's.
- **19 December 2026, merge with main `1571fbb9` at the publication token. Decided 19 Dec 2026 by implementer under owner delegation:**
  - **P22** Rule 1's reach (A10) moves from A1d to A4's shared run, through one helper, `AssertEmptyReachesEveryView`, which also guards that the source reads empty with a positive residue. Main's ledger (test-quality-cleanup C: each lane's substep share is grant ÷ N, with no G_rem) lets A1d's fan spend its last 0.1 J grant whole, so A1d's Battery reaches exactly 0 at k = 2 and its edge magnitude is 0: that rig no longer separates the empty test from an exact-zero one (gameplay reading: correct, a fan draining a battery to the last joule). A4's nearly empty Battery, paid in proportion to its offer, goes empty at tick 46 holding 2.2089e-4 J, under its 229 µJ minimum payable work, so the reach is discriminating there. A1d keeps its k, guard, control and post-k assertions; its comment says why its k no longer separates the two tests. The merge resolved Multi-Domain §1 by keeping main's lines 24–25 (the closed-lane substep-share clause and G_sub = grant ÷ N) and this slice's line-23 clause, empty-source and unmet-share paragraphs; TODO, sprint-status and deferred-work keep main's entries (sub-slices B and C, the basketball follow-up, item (b) settled by C, `#capture-reaction-exact-rating`) with this slice's status. No test of this slice passed an engine to `LawWorld.Step` or called `Reset`, so main's harness API needed no adaptation.

## Review Triage Log

- **Round 1 (coordinator, on `c4cd8574`): Fail.** Every finding confirmed and repaired in one batch (run log E10):
  - Blind F1: `ComposableSignalNodesTests` exhaustion check read `Remaining != 0`; now `Available` (the empty test).
  - Blind F2, informed F4, F5, F6: rule 2 was proven by one rig; added A5 (shared leftover), A6 (rating split), A7 (water-filling), A8 (every lane short), A3 in both declaration orders, and A3's rule-2 debit row with its late rows relabelled as rule 1's.
  - Blind F3: the A2 threshold literal is derived (`MathF.ScaleB(capacity, -18)`) and compared with `Balance.Available`, also in `SourceStoreInstanceTests` (P12).
  - Blind F4: `ValidateAdvance` refuses a changed capacity; negative test in `WorkshopReadTests`.
  - Blind F5: `WireConformanceTests` compares `capacity` across the TS boundary.
  - Informed F1: the inline split is gone; water-filling uses `DriveRequest.Split` and `ElectricalSupply.Reserve` (P9).
  - Informed F2: §1 line 23 links `#unmet-share` as the same reservation (P10).
  - Informed F3: A10, rule 1's reach on the device (event and light).
  - Informed F7: refusal tests for non-finite or negative capacity and a balance above capacity; the Wire row of the I/O matrix corrected.
  - Informed F8: item (b) recorded with sub-slice C (P11).
  - Informed F9: the `SupplyRoute` doc comment names the empty test.
  - Informed F10: A9, the offer's empty test with the lane held open by the inputs.
- **Round 2 (blind and informed rechecks, on `8301fe7e`): F1–F5 closed; three new items, all repaired (run log E14):**
  - N1 (High, both reviewers): a dust leftover kept a supply-limited source in every round. Now drained by rule in the first reservation and every round (P16), stated in §1; A12 is the two-source Run with a seed that rounds down, and its control.
  - N2 (Low): source → lanes list once per tick (P17).
  - Minor: A1d's exact magnitude equality now cites `SimulationEventKind.ElectricalPowered` (Magnitude: the remaining energy) and the producer's copy of the read's `Remaining`.
- **Round 3 (A12 rechecks, on `aaafd80b`): production fix and §1 text pass; A12 repaired (run log E16):**
  - R1 (informed, confirmed blind): A12's seed left dust once, so A12 passed on the defect. Seed now leaves dust twice, both guarded (P19).
  - Blind: tick 1 asserted directly (P20); the seed's tick length tied to the admitted cadence and every candidate validated (P21).

## Verification

**Commands** (executor: implementation owner; raw output under `.tools/engine-drive-source-settlement-evidence/`):
- Compiler-log builds per `docs/delivery-workflow.md#reproducible-local-verification` -- 0 warnings.
- `dotnet run --file tools/anvil/VerifyPolicy.cs -- --maintainability --project-root {project-root}` -- PASS, Coupling summary and both canaries.
- New-package registration check (wire field added).
- `git diff --check 4334a001` -- clean.
- Full local round with `CSHARP_STATIC_GATE_BINLOGS` and the browser deferral filter, under `caffeinate -i` -- 0 failed, Skipped 0; env log.

### Acceptance-to-test table

| Row | Test | Control / boundary | Run |
| --- | --- | --- | --- |
| A1 | `DriveRequestSplitTests.AGateWhoseConditionRunsDryStopsItsSourcePayingTheDriveFromTheNextTick` | as published | pass, k = 6 (E4, E5, E8) |
| A1d | `DriveRequestSplitTests.ADeviceGateWhoseConditionRunsDryStopsItsSourcePayingTheMotorFromTheNextTick` | as published | pass, k = 2 (E4, E5, E8) |
| A2 | `DriveRequestSplitTests.ASourceThatDrainsBelowItsMinimumPayableWorkStopsPayingTheDriveFromTheNextTick` | 2⁻¹⁸ / 2⁻¹⁹ seeded rows | pass, k = 48 (E4, E5, E8) |
| A3 | `DriveRequestSplitTests.AFullSourcePaysItsWholeOfferWhenANearlyEmptyHigherRatedSourceCannotPayItsShare` | B 60 W row | fails on rule 1 only (E4); pass with rule 2 (E5, E8) |
| A4 | `DriveRequestSplitTests.AWeakMotorBesideANearlyEmptyBatteryTurnsOnTheFullBatterysWholeOffer` | A alone; probe on rule 1 only | fails on rule 1 only, 0 rad/s (E4); pass, 8.889 rad/s (E5, E8) |
| A5 | `DriveRequestSplitTests.TwoDrivesOnOneSourcesLeftoverShareItInsteadOfEachTakingAllOfIt` | one drive alone turns | pass, both at rest; alone 6.000 rad/s (E11, E13) |
| A6 | `DriveRequestSplitTests.AnUnmetShareIsSplitOverTheDrivesOtherSourcesByTheirRatings` | window guard | pass, B ÷ C 2.0000, 71 ticks (E11, E13) |
| A7 | `DriveRequestSplitTests.AShareOneSourceCannotTakeGoesToTheDrivesOtherSourcesThatStillOffer` | C removed: at rest | pass, 6.000 rad/s (E11, E13) |
| A8 | `DriveRequestSplitTests.NothingIsReSplitWhenEveryLaneOfADriveIsShort` | B's balance kept | pass, 0 rad/s (E11, E13) |
| A9 | `DriveRequestSplitTests.AnEmptySourceOffersNothingToALaneTheTickInputsHoldOpen` | 2⁻¹⁸ seed charged | pass (E11, E13) |
| A10 | `DriveRequestSplitTests.AWeakMotorBesideANearlyEmptyBatteryTurnsOnTheFullBatterysWholeOffer` (reach, `AssertEmptyReachesEveryView`) | light lit the tick before; positive-residue guard | pass, empty at tick 46 holding 2.2089e-4 J (E17) |
| A11 | `WorkshopReadTests.ASourceReadIsRefusedUnlessItsCapacityIsFiniteNonNegativeAndHoldsItsBalance`, `WorkshopReadTests.AnAdvancedSourceReadIsRefusedWhenItsCapacityChanges`, `WireConformanceTests` | accepted rows | pass (E11, E13) |
| A12 | `DriveRequestSplitTests.ASourceWhoseWholeOfferIsGrantedLeavesTheUnmetPartToTheSourceStillOffering` | B removed: at rest; seed and cadence guards | pass, tick 1 0.0694 rad/s, 6.000 rad/s from tick 120 (E16) |
| Wire | `WorkshopWireFlatBuffersTests` electrical round trip | capacity and `Available` | pass (E4, E8) |

## Auto Run Result

Status: done. Published `5dde23ad` after SnapshotApproval Pass (Publication receipt below; run log E18). Merged with main `1571fbb9` at the publication token (merge commit and its full round in run log E17 and E18; P22). Round-3 A12 repair (P19–P21; run log E16), test and records only, in one commit after `aaafd80b`; full round 6 on it in run log E16. Round-2 repairs N1, N2 and the Minor item (Review Triage Log; run log E14) in a new commit after `8301fe7e`; affected classes 452 passed, Skipped 0; maintainability PASS; `git diff --check 4334a001` clean; full round 5 on that commit in run log E15. Earlier: full round 4 on `947982ed` (run log E13), 9,168 tests, 0 failed, Skipped 0. Review step skipped by direction: the coordinator reviews.

## Publication receipt — 19 December 2026

- SnapshotApproval: independent Pass on `5dde23ad0538f8311a1598c056504d569c8c5ee1` (the merge of `2a634fec` with origin/main `1571fbb9`); every finding closed, no blockers.
- Before the push, `git ls-remote origin refs/heads/main` returned `1571fbb922e3947fdea786f464164144e7437c93`; fast-forwarded `origin/main` `1571fbb9..5dde23ad` by SHA; after it, `git ls-remote origin refs/heads/main` returned `5dde23ad0538f8311a1598c056504d569c8c5ee1`.
- Full round on `5dde23ad` (run log E18): 8,177/374/332/131/17 = 9,031 passed, 0 failed, `Skipped: 0` (main `1571fbb9` 8,158/9,012, net +19); compiler proof 0 warnings, 0 errors; maintainability gate PASS; `git diff --check origin/main` clean. Hook 151/151.
- Remote CI, Pages artifact and deployment unverified (owner, 29 October). Browser qualification stays pending until the post-catalogue E2E phase.
