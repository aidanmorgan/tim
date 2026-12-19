# Run log: engine-drive-source-settlement

Append-only run log of [the contract](../spec-engine-drive-source-settlement.md). Raw output is under `.tools/engine-drive-source-settlement-evidence/` (gitignored).

## E1 — entry and session environment (19 December 2026, implementation owner)

- Checkout `.claude/worktrees/design-solver-docs`, branch `engine-drive-source-settlement`, at `4334a00149cdb0367d7cf096a2afcc5fbab35c2a` (published main); clean at entry.
- Toolchain (pinned, `~/.local/share/tim-toolchain`): Node v26.12.1; `dotnet --version` 10.0.403 (global.json 10.0.403, latestFeature); `wasm-tools` 10.0.114/10.0.100; restore OK. Raw: `session-env.log`.
- BMAD entry check (Auto route): structural findings 0. Raw: `restore-bmadcheck.log`. Render: `_bmad/render/bmad-build-auto/design-solver-docs-b8902e4ecc87/63e374bd5b3db032b596/workflow.md` (steps 01-03 read; review step skipped, the coordinator reviews).
- Self-dispatch: the coordinator launched this agent as the implementation owner and said not to re-delegate, so no separate implementer subagent was launched.
- Policy read: AGENTS.md, TODO.md, `docs/testing-guidance.md`, the project engineering contract, both element-free guides, the scope entry `deferred-work.md#engine-drive-source-settlement`, Multi-Domain §1 (drive request, drive sources, drive ledger).

## E2 — reads and design (before any probe)

- **Empty test today.** `SupplyRoute.cs:374` powers a source node when enabled and `Remaining.Value > 0`; `ElectricalSourceRead.Available` uses the same test and feeds the ElectricalPowered event (`EventRecordProducer.cs:115`) and CommittedSupply (`WorkshopDeclaredPresentation.cs:500`); the L2T offer is `min(P·dt, balance)` with no empty test. The source's capacity is in the world record (`PhysicsGpuAbi.ElectricalSourceCapacityOffset`) but not on the read or the wire.
- **Grant today.** `WorkshopPhysicsEngine.GrantTickSupply`: per source in slot order, one `ElectricalSupply.Reserve` over storage, electrical airflow and drive lanes (`DriveRequest.Split` by rating over `inputs.DriveSources[slot]`), then `_ledgerProvision.Grant` once per lane.
- **Design (contract D1-D4).** Rule 1: `ElectricalSourceRead.Charged => StorePayable.Payable(Balance.Available, Capacity)`, `Available => Enabled && Charged`; the route compile and the L2T offer use the same static. Capacity joins the read and `ElectricalSourceRecord` (the decoded read recomputes `Available`). Rule 2: after every source's first reservation, each drive's unmet total (Σ share − grant) is rating-split over its sources granted in full; each source reserves its offer's remainder over those requests by the same `Reserve`; the added grant joins the lane, and `_ledgerProvision.Grant` is called once per drive lane with the sum. Fixtures (D4) unchanged.
- Advisor consulted once on this design; it endorsed it and asked for the device rig to be probed on a rule-1-only build first.

## E3 — predictions (before any run)

- A1: k = 6 (unchanged: its tick-5 balance 13 µJ is above 2 J × 2⁻¹⁸ = 7.63 µJ). A1d: k = 2 (was 3: its tick-2 remainder is below 60 J × 2⁻¹⁸ = 229 µJ).
- A2 (rule 1, the loaded-drive rig of `law-harness-supply-per-tick` E3, A 60 W / 2 J beside B 120 W / 1000 J): A crosses 7.63 µJ at k ≈ 47 (range 44-56); the rotor then ramps at 8.3 rad/s², so the tick work at k + 1 is about 0.5 J. Failure note: an exact-zero rule never empties A (it decays to the 1.4 × 10⁻⁴⁵ J subnormal, that E3).
- A3 (split-600, rule-1-only build): the stall persists (the rotor stops by tick 45, A held near 10.7 mJ). With rule 2: B's whole 1 J offer bounds the drive at the 20 N·m cap; the rotor reaches 6 rad/s by about tick 86. Control B 60 W: stalls with or without rule 2.
- A4 device, first rig (default Powered gate, Battery A 480 W holding 6 mJ, Battery B 120 W): stall at 0 m on the rule-1-only build; B's rated share 0.2 J gives 8.6 N with A's 0.3 N, under the blade's 9.81 N weight.
- `ComposableSignalNodesTests.BothOscillatorsUsePostPhysicsAvailabilityWhenTheirEnabledSourceDepletes` and `SourceStoreInstanceTests.TheStorePaysWithinItsPowerLimitAndNeverOverdrawsItsCommittedBalance` may hold stale exact-zero triggers; `DriveLedgerGrantTests.AnEmptyingSourceIsNeverOverdrawn` passes.

## E4 — rule-1-only build: probes and observations

Build: rule 1 complete (read, wire, route, offer), rule 2 not yet written; the incremental test-project build 0 warnings, 0 errors. Raw: `rule1-affected.log`.

- Affected run (`DriveRequestSplitTests`, `WorkshopWireFlatBuffersTests`, `WorkshopReadTests`, `WireConformanceTests`, `ComposableSignalNodesTests`, `SourceStoreInstanceTests`, `DriveLedgerGrantTests`, `WorkshopWireTests`): 376 total, 2 failed, Skipped 0.
- A1: k = 6 (predicted 6). A1d: k = 2 (predicted 2).
- A2: k = 48 (predicted 47, range 44-56); A holds 7.3189 × 10⁻⁶ J at k (below 7.63 µJ); tick k + 1 work 0.5628 J, B debited 0.5628 J. Passes.
- A3 split-600: fails as predicted: spin 1.020 rad/s at t15, 0 at t45, 86, 120, 360; A held at 1.0746 × 10⁻² J.
- `SourceStoreInstanceTests` 60 J / 480 W row: fails ("the small store depletes"): its `Remaining == 0` trigger is stale. Finding P7.
- `ComposableSignalNodesTests` passed (prediction of a possible stale trigger not borne out); `DriveLedgerGrantTests` passed.
- **A4 first rig did not stall (prediction failed).** The gate opened to 1.550 m with B beside A; A alone 0 m. Per-tick probe (temporary output lines, removed): opening 0.0006 m at t1, 0.05 m at t10, 0.66 m at t40, 1.50 m at t80; A debited 0.43 mJ at t1, 1.05 mJ at t2, unavailable from t10 holding 1.969 × 10⁻⁴ J (below 229 µJ). Reading: the prismatic drive ramps its commanded speed on its 14 m/s² stopping profile, so near rest the grant does not cap its force at grant ÷ (2.8 m/s · h); it moves from tick 1, A pays and empties, and rule 1 alone hands B the whole request. The rig cannot show rule 2.
- **A4 second rig (P6).** The weakest Motor (0.1 N·m, bearing friction 0.05 N·m) at 20 rad/s: request 0.1 × 20 ÷ 120 = 16.7 mJ; a grant g caps it at 120 Hz × g ÷ 20 rad/s. Battery A 480 W at 60 J × 10⁻⁵ = 0.6 mJ (above 229 µJ, under its 13.3 mJ share), B 120 W full. Prediction: B's fifth (3.3 mJ) gives 0.02 N·m plus A's 0.004 N·m, under 0.05 N·m: stall on this build; with rule 2 about 8.5 rad/s at 4 s. Observed on this build: 0.000 rad/s, A holding 6.0000 × 10⁻⁴ J and available; A alone 0.000 rad/s. The stall is confirmed; A is stranded.

## E5 — rule 2: observations

Build: rule 2 added (`ReSplitUnmetShares`, `ReserveUnmetShares`, `IndexDriveLanes`); incremental build 0 warnings, 0 errors. Raw: `rule2-affected.log`.

- Affected run (the E4 classes plus `MotorTests`, `BothGateTests`, `ElectricalOrTests`, `PoweredGate*`, `*Airflow*`): 624 total, 623 passed, 1 failed (the P7 row, then restated), Skipped 0.
- A1 k = 6, A1d k = 2, A2 k = 48: unchanged from E4, with the same post-k outputs (in A2 both lanes are short of their shares, so no source is granted in full and nothing is re-split).
- A3: spin 1.042 rad/s at t15, 3.125 at t45, 5.972 at t86 (predicted 6 rad/s by about t86), 6.000 at t120 and t360; A at t360 2.97 × 10⁻⁶ J. Control B 60 W: 0.976 rad/s at t15, 0 from t45, A held at 2.81 × 10⁻² J.
- A4: 8.889 rad/s at 4 s (predicted about 8.5); A emptied (2.2089 × 10⁻⁴ J, unavailable). A alone: 0.000 rad/s.
- P7 restatement: `SourceStoreInstanceTests` 60 J row finds the store by `!Available`, asserts its residue below 60 J × 2⁻¹⁸ and unchanged afterwards with no debit.

## E6 — predictions for full round 1 (before the run)

- CuriousContraptions.tests 8,299 (8,296 + A2, A3, A4); WorkerAotGuard.Tests 17, Coverage.Tests 131, BundleElements.Tests 332, E2eRunner.Tests 374 unchanged; total 9,153; 0 failed, Skipped 0.
- No outcome change beyond P7: rule 1 changes behaviour only for a source holding less than 2⁻¹⁸ of its capacity (no authored lesson or test depends on that residue paying beyond P7's), and rule 2 only for a drive with two or more paying sources where one is short and another full (no existing test besides A3/A4 stages that).
- Builds 0 warnings; `git diff --check 4334a001` clean; maintainability PASS.

## E7 — observations: full round 1, two guard findings and their fixes

- Compiler-proof block of `docs/delivery-workflow.md#reproducible-local-verification` under `caffeinate -i` with `CSHARP_STATIC_GATE_BINLOGS` (five binlogs). Env: HEAD `4334a001` plus the uncommitted candidate, SDK 10.0.403, Node v26.12.1. Builds: playtest, solution and web 0 warnings, 0 errors; both tools built. Raw: `full-round-1/`.
- Tests: WorkerAotGuard.Tests 17, Coverage.Tests 131, BundleElements.Tests 332, E2eRunner.Tests 374, each 0 failed, Skipped 0; CuriousContraptions.tests 8,299 total (predicted 8,299), 2 failed, Skipped 0. Prediction "0 failed" missed on two architecture guards; no behaviour outcome changed.
  - `WorkshopPhysicsLawTests.TheShippedSolverNamesNoElement` (guard G3): `ElectricalSourceRead` and `ElectricalSourceCapacityOffset` in `WorkshopPhysicsEngine.Supply.cs` (the rule-1 offer) match the catalogue word "electrical". Both are generic electrical-domain names (every source's declared capacity and its committed read), so they join the guard's reviewed generic identifiers beside `ElectricalSourceRemainderOffset`, `ElectricalSourceTransactionsOffset` and `PhysicsElectricalRead`, with a comment naming the empty test. No element is named.
  - `BundlePortsTests.NoHandWrittenPortTableFootprintTableOrLocatorAliasIsReAdded`: the doc comment `<paramref name="supply"/>` of the new `ReserveUnmetShares` matches the forbidden port literal `"supply"`. The parameter is renamed `source`.
- After the fixes: incremental build 0 warnings; the two guards and `DriveRequestSplitTests` rerun, 15 passed, 0 failed, Skipped 0.
- `git diff --check 4334a001` clean (new files marked intent-to-add). Maintainability gate after the fixes, raw `maintainability.log`: "PASS canary reported for every metric; test-project canary not reported"; "PASS coupling canary reported every strength and rule; controls clean; test project excluded"; "Coupling dependencies: contract=4673, model=4, intrusive=0; violations=0"; "Maintainability gate (CA1505 index >= 20, CA1502 complexity <= 25, balanced coupling; test projects excluded): violations=0 (metrics=0, coupling=0). PASS".
- New-package registration check (a wire field was added): every class of its filter runs in the full solution round; full round 2 covers it.

### Predictions for full round 2

- CuriousContraptions.tests 8,299 and total 9,153, 0 failed, Skipped 0 in every project; builds 0 warnings. The fixes change one guard allowlist and one parameter name, no behaviour.

## E8 — observations: full round 2

- The same compiler-proof block under `caffeinate -i` with `CSHARP_STATIC_GATE_BINLOGS` (five binlogs). Env: HEAD `4334a001` plus the uncommitted candidate, SDK 10.0.403, Node v26.12.1. Builds: playtest, solution and web each 0 warnings, 0 errors; both tools built. Raw: `full-round-2/` (`env.log`, `test.log`, `build-*.log`, `restore*.log`).
- Tests: WorkerAotGuard.Tests 17, Coverage.Tests 131, BundleElements.Tests 332, E2eRunner.Tests 374, CuriousContraptions.tests 8,299 (predicted 8,299); total 9,153 (predicted 9,153); 0 failed, Skipped 0 in every project. All predictions met.
- Edits after full round 2: records only (this entry, the contract's acceptance table and Auto Run Result), then E9.

## E9 — second-empty-test sweep after commit `137dcec3` (advisor check)

- `rg -n "Remaining(\.Value)?\s*(>|<=|==|!=)\s*0f?\b|Balance\.(Display|Available)\s*(>|<=|==)\s*0" engine ui elements CuriousContraptions.Simulation CuriousContraptions.Animation.Worker CuriousContraptions.web CuriousContraptions.Abstractions -g '*.cs'`: no hits. No C# production reader keeps its own exact-zero empty test.
- `rg -n "remaining\s*(>|===|<=)\s*0|sourceEnergy\([^)]*\)\s*(>|===)\s*0" -g '*.ts'` (generated, node_modules and `_bmad-output` excluded): `CuriousContraptions.Simulation/wwwroot/worker.ts:186` (a clock-exchange timeout, unrelated); `tools/e2e/workshop-driver.ts:1024` (a wait, unrelated); `tools/e2e/cat-005.test.ts:171` and `cat-015a.test.ts:84` (full-battery range checks, unaffected); `tools/e2e/cat-005.test.ts:78`, the deferred browser case's final-paying-tick trigger `sourceEnergy(source) === 0`, stale under rule 1 like P7. Its depleted branch also asserted `sourceEnergy(...) == 0` (`:163`).
- Fix (P8): the trigger becomes `!source.available() && source.debit() > 0`, and `:163` asserts the residue is below 60 J × 2⁻¹⁸. The suite stays deferred (browser phase); `node_modules/.bin/tsc -p tools/e2e/tsconfig.json --noEmit` exit 0 (raw `tsc-e2e.log`); `E2eRunner.Tests` rebuilt and run directly, 390 passed, 0 failed, Skipped 0 (raw `e2erunner-after-cat005.log`; run without the browser deferral filter, so 16 more than the round's 374).
- The commit is amended with this fix and these records; no game-test input changed after full round 2.

## E10 — review round 1 (Fail on `c4cd8574`) repairs, and predictions before the affected run

- Engine: the unmet-share re-split becomes water-filling (coordinator decision, Spec Change Log P9): each round splits each drive's still-unmet amount by `DriveRequest.Split` over its sources whose leftover is above 0, each source reserves its leftover over every lane split to it with `ElectricalSupply.Reserve`, and rounds stop when nothing is unmet or a round grants nothing, at most one round per source. The inline split is gone. `ValidateAdvance` refuses a source read whose declared capacity changes; `SupplyRoute` names the empty test in its doc comment.
- Tests added or restated: A3 becomes a theory over declaration order with rule 2's debit row and the late rows relabelled as rule 1's; four rule-2 Runs (two drives sharing one leftover, rating split, water-filling, every lane short); rule 1 in the grant step with the lane held open; rule 1's reach on the device (A1d: ElectricalPowered edge and the CommittedSupply light); capacity refusals and the capacity-change refusal in `WorkshopReadTests`; wire conformance compares `capacity`; `ComposableSignalNodesTests` and `SourceStoreInstanceTests` read the empty test and the payable balance.

### Predictions (affected classes: DriveRequestSplitTests, WorkshopReadTests, WireConformanceTests, ComposableSignalNodesTests, SourceStoreInstanceTests)

- Water-filling leaves A3 and A4 as before (one source can add more in each; the second round finds nothing unmet): A3 6.000 rad/s from tick 120 in both orders, rule-2 ticks 1 to 6 with B paying 0.50 to 0.53 of the debits; A4 about 8.9 rad/s.
- Two drives sharing B: both rotors at rest (grant 0.505 J each, 10.1 N·m under 15); alone, 6 rad/s by about tick 86.
- Rating split: B ÷ C 2.000 on every window tick, B and C about 0.985 of the debits; window at least 10 ticks.
- Water-filling rig: D1 at 6 rad/s by about tick 86 (1.005 J grant); control without C at rest (0.17 J grant).
- Every lane short: rotor at rest, A and B available, B's balance unchanged.
- Grant-step rule 1: seeded 2⁻¹⁹, debit 0 and store empty; seeded 2⁻¹⁸, debit 7.63 µJ credited to the store.
- A1d reach: one level-0 ElectricalPowered record at k = 2 with magnitude A's residue (under 229 µJ, above 0); the supply light at its To end at tick 1 and its From end at tick 2.
- Refusals: NaN, infinite, −1 J capacity and a 61 J balance in a 60 J store refused; a capacity change refused.
- Counts: CuriousContraptions.tests 8,299 + 15 new cases (A3 +1, four rule-2 facts, two grant-step cases, six capacity cases, two capacity-change cases) = 8,314 predicted.

## E11 — observations: affected classes after the round-1 repairs

- Incremental build of the test project: 0 warnings, 0 errors. Run `--no-build --no-restore` over DriveRequestSplitTests, WorkshopReadTests, WireConformanceTests, ComposableSignalNodesTests and SourceStoreInstanceTests: 223 total, 223 passed, 0 failed, Skipped 0. Raw: `round1-affected.log`.
- Prediction against observation:
  - A3, both orders: 1.042, 3.125, 5.972, 6.000, 6.000 rad/s at ticks 15, 45, 86, 120, 360 (as before water-filling); rule-2 ticks 1 to 6 with B paying 0.500, 0.501, 0.503, 0.507, 0.512, 0.519 (predicted 0.50 to 0.53, ticks 1 to 6); control at rest from tick 45. Met.
  - A4: 8.889 rad/s, A emptied (as before). Met.
  - A5: shared, both rotors 0.0000 rad/s at tick 240; alone 5.713 rad/s at tick 86, 6.000 from tick 120 (predicted "6 rad/s by about tick 86"). Met.
  - A6: B ÷ C 2.0000 on every window tick; 71 window ticks (predicted at least 10). Met.
  - A7: D1 2.083, 5.972, 6.000, 6.000 rad/s at ticks 30, 86, 120, 360; control 0.0000 rad/s. Met.
  - A8: 0 rad/s; B's payable balance 0.300000 J at admission and at tick 120. Met.
  - A9 and A10: pass (one level-0 edge at k = 2 with A's residue; the light lit at tick 1, dark at tick 2). Met.
  - A1 k = 6, A1d k = 2, A2 k = 48 with A able to pay 7.3189 µJ: unchanged.
- Maintainability gate, raw `maintainability-round1.log`: violations=0 (metrics=0, coupling=0), Coupling dependencies contract=4673, model=4, intrusive=0; both canary PASS lines. `git diff --check 4334a001` clean. Amended through the hook as `84815342` (hook gate tests 151 passed, Skipped 0).

## E12 — observations: full round 3 on `84815342`, one guard finding and its fix

- The compiler-proof block under `caffeinate -i` with `CSHARP_STATIC_GATE_BINLOGS`; `env.log` HEAD `84815342`, clean tree. Builds: playtest, solution and web 0 warnings, 0 errors; both tools built. Raw: `full-round-3/`.
- Tests: WorkerAotGuard.Tests 17, Coverage.Tests 131, BundleElements.Tests 332, E2eRunner.Tests 374, each 0 failed, Skipped 0; CuriousContraptions.tests 8,314 total (predicted 8,314), 1 failed, Skipped 0: guard G3 (`TheShippedSolverNamesNoElement`) flagged `ElectricalEnable` in the water-filling leftover (`leftover = enabled == ElectricalEnable.Enabled ? offer : 0`). Prediction "0 failed" missed on one architecture guard; no behaviour outcome changed.
- Fix: the leftover is the offer less the grants, with no enable test, because only a drive's paying sources' leftovers are read and the tick inputs refuse a disabled source on a paying list (`PhysicsTickInputs` validation, "each paying source once, admitted and enabled"); a disabled source's grants are already 0 through `ElectricalSupply.Reserve`. No identifier joins the guard's allowlist.
- After the fix: incremental build 0 warnings; the guard, BundlePortsTests, DriveRequestSplitTests, AirflowRuntimeTests and DriveLedgerGrantTests rerun, 121 passed, 0 failed, Skipped 0 (raw `round1-guard-fix.log`).

### Predictions for full round 4

- CuriousContraptions.tests 8,314; WorkerAotGuard.Tests 17, Coverage.Tests 131, BundleElements.Tests 332, E2eRunner.Tests 374; total 9,168; 0 failed, Skipped 0 in every project; builds 0 warnings.

## E13 — observations: full round 4 on `947982ed`

- Before it: maintainability gate PASS (raw `maintainability-round1b.log`: violations=0, metrics=0, coupling=0), `git diff --check 4334a001` clean, amended through the hook as `947982ed` (hook gate tests 151 passed, Skipped 0).
- The compiler-proof block under `caffeinate -i` with `CSHARP_STATIC_GATE_BINLOGS`; `env.log` HEAD `947982ed`, clean tree; SDK 10.0.403, Node v26.12.1. Builds: playtest, solution and web each 0 warnings, 0 errors; both tools built. Raw: `full-round-4/`, exit 0.
- Tests: WorkerAotGuard.Tests 17, Coverage.Tests 131, BundleElements.Tests 332, E2eRunner.Tests 374, CuriousContraptions.tests 8,314 (predicted 8,314); total 9,168 (predicted 9,168); 0 failed, Skipped 0 in every project. All predictions met.
- Edits after full round 4: records only (this entry and the contract's Auto Run Result), amended into the candidate; no game-test input changed.

## E14 — review round 2 (recheck on `8301fe7e`): N1, N2 and the Minor item; predictions

- N1 (both reviewers): a supply-limited reservation drains its source by rule. `Leftover(offer, requests, grants)` in `Supply.cs` returns exactly 0 when the requests sum to at least what was offered, in the first reservation and in every water-filling round; otherwise the offer less the grants. §1 `#unmet-share` states the rule; the round bound now holds by construction.
- Probe (inside the new test, printed): for the 20 N·m, 20 rad/s drive (request 3.33 J a tick) split 24 000 : 120, A's rated share is 3.316766 J. `share × fl(L ÷ share)` can round below L only where L's significand is at least the share's (1.658), so no L within 1000 ULPs of 5 mJ (significand 1.28) leaves dust; from 7 mJ, L = 7.000000682 mJ (1 ULP above) is granted 7.000000216 mJ, leaving 4.657 × 10⁻¹⁰ J. The recheck's split-600 seed (A 600 W at 6.02 mJ, share 2.775 J, significand 1.387 ≤ 1.541) satisfies the same condition; it was not run, because with B at 120 W beside 600 W B's round part exceeds its leftover, so the dust is harmless there; 24 000 : 120 makes B's round part (about 16 mJ) far below its 0.983 J leftover.
- Predictions, new A12 Run (two sources, held paying list): the rotor near 6 rad/s by about tick 86 and within 2 % of it from tick 120 to 240; control (B removed) under 0.05 rad/s every tick. A dust-keeping build would grant about 0.057 J (1.1 N·m) and never turn.
- N2: `IndexDriveLanes` builds a source → lanes list once per tick (`_sourceLaneStart`, `_sourceLaneList`, lanes in slot order); the first reservation and each round read a source's lanes from it, with no `Array.IndexOf` over drive slots. Lane order per source is slot order, as before, so every grant is computed from the same request sequence.
- Minor: A1d's exact magnitude comparison now cites `SimulationEventKind.ElectricalPowered` ("Magnitude: the remaining energy (J)") and the producer's copy of the committed read's `Remaining`.
- Predictions, affected classes: every A1–A11 outcome unchanged (no fixture's reservation holds dust that it relies on); CuriousContraptions.tests 8,315 (8,314 + A12); 0 failed, Skipped 0.

### E14 observations: affected classes

- Test-project build (`--no-incremental`): 0 warnings, 0 errors (raw `round2-build.log`). Run `--no-build --no-restore` over DriveRequestSplitTests, WorkshopPhysicsLawTests (guard G3), BundlePortsTests, AirflowRuntimeTests, DriveLedgerGrantTests, WorkshopReadTests, SourceStoreInstanceTests, ComposableSignalNodesTests and WireConformanceTests: 452 total, 452 passed, 0 failed, Skipped 0 (raw `round2-affected.log`).
- A12: probe as predicted (L = 7.000000682 mJ, dust 4.657 × 10⁻¹⁰ J); rotor 5.972, 6.000, 6.000 rad/s at ticks 86, 120, 240; control 0.0000 rad/s. Met.
- A1 k = 6, A1d k = 2, A2 k = 48 (A able to pay 7.3189 µJ), A3 (1.042, 3.125, 5.972, 6.000, 6.000 rad/s; control at rest), A4 8.889 rad/s, A6 2.0000 over 71 ticks, A7 (2.083, 5.972, 6.000, 6.000; control 0), A8 (0 rad/s, B 0.300000 J): unchanged. Met.
- A5: shared rotors at rest (met); the alone row reads 5.972 rad/s at tick 86 where E11 read 5.713, 6.000 from tick 120 as before. Prediction "unchanged" missed on this one intermediate value: the alone rig is A (24 000 W, nearly empty) beside B on one drive, and its first ticks kept A's dust in the rounds, so B granted less until A emptied; drained by rule, it now ramps like A7 and A12. The asserted row (6 rad/s from tick 120) is unchanged.
- Maintainability gate, raw `maintainability-round2.log`: violations=0 (metrics=0, coupling=0), contract=4673, model=4, intrusive=0; both canary PASS lines. `git diff --check 4334a001` clean.

### Predictions for full round 5

- CuriousContraptions.tests 8,315; WorkerAotGuard.Tests 17, Coverage.Tests 131, BundleElements.Tests 332, E2eRunner.Tests 374; total 9,169; 0 failed, Skipped 0 in every project; builds 0 warnings.

## E15 — observations: full round 5 on `c75f5264`

- Committed through the hook as `c75f5264` (hook gate tests 151 passed, Skipped 0), a new commit after `8301fe7e`.
- The compiler-proof block under `caffeinate -i` with `CSHARP_STATIC_GATE_BINLOGS`; `env.log` HEAD `c75f526482d11f81702cacd09ce1d3343c1a7dc3`, clean tree; SDK 10.0.403, Node v26.12.1. Builds: playtest, solution and web each 0 warnings, 0 errors; both tools built. Raw: `full-round-5/`, exit 0.
- Tests: WorkerAotGuard.Tests 17, Coverage.Tests 131, BundleElements.Tests 332, E2eRunner.Tests 374, CuriousContraptions.tests 8,315 (predicted 8,315); total 9,169 (predicted 9,169); 0 failed, Skipped 0 in every project. All predictions met.
- Edits after full round 5: records only (this entry), committed separately; no game-test input changed.

## E16 — A12 recheck (R1 on `aaafd80b`): seed leaves dust twice, tick 1 asserted, cadence tied

- R1: with E14's seed (7 mJ + 1 ULP), A's round-1 reservation granted exactly its dust, so A dropped out and B took its leftover in round 2; A12 passed on the defect and its "0.057 J, never turns" was false for that seed. The seed search now also reserves the first dust against A's round-1 part (`DriveRequest.Split(share − first grant, [0, 1], [24000, 120])`) and requires that grant to fall under the dust; both are guards (P19).
- Tick 1 asserted on its own (P20), and the seed's tick length taken from `WorkshopGpuProfile.Substeps` for the rig's cadence constant, with every candidate through `PhysicsGpuAbi.ValidateCandidate` (P21).
- Predictions: seed 0.007000091020017862 J, 195 ULPs above 7 mJ (the reviewer's emulation); dust about 4.7 × 10⁻¹⁰ J then about 2.8 × 10⁻¹⁷ J; tick-1 spin about (20 − 15) ÷ 0.6 ÷ 120 = 0.0694 rad/s, B debited; rotor 6 rad/s from tick 120; control at rest. A test-only change: no other test's outcome moves.

### E16 observations: affected class

- Test-project build: 0 warnings, 0 errors (raw `round3-build.log`). DriveRequestSplitTests and guard G3 run `--no-build --no-restore`: 22 total, 22 passed, 0 failed, Skipped 0 (raw `round3-affected.log`).
- Probe: L = 0.007000091020017862 J, 195 ULPs above 7 mJ; first grant 7.000090554 mJ, dust 4.656613 × 10⁻¹⁰ J; round-1 part 3.293299 J granted under that dust, leaving 2.776 × 10⁻¹⁷ J. Met.
- Tick 1: spin 6.9444 × 10⁻² rad/s (the 20 N·m-cap value, 6.9444 × 10⁻²), A debited 5.03 × 10⁻⁵ J, B 7.18 × 10⁻³ J. Rotor 5.972, 6.000, 6.000 rad/s at ticks 86, 120, 240; control 0.0000 rad/s. Met.

### Predictions for full round 6

- Counts unchanged from round 5 (no test added): CuriousContraptions.tests 8,315; total 9,169; 0 failed, Skipped 0 in every project; builds 0 warnings.

### E16 observations: full round 6 on `2a634fec`

- Committed through the hook (151 passed, Skipped 0). Gate before it: maintainability PASS (raw `maintainability-round3.log`, violations=0), `git diff --check 4334a001` clean.
- The compiler-proof block under `caffeinate -i` with `CSHARP_STATIC_GATE_BINLOGS`; `env.log` HEAD `2a634fec2216e6b9b87fb9ecc086e86a5f9b00b7`, clean tree; SDK 10.0.403. Builds: playtest, solution and web each 0 warnings, 0 errors; both tools built. Raw: `full-round-6/`, exit 0.
- Tests: WorkerAotGuard.Tests 17, Coverage.Tests 131, BundleElements.Tests 332, E2eRunner.Tests 374, CuriousContraptions.tests 8,315; total 9,169; 0 failed, Skipped 0 in every project. All predictions met.

## E17 — merge with main `1571fbb9` at the publication token

- `git merge --no-ff origin/main` (origin/main `1571fbb922e3947fdea786f464164144e7437c93`: the harness, the basketball seam and its follow-up, test-quality-cleanup B and C). Conflicts and resolutions (contract P22):
  - `docs/design/multi-domain-simulation.md` §1: main changed lines 24–25 (a closed source's lane holds grant ÷ N in every substep; G_sub = grant ÷ N), this slice line 23 and two inserted paragraphs; each side's lines kept, checked by `git diff -U0` against both parents (only main's two lines differ from this slice's tip, only this slice's three hunks from main).
  - `TODO.md`, `sprint-status.yaml`, `deferred-work.md`: main's entries kept (sub-slices B and C published, basketball follow-up, item (b) settled by C, `#capture-reaction-exact-rating`), this slice's entry set to merged at the token, awaiting SnapshotApproval.
- Merged tree built 0 warnings, 0 errors with no source adaptation: no test of this slice passed an engine to `LawWorld.Step` or called `Reset`.
- Affected classes on the merged tree (DriveRequestSplit, the law tests with guard G3, BundlePorts, AirflowRuntime, DriveLedgerGrant, WorkshopRead, SourceStoreInstance, ComposableSignalNodes, WireConformance, RowDebit): first run 459 total, 458 passed, 1 failed: A1d's rule-1 reach, "magnitude 0.0000E+000 J; A read empty at tick 2 holding 0.0000E+000 J". Gameplay reading: none; under main's grant ÷ N ledger the fan spends A's last 0.1 J grant whole, so A reaches exactly 0 and the rig cannot show the empty test acting on a residue. Fix (P22): the reach assertions moved into `AssertEmptyReachesEveryView`, run on A4's shared run with a positive-residue guard; A1d's comment restated. Rerun: 459 total, 459 passed, 0 failed, Skipped 0 (raw `merge-affected.log`); A4's Battery reads empty at tick 46 holding 2.2089 × 10⁻⁴ J, one level-0 edge with that magnitude, its light lit at tick 45 and dark at tick 46; A1d k = 2 as before.

### Predictions for the merged full round

- Main at `1571fbb9`: CuriousContraptions.tests 8,158, total 9,012. This slice adds 19 cases (8,315 − 8,296 at its baseline) and the merge removes none of them: CuriousContraptions.tests 8,177; WorkerAotGuard.Tests, Coverage.Tests, BundleElements.Tests and E2eRunner.Tests as on main (854 together); total 9,031; 0 failed, Skipped 0 in every project; builds 0 warnings.

## E18 — observations: merged full round on `5dde23ad`, and publication

- Merge commit `5dde23ad0538f8311a1598c056504d569c8c5ee1` (parents `2a634fec`, `1571fbb9`) through the hook (151 passed, Skipped 0). Before it: maintainability gate PASS on the staged merge (raw `maintainability-merge.log`: violations=0, metrics=0, coupling=0); `git diff --check origin/main` clean.
- The compiler-proof block under `caffeinate -i` with `CSHARP_STATIC_GATE_BINLOGS`; `env.log` HEAD `5dde23ad`, clean tree; SDK 10.0.403. Builds: playtest, solution and web each 0 warnings, 0 errors; both tools built. Raw: `full-round-merge/`, exit 0.
- Tests: WorkerAotGuard.Tests 17, Coverage.Tests 131, BundleElements.Tests 332, E2eRunner.Tests 374, CuriousContraptions.tests 8,177 (predicted 8,177); total 9,031 (predicted 9,031); 0 failed, Skipped 0 in every project. All predictions met. origin/main re-read after the round: still `1571fbb9`.
- SnapshotApproval Pass on `5dde23ad` (coordinator). `git ls-remote origin refs/heads/main` before the push: `1571fbb922e3947fdea786f464164144e7437c93`; `git push origin 5dde23ad…:refs/heads/main` fast-forwarded `1571fbb9..5dde23ad`; after it: `5dde23ad0538f8311a1598c056504d569c8c5ee1`. Remote CI, Pages and deployment unverified (owner, 29 October); browser qualification pending.
