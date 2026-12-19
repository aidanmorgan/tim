---
title: 'A capture''s reaction pair is paid from its own offer, so an exactly rated jet still recoils'
type: 'bugfix'
created: '2026-12-19'
status: 'done'
baseline_revision: '429d76d5fc843cc8f364c53cb9914bff7e3bf985'
review_loop_iteration: 1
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

# engine-capture-reaction-exact-rating

Sprint key `engine-capture-reaction-exact-rating` ([scope](deferred-work.md#capture-reaction-exact-rating); coordinator, 19 December 2026). Run log: `run-logs/spec-engine-capture-reaction-exact-rating.md`. Checkout: worktree `.claude/worktrees/design-solver-docs`, branch `engine-capture-reaction-exact-rating`. Implementation owner: agent `a560b382b2463a764`, launched by the coordinator without isolation in worktree `design-solver-docs` (it plans, implements and hands off; the coordinator reviews; step-04 skipped by the coordinator's instruction).

<intent-contract>

## Intent

**Problem.** An airflow source rated at or below the power it delivers (force × flow speed) gives a rotary capture no reaction when its payer holds exactly the source's substep grant (an electrical lane, G_sub = rating × h; a shaft allowance): the capture's offer A_c·u takes the payer's whole amount, and the reaction pair's budget is capped at what the payer holds beyond every capture's offer, its own included (`WorkshopPhysicsEngine.RowAirflow.cs:278`), so it is 0. A fan on a cart blowing a held windmill never rolls back, and its source is debited nothing. A store-fed jet of the same rating recoils, so the outcome depends on the payer kind.

**Approach.** Keep the pair bounded by energy (Multi-Domain §4, Reaction, ruling E-2) and fix the accounting: the pair is paid from its own capture's offer. Each driving source's budget is its unspent part of the row's reserved share from the previous substep, at most its offer to the capture this substep; L2S reserves the pair's work on the payer and takes it off that offer, so the row's L4 share is what the offer leaves. One rule for every payer kind; stated in Multi-Domain §4.

## Boundaries & Constraints

**Always:**
- The pair's work stays bounded by the unspent share (E-2) and is reserved and debited (§7 Store & Drive Ledgers): pair work + the row's reserved share ≤ the capture's offer ≤ what the payer holds.
- One rule whatever the payer (store, lane, shaft allowance); no branch on payer kind; the `offers` headroom array is deleted, not kept beside the new rule.
- Engine code names sources, captures, payers and offers only (element-free). Tests follow `docs/testing-guidance.md`: Runs, cited literals, failure notes with the defect's predicted value, no production constants.

**Never:**
- Remove the energy bound on the pair (an unbounded pair lets a held rotor push a cart forever on an unbilled lane).
- Widen a bound to fit an outcome; every full-round outcome change is a finding with its gameplay reading.
- Change the blade-impulse timing (one substep after the row) or the unspent-share split.

## I/O & Edge-Case Matrix

| Scenario | Input / State | Expected Output / Behavior | Error Handling |
|----------|--------------|---------------------------|----------------|
| Exactly rated jet | cart rig held at 0 rad/s, jet 2 N × 5 m/s rated 10 W on a supply route (100 W, 1000 J source) | tick 1: cart momentum −12.5 mN·s (3 × 2 N ÷ 480); after 1 s about −2.0 N·s; the source pays the cart's kinetic energy | none |
| Over-rated jet (consistency) | same, rated 20 W | identical to the 10 W row | none |
| Jet rated below its delivered power | same, rated 6 W (force 6 W ÷ 5 m/s = 1.2 N) | tick 1: −7.5 mN·s; the source pays the cart's kinetic energy | none |
| No jet (control) | same, source disabled | no recoil, debit 0 | none |
| Resumed jet | switched rig at its authored 10 W, on 1–10, off 11–15, on from 16 | tick 16 recoil 12.5 mN·s (one substep late) | none |
| Receding cart, store-fed | `ARecedingCartsRecoilIsBoundByTheRowsUnspentShare` | unchanged: the recoil is bound by the unspent share | none |
| Offer bound binds (round 1) | static 0.1 N helper and a 19 N jet on a 100 kg cart receding at 4.5 m/s, one capture held at 0 rad/s (g = 3.5) | the row reserves 7 then 3 W × h alternately, the pair averages 5 W: −0.554 N·s over 0.5 s; the stores pay ≤ the 5 J of offers; jet off: no recoil, no debit | none |
| Two captures (round 1) | distinct sources (2 N and 1 N carts receding at 3 m/s) and one source feeding two captures (sample weights 0.1 and 1), both declaration orders | each cart recoils b·Ω²·h ÷ 3 m/s a substep (−0.160, −0.040; shared −0.161 N·s over 0.75 s); each store pays 3 m/s × its cart's momentum | none |
| Pair budget (round 1) | `PairBudget` on offer < unspent, unspent < offer, absent source | offer; unspent; 0 | none |

</intent-contract>

## Code Map

- `CuriousContraptions.Simulation/WorkshopPhysicsEngine.RowAirflow.cs` -- `RowAirflowStep` (:102-108, the `offers` headroom array to delete), `RowCaptureStep` (:224-253, records each capture's consumer range), `ApplyCaptureReaction` (:264-292, the pair budget, reservation and offer reduction).
- `CuriousContraptions.Simulation/Rows/AirflowStep.cs` -- `CaptureConsumers` (:75-99): one consumer per driving source, energy A_c,s·u_s, sources appended in the same order (read-only; reused for the source of each consumer).
- `CuriousContraptions.Simulation/Rows/CaptureReactions.cs` -- `Commit` splits the unspent share by the consumers' (now reduced) energies; doc comments name the budget rule; a small static for the per-source budget keeps `ApplyCaptureReaction` simple.
- `CuriousContraptions.Simulation/Rows/BudgetResolver.cs` -- L4 reads `ConsumerEnergy` from the intake's consumer column (read-only: it does not clamp by the payer, so the offer must already fit).
- `CuriousContraptions.Simulation/Rows/DriveLedger.cs` -- `Debit` clamps `Amount` at 0 (read-only: an over-reservation would be unpaid energy, hence the invariant).
- `CuriousContraptions.Simulation/WorkshopPhysicsEngine.RowCapture.cs:229-246` -- the consumer column is cleared at L2S and handed to the assembler after the airflow step (read-only).
- `CuriousContraptions.tests/RotaryCaptureRowTests.cs` -- `ACartMountedSourcesRecoilStartsOneSubstepAfterItsJet` (:91-100, becomes the electrically fed rating theory with the energy row), `AResumedJetsRecoilStartsOneSubstepAfterIt` / `SwitchedCartMomentum` (:408-464, back to 10 W), `CartRig` (:479).
- `docs/design/multi-domain-simulation.md:62` -- Rotary Capture, *Reaction* and *Bound*: the budget clause and E_c.
- Records: `_bmad-output/implementation-artifacts/deferred-work.md` (`#capture-reaction-exact-rating`), `sprint-status.yaml`, `TODO.md`.

**Capability probe** (read-only planning scout, run log E4). Capabilities, all present: the pair scale `CaptureReactions.PairScale` (`TheReactionPairIsScaledToItsBudget`); the unspent-share record `CaptureReactions.Commit`/`Shares` (`ARecedingCartsRecoilIsBoundByTheRowsUnspentShare`); the consumer set `AirflowStep.CaptureConsumers` and its column reaching L4 (`WorkshopPhysicsEngine.RowCapture.cs:230,246`, `BudgetResolver.Resolve`; `FromRestTheRowSpinsTheRotorUpAndTheStorePaysItsWork`); L8's receiver debit `DebitAirflowReceivers` (`WorkshopPhysicsEngine.RowLedger.cs:81`; the new debit rows); electrical lanes `LedgerProvision.Payer` and the harness pieces `LawScene.ElectricalAirflow(power)`, held source enable and `PhysicsGpuAbi.ReadElectrical` (`AResumedJetsRecoilStartsOneSubstepAfterIt`, `ADisabledSourcesJetDrivesNothingAndBillsNothing`). Direct consumers: only `WorkshopPhysicsEngine.RowAirflow.cs` reads `_captureOffers`, `_rowSourceConsumers` (at L2S) and `_captureSources`; the "captures' offers" clause appears only in `multi-domain-simulation.md:62`, the code comments and the switched Run's comment. Open decisions: none. Missing capabilities: none.

**Shape and tier.** Engine slice, single defect, no element; engine review tier (solver ledger and `docs/design`); no data-only path.

**Design answers** (element-free guide §6):
1. Delivered: a capture reacts on the nozzle of a jet whose payer holds exactly its grant; Multi-Domain §4 Reaction; every other capture outcome retained.
2. Reusable: the existing pair budget (E-2) and offer accounting; no new primitive.
3. Declared: nothing new; sources, captures and payers as compiled today.
4. Executes: L2S airflow step → pair scaled within min(unspent, own offer) → reserved on the payer and taken off the capture's consumer energy → L4 resolves the row from the reduced offer → L8 debits the pair with receiver work.
5. Owners: L2S owns the reservation and the consumer column; no Run/Reset/save/load state added (the unspent records keep their Keep/Discard).
6. Generality: three ratings (over, exact, below) and a disabled control, both declaration orders on the exact row, the store-fed receding control unchanged; expectations from the jet's force, h and cart mass.
7. Deleted: the `offers` headroom array (`_captureOffers`) and its "beyond the captures' offers" clause in code and design.
8. Uncertain: none open.

## Tasks & Acceptance

**Execution:**
- `CuriousContraptions.Simulation/WorkshopPhysicsEngine.RowAirflow.cs` -- delete the `offers` array; keep each capture's consumer range and source column; budget each driving source by min(unspent, its offer to this capture); reserve the pair's work and subtract each part from that consumer's energy -- the pair is paid within the capture's offer.
- `CuriousContraptions.Simulation/Rows/CaptureReactions.cs` -- the per-source budget static and doc comments stating the rule.
- `CuriousContraptions.tests/RotaryCaptureRowTests.cs` -- the rating theory (20, 10 both orders, 6, disabled) with tick-1 recoil, 1 s momentum and debit ≈ kinetic energy; the switched Run back to 10 W.
- `docs/design/multi-domain-simulation.md` -- state the rule in *Reaction* and E_c in *Bound*.
- Records -- contract, run log, deferred-work, sprint-status, TODO.

**Acceptance Criteria:**
- Given the held cart rig with an electrically fed jet rated 10 W, when it runs one tick, then the cart's momentum away from the windmill is 12.5 mN·s ± 2 mN·s (defect: 0; first-substep reaction 16.7).
- Given the same rig rated 20 W, then the same 12.5 mN·s ± 2 mN·s (consistency with the over-rated rig).
- Given the rig rated 6 W, then 7.5 mN·s ± 1 mN·s (defect: 0; first-substep 10.0).
- Given the rig with its source disabled, then 0 ± 1 mN·s and the source is debited exactly 0.
- Given each powered row run 1 s, then the jet source's total debit is at least the cart's kinetic-energy gain (no ledger allowance: the source's only charges are a drive row's and receiver work) and at most 1.5 × it (defects: a recoil on an unbilled lane, debit 0; the pair charged twice, about 2 × the gain; the jet's offer billed, about 10 J), and the cart's momentum is within 25 % of the jet's force × 479/480 s (defect: the fan rolls back at half its force).
- Given the offer-bound rig (round 1), when it runs 0.5 s, then the cart's momentum change is −0.554 ± 0.08 N·s (defect: the pair not taken off the offer, −0.775 N·s), the two stores pay at most 5 J, and with the cart's jet off the cart keeps its momentum within ±0.01 N·s and nothing is paid; both declaration orders.
- Given two captures (round 1), distinct sources or one source feeding both, in both declaration orders, then each cart's recoil is within 10 % of its captures' b·Ω²·h ÷ 3 m/s summed over 359 substeps and each store's debit within 10 % of 3 m/s × its cart's momentum (defects: a wrong capture slice, recoil 0 or 37 % less; a pair reserved on another capture's payer, 0.60 and 0 J for 0.48 and 0.12 J).
- Given `PairBudget`, then it returns the offer when the offer is below the unspent share, the unspent share when it is below the offer, and 0 for a source the consumer set does not name.
- Given the switched rig at its authored 10 W, then the resumed tick recoils 12.5 mN·s ± 2 mN·s.
- Given the full local round, then every outcome change is reported with its gameplay reading.

**Acceptance-to-test table:** in Verification.

## Implementation Notes

- Planning: the implementer's self-check against the eight answers above (engine tier; no element identity in the change). Planning Scoped Pass — coordinator, 19 Dec 2026, recorded after implementation: the eight design answers are complete and element-free (informed reviewer's assessment, round 1). Disclosure: this Pass was recorded late, after the implementation it should have preceded.
- Workflow: steps 01-03 of the rendered Auto workflow; the coordinator launched this agent as the implementation owner and said not to re-delegate, so step-03's context-free implementer was not launched (self-dispatch, run log E1); the status went from `draft` to `in-review` at handoff without the intermediate `ready-for-dev` and `in-progress` writes (run log E6).
- Self-check of the full owned diff from `429d76d5` (protocol handoff): one rule (pair budget within its capture's offer), the payer-wide `offers` array deleted with its comment, no new state beyond each capture's consumer range; the capture source column is now substep-wide so each capture's sources slice it. No simplification left.
- Legacy deleted: `_captureOffers` and the "beyond the captures' offers" budget clause (code and Multi-Domain §4); `SwitchedCartMomentum` replaced by `ElectricCart`; the switched Run's 20 W workaround.

## Spec Change Log

- D1. Decided 19 December 2026 by implementer under owner delegation: **the pair stays bounded by energy.** Multi-Domain §4 Reaction (ruling E-2) ties the pair's work to the row's unspent share; without the bound a held rotor pushes a cart forever on an unbilled lane (free energy, §7 Store & Drive Ledgers). Run log E2.
- D2. Decided 19 December 2026 by implementer under owner delegation: **the pair is paid from its own capture's offer.** Budget per driving source = min(unspent part, its offer to the capture this substep); the work is reserved on the payer and taken off that offer before L4, so pair + row share ≤ offer ≤ payer amount for every payer kind; the payer-wide `offers` headroom is deleted. Run log E2.
- D3. Decided 19 December 2026 by implementer under owner delegation, **flagged for the coordinator's veto: the energy acceptance uses §7 Store & Drive Ledgers, not `IslandEnergyEnvelope`.** The envelope reads sets with W_paid = 0 and no airflow, and `Read` throws without a contact event, so no Run of this paid, contact-free rig can satisfy it; the paid-scene row asserts the jet source's debit within half of the cart's kinetic-energy gain. Run log E2.
- D4. Decided 19 December 2026 by implementer under owner delegation: **acceptance rows join the existing one-tick lag theory**, electrically fed (20 W, 10 W in both orders, 6 W, source held off), each also run 1 s for the held recoil and the debit; the store-fed lag rows are replaced (store-fed recoil stays in `ACartMountedSourceRecoilsOnlyFromTheRowsDrivingPart`). The 6 W boundary is the spin-up Run's existing under-rated row. Net cases +3.
- D3 ruling. Coordinator decision 19 Dec 2026 under owner delegation: **D3's substitution is accepted, with the bound tightened** to §7's own inequality: the debit is at least the cart's kinetic-energy gain less only the named Σ|λ|·ε_v allowance, and at most 1.5 × the gain (defect named: the pair charged twice).
- D5. Decided 19 December 2026 by implementer under owner delegation: **the binding offer bound is staged with two sources on one capture.** With one source the energy term binds only where p·Ω exceeds the flow speed (offer R₀·u·h against b·Ω²·h = p·Ω·R₀·h, and p·Ω stays below the branch's slip), so only on a nozzle closing on the rotor, while the pair does positive work, and so draws on the offer, only on a receding one; with the rotor held the pair's wanted work is at most R₀·h·v, below the offer's headroom R₀·h·(u − p·Ω). The round-1 item's literal staging (one receding source with offer < b·Ω²·h) is therefore not reachable. A static helper source keeps p·Ω near its slip of 5 m/s while the receding cart's jet drives, so taking the pair off the offer makes the row's energy term bind and the subtraction at `WorkshopPhysicsEngine.RowAirflow.cs` (`consumers[k] = consumers[k] with { Energy = … − part }`) decides the recoil: predicted −0.554 N·s with it, −0.775 N·s without (the pair is budget-bound, its wanted work 1.22 × its budget). Run log E7.
- D6. Decided 19 December 2026 by implementer under owner delegation: **item 8 (a store paying both a capture and a drive) cannot be staged.** No drive is paid by a store: L4's drive rows take only their grant lanes as consumers (`LedgerProvision.Assign`), and the only rows that name a store payer are `FiniteWorkActuator` and `ContactWork` releases (`FiniteWorkAdmission.cs:114`, `ContactRowAssembly.cs:200`), which `BudgetResolver.Resolve` skips. A capture's store offer is bounded by the source's store share, granted from the store's unreserved balance (`ShareAirflowStores`), and every other reservation on that store in L2S (other receivers, the reaction pair) is inside the same share; the one consumer that reads the store after L4, a `ContactWork` kick, splits what L4's reservations left and is already a regression Run (`ACapturesSmallerStoreKeepsForAKickOnlyWhatItsOfferDoesNotReserve`). No over-reservation is reachable; no code change. Observation for the coordinator: the store-payer branch of `BudgetResolver.Resolve` (want, B_share) is reached by no current row family. Run log E7.
- D7. Decided 19 December 2026 by implementer under owner delegation: **the cart rig's pieces are shared helpers** (`CartBodies`, `Guide`, `Driver`, `Hold`, `HeldCapture`; `CaptureRotor` takes a centre), so the new rigs reuse the held-rotor assembly; `CartRig` declares the same bodies and joints in the same order as before.
- Rulings on round 1's report. Coordinator decision 19 Dec 2026 under owner delegation: D6 (item 8 not stageable) and D5 (the two-source rig) are accepted; the unreached store-payer branch of `BudgetResolver.Resolve` is to be settled in this slice by one follow-up commit on `cc3c1ebd`.
- D8. Decided 19 December 2026 by implementer under the coordinator's ruling: **case (b), the store-payer branch is intended behaviour and stays, recorded as a Coordinator exception.** Multi-Domain §1's [drive ledger](../../docs/design/multi-domain-simulation.md#drive-ledger) states that a row's payers may include "a store its balance share $B_{\text{share}}$", and, in the store's reservation order, that "the store's other L4 budgeted rows reserve their shares of the balance left, each at most its *want*", split by demand, a drive's demand its rated power × h; Physics Core §7 Store & Drive Ledgers requires every budgeted row to obey that ledger. So the design states store-paid drives as intended, beyond today's release paths. No delivered element can stage one: `RevoluteDriveDeclaration` and `PrismaticDriveDeclaration` name no store, drive rows take only grant lanes (`LedgerProvision.Assign`), and the only store-payer rows are the two release families `Resolve` skips. Sub-slice C reached the same keep decision on 19 December 2026 (`deferred-work.md#store-paid-drive-branch`, owner `ENGINE-SUPPLY-DEMAND`). Recorded under `deferred-work.md#kernel-branch-reachability` with its converting condition: the first element that store-pays a drive. No code or `docs/design` change.

## Review Triage Log

- Round 1 (coordinator, 19 Dec 2026; informed and blind reviewers on `24fbe47c`, both Fail on verification gaps, production code found correct). All findings fixed in one batch:
  - Informed F1 / blind 1 (High), the binding bound untested: `AReactionPairPaidFromItsOfferLeavesTheRowOnlyTheRest` (D5), with its jet-off control and the offers' energy bound.
  - Informed F1 / blind 5, `PairBudget` rows: `ASourcesPairBudgetIsItsUnspentShareAtMostItsCurrentOffer` (offer < unspent, unspent < offer, absent source).
  - Informed F2, energy band: debit ≥ the cart's gain − Σ|λ|·ε_v, ≤ 1.5 × the gain, defect named (D3 ruling).
  - Blind 2, two captures: `EachCapturePaysItsReactionPairFromItsOwnConsumers` (distinct sources and one shared source, both orders).
  - Informed F3, 1 s band: [0.75, 1.25] × F·479/480 s (the fan rolling back at half its force); the sibling `ACartMountedSourceRecoilsOnlyFromTheRowsDrivingPart` now ±0.5 N·s on both rows, inside half of each row's own defect gap (1.99 N·s at 0 rad/s; 7 N·s at 18 rad/s, where a non-reacting nozzle also reads 0).
  - Blind 3, redundant range: one start index and a count; the source column is parallel to the consumer column, checked once per substep.
  - Blind 4 / informed F4, stale comments: `CaptureReactions.cs` (the record, `Commit`, `Draw`, the share record) and `WorkshopPhysicsEngine.RowLedger.cs` now say the split is by the parts of E_c (the reduced offers) and the pair is capped at and paid from the current offer. At :26–27 of the reviewed file the resisting-part and per-declaration record sentences are accurate and unchanged; the stale clause there was the wrap from :25 ("bounded by and charged to those unspent parts"), now rewritten.
  - Recheck (19 Dec 2026): both rechecks closed every round-1 finding on `cc3c1ebd`; the informed recheck passed it. Blind recheck Low, a wrong residual derivation in `ACartMountedSourcesRecoilStartsOneSubstepAfterItsJet`: `DriveLedger.Debitable` grants the |λ|·ε_v allowance only to holding and release rows, the capture row is a drive row (allowance 0), the pair is billed as receiver work and the rotor's holding drive is paid by its own 300 W source. Coordinator decision 19 Dec 2026 under owner delegation: assert debit ≥ ΔK with no residual term and debit ≤ 1.5 × ΔK, the comment stating why the allowance is 0; a failure would be an engine finding (the battery under-billing the cart), never a margin. Fixed in the follow-up commit: the `residual` constant is deleted and the comment rewritten.
  - Disclosed: the offer-bound rig's energy bound (stores ≤ 5 J) also holds for the defect (about 3.5 J), so the recoil is the discriminating assertion; in the shared two-capture rig one store pays both captures, so only its total is observable there, and per-capture payment is asserted in the distinct-source rig.
  - Blind, unconfirmed over-reservation (store paying a capture and a drive): not stageable, reasoning in D6; no change.
  - Informed F5: the full round reruns on the amended committed SHA from a clean tree, with raw `git diff --check` and per-build warning counts (run log E7). Informed F6: planning Scoped Pass recorded (Implementation Notes, late). Informed F7: implementer identity recorded (header). Informed F9: resolved.

## Verification

**Commands** (executor: implementer; toolchain `~/.local/share/tim-toolchain`): compiler-log builds, maintainability gate (raw output `.tools/capture-reaction-evidence/`), affected `RotaryCaptureRowTests`, `git diff --check 429d76d5`, the full local round with `CSHARP_STATIC_GATE_BINLOGS` and an env log -- expected: 0 warnings, gate PASS, 0 failed, Skipped 0.

**Round-1 results** (run log E7): affected `RotaryCaptureRowTests` 43/43 (34 + 3 `PairBudget` rows + 2 offer-bound rows + 4 two-capture rows). The compiler-log builds, the maintainability gate, `git diff --check` and the full local round run on the amended committed candidate from a clean tree; their raw output and the SHA they ran on are in `.tools/capture-reaction-evidence/` and the coordinator's review record, since recording them here would change the commit they qualify. The E5 results below are superseded for the round-1 candidate.

**Results** (run log E5; invalidated by any change to production or test sources, the test project or the toolchain):
- Compiler-log capture (playtest, solution, web, two tools; logs `~/.local/share/tim-toolchain/logs/capture-reaction-exact-rating/`): 0 warnings, 0 errors.
- Maintainability gate: violations 0 (metrics 0, coupling 0), both canaries PASS, `Coupling dependencies:` contract 4673, model 4, intrusive 0. PASS.
- Affected `RotaryCaptureRowTests`: 34/34. `git diff --check 429d76d5`: clean.
- Full local round: 0 failed, Skipped 0; CuriousContraptions.tests 8,180 (baseline 8,177, +3), total 9,034 (baseline 9,031, +3); no other test's outcome changed.

**Acceptance-to-test table** (all in `RotaryCaptureRowTests`, run in the full round, E5):

| Row | Test (theory row) | Control / boundary inline | Observed |
|---|---|---|---|
| Exactly rated jet recoils 3 × 2 N ÷ 480 in tick 1 | `ACartMountedSourcesRecoilStartsOneSubstepAfterItsJet(10, 2, .002, false/true)` | both declaration orders; 1 s momentum; debit vs kinetic energy | −12.5 mN·s; −1.992 N·s; debit 20.3 mJ for 19.8 mJ |
| Consistent with the 20 W rig | same, `(20, 2, .002, false)` | — | identical to the 10 W row |
| Boundary: rated below delivered power | same, `(6, 1.2, .001, false)` | 1 s momentum; debit | −7.5 mN·s; −1.198 N·s; debit 7.32 mJ for 7.17 mJ |
| Control: no jet, no recoil | same, `(10, 0, .001, false)` (source held off) | debit exactly 0 | 0; 0; 0 J |
| Energy (§7 Store & Drive Ledgers, D3) | the debit assertion of each powered row | unbilled-lane defect (0) and offer-billing defect (≈10 J) both outside | within 2.1 % of the kinetic gain |
| Resumed jet at the authored 10 W | `AResumedJetsRecoilStartsOneSubstepAfterIt(false/true)` | paused-ticks precondition | paused 0; tick 16 −12.5 mN·s |
| Unspent-share bound kept (store-fed) | `ARecedingCartsRecoilIsBoundByTheRowsUnspentShare` (unchanged) | held at Ω/2 ratio | passes unchanged |
| Full round outcome changes | full local round | — | none (E5; round 1 in the review record) |
| Offer bound binds (round 1) | `AReactionPairPaidFromItsOfferLeavesTheRowOnlyTheRest(false/true)` | jet off: no recoil, no debit; stores ≤ 5 J | −0.5496 N·s (predicted −0.554); stores 2.48 J; off 0, 0 J |
| Two captures (round 1) | `EachCapturePaysItsReactionPairFromItsOwnConsumers(shared, reversed)` | both orders | distinct −0.1579 / −0.0397 N·s (predicted −0.1596 / −0.0399), debits 0.475 / 0.119 J; shared −0.1596 N·s (predicted −0.1612), debit 0.480 J |
| Pair budget (round 1) | `ASourcesPairBudgetIsItsUnspentShareAtMostItsCurrentOffer` | absent source | 0.2, 0.2, 0 |

## Auto Run Result

Status: done. Implemented and verified by the implementation owner (steps 01-03); step-04 review is the coordinator's, so no review verdict or Final diff scope check is recorded here. SnapshotApproval and publication are in the receipt below. Deferred gates: browser qualification pending until the post-catalogue E2E phase.

## Publication receipt — 20 December 2026

- SnapshotApproval Pass on `678536b9d0e15c3a28db0235fcfc85eef4b8122c` (coordinator, 20 December 2026), the records commit on merge `dd8d093f51bd8ca24f297bd4f90f8938f36c364f` (parents follow-up `79eb3e12` and origin/main `198cc979`).
- `git ls-remote origin refs/heads/main` before the push: `198cc979feb3fb5a722c7fd2f9eae790c21186cc`; `git merge-base --is-ancestor 198cc979 678536b9`: true. `git push origin 678536b9d0e15c3a28db0235fcfc85eef4b8122c:refs/heads/main`: `198cc979..678536b9`. `git ls-remote` after: `678536b9d0e15c3a28db0235fcfc85eef4b8122c`.
- Full local round on `dd8d093f` (evidence `.tools/capture-reaction-evidence/merged-*`, `merged-full-round-env.log` HEAD `dd8d093f`, `git status --short` empty): WorkerAotGuard 17, Coverage 131, BundleElements 332, E2eRunner 374, `CuriousContraptions.tests` 8,172 = 9,026; 0 failed, `Skipped: 0` in every project. The five compiler-log builds (playtest, solution, web, CheckStagedTests, VerifyPolicy) 0 warnings, 0 errors; maintainability gate PASS, violations 0; `git diff --check origin/main` clean. `678536b9` adds only run-log lines to `dd8d093f`; its hook passed 151/151, `Skipped: 0`.
- Remote build, Pages artifact and deployment are unverified (owner instruction, 29 October 2026: no CI wait). Browser qualification is pending until the post-catalogue E2E phase.
