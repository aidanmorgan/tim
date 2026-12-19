# Run log: engine-capture-reaction-exact-rating

Append-only run log of [the contract](../spec-engine-capture-reaction-exact-rating.md). Raw output is under `.tools/capture-reaction-evidence/` (gitignored).

## E1 — entry and session environment (19 December 2026, implementation owner)

- Checkout `.claude/worktrees/design-solver-docs`, branch `engine-capture-reaction-exact-rating`, at `429d76d5fc843cc8f364c53cb9914bff7e3bf985` (origin/main); clean at entry (`git add --refresh` left it clean).
- Toolchain (pinned, `~/.local/share/tim-toolchain`): .NET SDK 10.0.403 with wasm-tools, Node v26.12.1.
- BMAD entry check (Auto route): structural findings 0. Render: `_bmad/render/bmad-build-auto/design-solver-docs-b8902e4ecc87/63e374bd5b3db032b596/workflow.md` (steps 01-03 followed; step-04 review skipped, the coordinator reviews).
- Self-dispatch: the coordinator launched this agent as the implementation owner and said not to re-delegate, so no separate implementer subagent was launched.
- Policy read: AGENTS.md, `docs/testing-guidance.md` (all), the loop protocol (slice record, handoff, gates), the project engineering contract, the element-free design guide, role cards (implementation owner, planning scout), the scope entry `deferred-work.md#capture-reaction-exact-rating`, Multi-Domain §4 Airflow source and Rotary Capture rows, Physics Core §7 Store & Drive Ledgers.

## E2 — reads and design (before any run)

- **Defect path.** `RowAirflowStep` sums every capture consumer's energy A_c,s·u_s per payer (`offers`), and `ApplyCaptureReaction` budgets each driving source at min(unspent, Unreserved(payer) − offers[payer]). An electrical lane's amount is G_sub = rating × h; a jet with rating ≤ F·u is allocated A_c = min(F, P/u)·h, so its offer A_c·u = P·h = the lane's whole amount and the budget is 0. A store payer's amount is the store balance, so the same jet fed by a store recoils (`ACartMountedSourceRecoilsOnlyFromTheRowsDrivingPart`, rated exactly 10 W by `LawScene.Airflow`'s default power, recoils −1.99 N·s).
- **Why the cap was wrong.** L4 reserves only the row's share λ_cap·(|Ω| + ε_v) ≤ the offer (held rig: b·Ω²·h = 4 W·h of a 10 W·h lane); excluding the capture's own whole offer from the pair's budget double-counts it. `BudgetResolver.Resolve` does not clamp a consumer's energy by its payer and `DriveLedger.Debit` clamps the amount at 0, so any fix must keep reservations within the amount.
- **Decision D1 (keep the bound).** Removing the energy bound lets a held rotor push a cart on an unbilled lane forever (pair work never debited, or overdrawn and clamped): free energy (§7 Store & Drive Ledgers); ruling E-2 ties the pair to the row's unspent share and `ARecedingCartsRecoilIsBoundByTheRowsUnspentShare` discriminates on it.
- **Decision D2 (accounting).** The pair is paid from its own capture's offer: budget_s = min(unspent_s, offer_c,s this substep); L2S reserves the work on the payer and subtracts each source's part from that capture's consumer energy before L4, so pair + row share ≤ offer ≤ payer amount. One rule for store, lane and shaft payers; the `offers` headroom array is deleted.
- Advisor consulted once before writing: keep the bound, pay the pair within its own capture's offer, never let a payer's reservations exceed its amount; flag the energy-envelope substitution (D3, Spec Change Log).

## E3 — predictions (before any run)

- Held cart rig (100 kg cart, rotor held at 0 rad/s, jet 2 N × 5 m/s on a supply route from a 100 W, 1000 J source), tick 1: 20 W and 10 W both −12.5 mN·s (3 substeps × 2 N ÷ 480 Hz; the 10 W row is 0 on the baseline); 6 W: force 6 W ÷ 5 m/s = 1.2 N, −7.5 mN·s (0 on the baseline); disabled: 0, debit 0.
- 1 s (120 ticks): cart momentum −F·(479/480) s: −1.996 N·s (2 N), −1.198 N·s (1.2 N); cart kinetic energy p²/(2·100 kg): 19.9 mJ and 7.2 mJ. Jet debit = pair work: the cart's gain plus the rotor's linear K₂ that its static support absorbs, ½(F·h)²/10 kg per substep, 0.42 mJ (2 N) and 0.15 mJ (1.2 N) over 479 substeps, plus the row's work on a rotor held near 0 (about 0): about 20.3 mJ and 7.4 mJ.
- Resumed jet at 10 W: paused ticks 0 ± 1 mN·s, tick 16 −12.5 mN·s.
- Store-fed rigs (`CartRecoil`, receding cart, spin-up, approaching nozzle): unchanged; the store payer's headroom already covered the pair, the rows' caps are bound by b·|Ω|·h (or, approaching nozzle, the pair brakes and reserves nothing), so the reduced offer does not bind.
- Full round: the catalogue Fan is rated exactly force × 12 m/s, so an electrically or shaft-fed Fan blowing a Windmill gains the pair it lacked; on static mounts the impulses land on static bodies (no change); on a dynamic nozzle or windmill frame the bodies are now pushed apart by up to the blade force. Any such changed outcome is reported with its gameplay reading.

## E4 — capability probe (planning scout, read-only)

- One read-only planning scout (Planning scout card) returned the four lists, recorded in the contract's Code Map. Its gaps, closed by the owner's own reads: `DebitAirflowReceivers` is at `WorkshopPhysicsEngine.RowLedger.cs:81`; `PhysicsGpuAbi.ReadElectrical` is already exercised by `ADisabledSourcesJetDrivesNothingAndBillsNothing` (the scout reported no test use); `BudgetResolver.Resolve` reads consumer energies through `ConsumerEnergy`. No missing capability, no open owner decision; engine tier (Simulation, Rows, the engine test project and `docs/design` are off the data-only allow-list).
- Planning verdict: ready-for-dev on the contract's eight answers.

## E5 — implementation, observations and handoff checks

- Production: `WorkshopPhysicsEngine.RowAirflow.cs` (the `offers` array deleted; each capture's consumer and source range kept; the pair budget, reservation and offer reduction) and `CaptureReactions.PairBudget`. Design: Multi-Domain §4 Rotary Capture, *Bound* (E_c less the pair's work) and *Reaction* (the budget clause). Tests: `RotaryCaptureRowTests` (rating theory, `ElectricCart`, the switched Run at 10 W).
- Affected run (`dotnet test CuriousContraptions.tests --filter FullyQualifiedName~RotaryCaptureRowTests`): 34/34. Raw: `affected-rotary.log`, observed values in `affected-rotary.trx`.
- Predictions against observations: 10 W and 20 W tick 1 −12.5 mN·s predicted, −12.49996 mN·s observed (identical rows); 1 s −1.996 N·s predicted, −1.9919 N·s observed; kinetic 19.9 mJ / debit 20.3 mJ predicted, 19.84 mJ / 20.25 mJ observed. 6 W: −7.5 mN·s, −1.198 N·s, 7.2 / 7.4 mJ predicted; −7.5 mN·s, −1.1975 N·s, 7.17 / 7.32 mJ observed. Disabled: 0, 0, 0 J as predicted. Resumed: paused 0, tick 16 −12.496 mN·s. The baseline values of the 10 W and 6 W rows (0 recoil, 0 debit) are the R4 probe's (`deferred-work.md#capture-reaction-exact-rating`), not rerun.
- Compiler-log capture builds (the five named logs under `~/.local/share/tim-toolchain/logs/capture-reaction-exact-rating/`): 0 warnings, 0 errors. Raw: `capture-builds.log`, `session-env.log`.
- Maintainability gate (`dotnet run --file tools/anvil/VerifyPolicy.cs -- --maintainability --project-root <checkout>`): violations 0 (metrics 0, coupling 0), both canaries PASS, contract 4673, model 4, intrusive 0. Raw: `maintainability-gate.log`.
- `git add -N` on the two new records, `git diff --check 429d76d5fc843cc8f364c53cb9914bff7e3bf985`: clean.
- Full local round (`dotnet test CuriousContraptions.slnx -c Debug -f net10.0 --no-build --no-restore` with the generated deferral filter, `CSHARP_STATIC_GATE_BINLOGS` set): 0 failed, Skipped 0 in every project; WorkerAotGuard 17, Coverage 131, BundleElements 332, E2eRunner 374, CuriousContraptions.tests 8,180; total 9,034 against the baseline 8,177 / 9,031 (+3, the theory's added rows). No other test's outcome changed, so the predicted Fan/Windmill change shows in no current scene. Raw: `full-round.log`, `full-round-env.log`.

## Close note

- Recurring finding classes from earlier slices: none found by the owner (no review ran in this lane).
- Defects left unresolved: none. Each airflow source pays through its own lane (`AirflowStep.Lane(source)`) or its store share, so one source's capture offers never exceed what its payer holds; the pair now stays within its capture's offer.
- Capabilities found missing late: none.

## E6 — corrections after the first candidate commit `4f5a8649` (records and design wording only)

- E1 said steps 01-03 were followed; step-03 was read only after `4f5a8649`. Applying it now: its Baseline (`baseline_revision` 429d76d5 recorded before any change) held; its context-free implementer was not launched (self-dispatch, E1); its `ready-for-dev` and `in-progress` status writes were not made (the contract went from `draft` to `in-review` at handoff); its Verify read the owned diff (`git diff` of the production files, E5) and ran the Verification commands (E5); its Matrix Test Audit holds: every I/O matrix row has a test that ran and passed in the full round (contract acceptance-to-test table).
- Anvil exact-text disclosure: the run-log write that added E4, E5 and the close note applied text different from the text validated (the validated close note held a shared-lane overdraw paragraph, withdrawn because each source pays through its own lane); this entry's write was validated on its exact text, and the file as written was then scanned with `anvil check` (no findings).
- E5's "the predicted Fan/Windmill change shows in no current scene" overclaims: no pass/fail outcome in the full round changed; other tests' measured values were not compared.
- The contract's planning line is reworded to a self-check (the planning auditor's Scoped Pass is the coordinator's); Multi-Domain §4 *Payment* and *Reaction* now split the row's debit and its unspent share by the sources' parts of E_c (the reduced offers defined in *Bound*), one rule with the code. No build input changed, so E5's builds, gate and round stand.

## E7 — review round 1 fix batch (19-20 December 2026, implementation owner)

- Input: coordinator round 1 on `24fbe47c` (items 1-9; contract Review Triage Log). Base unchanged (`429d76d5`); no merge of main, per the coordinator's publication note.
- Production: the capture range is one start and a count (the capture source column is parallel to the consumer column, checked after the capture loop with a typed `InvalidOperationException`); comments in `CaptureReactions.cs` and `WorkshopPhysicsEngine.RowLedger.cs` reworded to the parts of E_c and the current-offer cap. No behaviour change intended.
- Item 1 design (contract D5), derived before any run: for one source, b·Ω²·h = p·Ω·R₀·h with p·Ω below its slip, and the offer is R₀·u·h, so the energy term binds only for slip > u (a closing nozzle), while the pair's work is positive only on a receding nozzle; with the rotor held the pair's wanted work, at most R₀·h·v, never exceeds the offer's headroom R₀·h·(u − p·Ω) because v < u − p·Ω. Two sources lift p·Ω to the static helper's slip.
- Item 8 reasoning (contract D6): drives are paid only through grant lanes; store payers name only release rows that L4's main loop skips; not stageable.
- Predictions (before the runs): offer-bound rig −0.554 N·s over 0.5 s (rule; −0.775 N·s without the offer subtraction), stores 2.49 J, jet off 0 and 0 J; two captures, distinct −0.1596 and −0.0399 N·s with debits 3 m/s × those (0.479, 0.120 J), shared −0.1612 N·s, debit 0.483 J; `PairBudget` 0.2, 0.2, 0.
- First build: one compile error in the new rig (an energy-store list's `Count` is a method), fixed by reading the two stores by id. First run: the shared two-capture rows refused at admission ("Receiver sample weights must sum to one"); the light capture now carries 0.1 on its jet-side sample and 0.9 on a sample 1 m above the rotor, outside the jet's cone (radius at most 0.85 m over the Run). Both corrections changed the rig, not an expectation.
- Observations (`round1-affected.log`, `round1-affected.trx`): 43/43. Offer-bound −0.5496 N·s in both orders (0.8 % from the prediction), stores 2.48 J, jet off 0 N·s and 0 J. Distinct −0.1579 and −0.0397 N·s (1.0 % and 0.4 % from the predictions), debits 0.4749 and 0.1194 J (3 m/s × momentum: 0.4737, 0.1191 J). Shared −0.1596 N·s (1.0 %), debit 0.4797 J (0.4788 J). The rating theory is unchanged in value (10 W and 20 W 1 s −1.9919 N·s, debit 20.25 mJ for 19.84 mJ; 6 W 7.32 mJ for 7.17 mJ), now inside the tightened energy band.
- Scratch disclosure: the new test text was first written to `.tools/capture-reaction-evidence/round1-insert.txt` before its Anvil validation; the edit to the test file itself was validated on its exact text before it was applied.
- Handoff checks (compiler-log builds with per-build warning counts, maintainability gate, raw `git diff --check`, full local round on the amended committed SHA from a clean tree) are run after the amend; their raw output is under `.tools/capture-reaction-evidence/` with the SHA in each env log.

## E8 — the store-payer branch of `BudgetResolver.Resolve` (19-20 December 2026, follow-up commit on `cc3c1ebd`)

- Input: coordinator ruling 3 (contract Spec Change Log): settle the unreached branch in one follow-up commit, no amend; case (a) delete it if the design does not state store-paid drives, case (b) keep and record it if it does.
- Reads: Multi-Domain §1 drive ledger (payers as one set including "a store its balance share"; the store's reservation order ending with "the store's other L4 budgeted rows" split by demand, a drive's demand its rated power × h) and Physics Core §7 Store & Drive Ledgers ("every budgeted row obeys the drive ledger"); `RevoluteDriveDeclaration` and `PrismaticDriveDeclaration` (no store field); `deferred-work.md#store-paid-drive-branch` (sub-slice C kept the branch on 19 December 2026, owner `ENGINE-SUPPLY-DEMAND`).
- Outcome: case (b), contract D8. The exception and its converting condition are recorded under `deferred-work.md#kernel-branch-reachability`; no production, test or `docs/design` change, so the affected checks are the store-branch built cases, the capture tests and the builds (raw output `round1-followup-*`).
- First follow-up commit `2cfe9e4e` (hook 151 passed): BMAD check structural findings 0; builds 0 warnings, 0 errors (playtest, solution, web; the two tool builds print no warning line); affected `RotaryCaptureRowTests`, `DriveLedgerResolutionTests`, `RowDebitTests`, `ArchitectureDocsConsistencyTests` 54/54.
- Blind recheck Low folded into the follow-up by the coordinator's ruling (contract Review Triage Log): the rating theory's energy floor is debit ≥ ΔK with no residual, because `DriveLedger.Debitable` gives a drive row no allowance and the jet source pays only the capture's drive row and receiver work. Prediction: every powered row still passes on the observed values (debit 20.25 mJ for 19.84 mJ at 2 N; 7.32 mJ for 7.17 mJ at 1.2 N), since the deleted 0.1 mJ term was never what kept them in range. The follow-up commit is amended (`cc3c1ebd` untouched) and the affected checks rerun (`round1-followup2-*`).
- Amended follow-up `79eb3e12` (parent `cc3c1ebd`; hook 151 passed): builds 0 warnings, 0 errors; `git diff --check 429d76d5` clean; affected 54/54. Observed as predicted: 20.25 mJ for 19.84 mJ at 2 N, 7.32 mJ for 7.17 mJ at 1.2 N, control 0.

## E9 — merge of main at the publication token (20 December 2026)

- Input: coordinator handed the publish token after `test-quality-cleanup` sub-slice D published; origin/main `198cc979`. One `git merge --no-commit origin/main`, then a hand commit.
- Conflicts, both kept on both sides: `TODO.md` (main's newer Next paragraph, with this slice's contract link kept in its entry) and `docs/design/multi-domain-simulation.md` (this slice's Rotary Capture row beside main's SealedGas & GasNetwork row; each side changed only its own row, checked against merge base `429d76d5`). `deferred-work.md` and `sprint-status.yaml` merged cleanly with both sides' entries.
- Merge commit `dd8d093f` (parents `79eb3e12`, `198cc979`; hook 151 passed).
- Prediction for sub-slice D's tightened airflow tests (the `AirflowRuntimeTests` shaft-paid upper bounds 0.139 J and 0.2982 J, the `RotaryAirflowRuntimeTests` pair debit in [0.02, 0.065] J, the Fan and Windmill bands): each passes or any failure is a finding reported before a bound changes. Observed: every one passes in the full round below, so no interaction.
- On `dd8d093f` from a clean tree (`merged-full-round-env.log` records the SHA and an empty status): builds 0 warnings, 0 errors (playtest, solution, web; the two tool builds print no warning line); `git diff --check origin/main` clean; maintainability gate PASS, violations 0 (contract 4673, model 4, intrusive 0); full round 0 failed, Skipped 0: WorkerAotGuard 17, Coverage 131, BundleElements 332, E2eRunner 374, CuriousContraptions.tests 8,172, total 9,026, as predicted (main's 8,160 / 9,014 plus this slice's 12). Raw output `merged-*`; binlogs `~/.local/share/tim-toolchain/logs/capture-reaction-exact-rating-merged/`.
- Records commit `678536b9` (this entry's lines above; hook 151 passed).

## E10 — publication (20 December 2026)

- Input: coordinator SnapshotApproval Pass on `678536b9`.
- `git ls-remote origin refs/heads/main` before: `198cc979feb3fb5a722c7fd2f9eae790c21186cc`; `git merge-base --is-ancestor 198cc979 678536b9`: true. Pushed by full SHA as a fast-forward, `198cc979..678536b9`; `git ls-remote` after: `678536b9d0e15c3a28db0235fcfc85eef4b8122c`.
- Receipt: contract status done with its Publication receipt section, sprint-status done, `deferred-work.md#capture-reaction-exact-rating` done, TODO Next from `678536b9`. This records-only commit is pushed the same way; CI, Pages artifact and deployment unverified (29 October 2026 rule); browser qualification pending.
