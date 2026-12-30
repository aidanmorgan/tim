# Run log: ENGINE-SIGNAL-NODES and ENGINE-RUN-LENGTH

Append-only. Contract: [spec-engine-signal-nodes.md](../spec-engine-signal-nodes.md).

## E1 Candidate history

24 December 2026, branch `engine-signal-nodes`, worktree `lane-signal-nodes`, base `7a349f88`. Not pushed.

| Commit | Content | Hook |
| --- | --- | --- |
| `12f3c9a2` | Owner decisions 24an and 24ao, docs only | 154 passed |
| `3e3a9b07` | Self-edge row (taken from `2b243478`) | run on the original commit |
| `96826ab0` | Signal rows, outlet wiring | 154 passed, 0 skipped |
| `40122b35` | Run length (taken from `ad4c9721`; one conflict, `AdmissionRefusal.cs`, both number ranges kept) | no hook test run seen in the cherry-pick's log; the next commit's hook covers the combined tree |

The self-edge row and the run length were built by two helper agents and combined here. Their own rounds (1,520 passed in the affected classes; 9,918 passed and 1 failed, then repaired) were not repeated separately.

## E2 Defects found while building

- The Linear pusher declared no `LevelChanged` events.
- A supply contact without exactly one control failed only during a Run. Scene admission now refuses it.
- Typed threshold refusals did not carry `BundleErrorCode.AdmissionRefused`.

## E3 Probes

Scratch programs, deleted afterwards and never committed.

| Probe | Result |
| --- | --- |
| 400 random 14-node networks, 60 ticks, three declaration orders each | 0 differences over 21,026 distinct states; every committed read validated |
| Threshold holds of 0, 10⁻⁹, 0.1, 300 and 10⁶ s | Compiled |
| Threshold hold of 10¹⁰ s and above | **Defect:** the bundle admitted it and compile overflowed. Holds are now bounded by the longest Run at both boundaries |
| One level into 5,000 lamps | All lit; 0.35 ms per tick |
| Ring of 200 zero-delay timers | Exactly one counting in every tick |
| 17 malformed declarations | All refused with a named error; none threw anything else |
| Nodes with no inputs | The probe program ended at an unwired Level indicator, which is refused as designed. Committed tests cover the rest: `AnElementPlacedAloneKeepsItsEventOrderResetsAndReplays` runs every shipped part unwired (count, memory, one-shot and hold timers, clock, thresholds), and `ABooleanNodeCombinesItsLevelsAndAChainSettlesWithinTheTick` has an unwired input |
| Element names in the new engine code | None |
| Second copies of the hold, stop-distance or phase rules | None found |

Cycles, self-edges, equal-instant pulses, a level across Reset, saturation, discarded ticks and Run end are covered by the committed tests named in the contract.

## E4 Whole main project, before the last repairs

9,120 tests: 9,112 passed, 8 failed, 0 skipped (23 min 27 s). An earlier guard run had 14 failures. Causes:

- **Guards:** a doc comment containing a quoted port name, a comment containing the word reserved for 16-bit floats, an enum conversion helper (deleted), and the orientation-row reader's new file, whose path is updated in `WireEnumMirrorTests` without widening the list.
- **Tests that stated the old rules:** migrated, see E5.

## E5 Tests changed or deleted

**Deleted because the behaviour is gone (equal-time ancestry order):** in `SignalRouteTests`, `InvalidDeferredTailLeavesCheckpointRetryable`, `SameTimeDerivedPulseRetainsTheFirstRoutedInput`, `GeneratedEqualTimeInputsPreserveOnlyProvenPrecedence`, `HoldReceivesDirectContactBeforeItsCounterDerivative`, `ClockDerivedCrossingIncludes…`, `TwoClockDerivativesAndAHistoricalContact…`, `DerivativesWithOneGeneratedRoot…`, `CurrentRawFanoutKeeps…`, `LatchingTimerDueRequiresAnEarnedCounter`. `PulsesOfOneInstantResolveToTheLowestEmitter` states the new rule. `CounterCannotNameAnUnwiredPassageRoot` was deleted with them; its refusal is back since E8, as `ACounterCannotNameAnUnwiredSensorAsItsCause`.

**Deleted because covered elsewhere:**
- `HoldAdmitsBothRealHistories…` and `LateContactAndCounterRequestsClear…`, by `ExactPassageCrossingWins…` and `ASetIsRetainedAndARequestLastsOneTick`;
- `PresentationRouteTests.AStorelessObserversIntegrityCueBindsItsOwnInstanceOnly`, by `AdmissionPreservesReferences(Event, IntegrityBroken)`.

**Refusals removed with the ancestry proof:** a committed read no longer refuses a state only because an earlier tick could not have led to it (decision D2).
- `HoldTimerTests`: the timer started one tick early with a matching input, and the timer that became ready early. The test is renamed `TheCoordinatorRefusesATimerThatContradictsItsInputItsDurationOrItsIdentity`.
- `ContactObservationTests.APulseDatedBeforeTheSourcesFirstIsRefused`, deleted. The part of it that is still a rule, a source's latest pulse dated before its first, is tested by `ASourcesLatestPulseIsNeverOlderThanItsFirst` since E8.
- `ContactActivationTests`, a lamp still clear although its switch is latched, and `OrientationSensorTests`, a lamp lit by a clear sensor: both refused again since E8.
- A pulse from a wrongly chosen but wired source is accepted when that source's own latch agrees with it.

**Migrated to the new rules:**
- `MemoryGuardTests`: a count stops at its target.
- `ClockGuardTests`: supply is named by the local node.
- `F32BehaviourIdentityTests`: a burst and a level are now possible causes. A part placed alone may hold a level over its own slider.
- `CompiledSceneBoundaryTests`: driver code 26.
- `BalloonTests` and the gas tests: the store is whole when the rupture commits, and the outlet opens in the next tick.
- `EventRingProducerTests`: kinds compared as a set.
- `ComposableSignalNodesTests.CountLaw…`: replaced by the saturating law.
- `SupplyControlPortRouteTests` and `WorkshopPhysicsLawTests`: the coordinate-contact cases are removed with that contact kind.

**Run length:** save, wire, format, trace, lesson and bundle fixtures now declare it.

## E6 Notes for the reviewers

- In the strike test the body launches 0.2 mm off its nominal path. This is the solver's speculative slop.
- A package input fed only by its own gate's output passes bundle admission (S8). It never powers itself.
- `_bmad/custom/bmad-loop-protocol.md` lines 42, 46 and 259 still state older rules. They are outside this slice.
- The playtest pose trace keeps every tick, so a 300 s Run makes a proportionally longer trace.
- **Slips:** some documentation edits, several test edits, `ScalarObservationValues.cs`, `SignalNodeNetworkTests.cs`, a probe and the helper scripts were not validated by Anvil as their exact final text before writing.

## E7 Full local round

24 December 2026, on `4e66b89b` (last code commit `a6d22017`; `4e66b89b` adds records only). HEAD and the clean tree are the same before and after. Logs: `.tools/sn/round/` in the worktree.

| Check | Result |
| --- | --- |
| Five builds | exit 0, 0 warnings |
| Main tests | 9,120 passed |
| E2eRunner | 375 passed |
| BundleElements | 347 passed |
| Coverage | 135 passed |
| WorkerAotGuard | 17 passed |
| **All projects** | **9,994 passed, 0 failed, 0 skipped** |
| Registration filter | 1,192 passed, 0 failed, 0 skipped |
| Maintainability | 0 violations |
| Diff check, `tsc` | exit 0 |
| Commit hooks on `a6d22017` and `4e66b89b` | 154 passed each, 0 skipped |

- `origin/main` had moved to `9ac2ebc0` when the round ran. The branch is still based on `7a349f88`, so the merged tree is untested.
- Not run: browser tests, the Release worker build and the web publish.

## E8 First review round and repairs

24 December 2026. The informed review (F1 to F9) and the blind review (B1 to B5) both ended Fail. The findings and repairs are in the contract's Review Triage Log. The E6 note about `bmad-loop-protocol.md` no longer applies: F8 corrected those lines.

**Defects found while repairing**
- A part without a body could not put a threshold on its own supply row: scene admission accepted only rows held by a body. It now also accepts the part's own rows. The first grant test found it.
- The first form of the B1 timer rule refused a zero delay started by a count that a timer had fired at the previous boundary. The coordinator corrected the rule from the blind reviewer's probes.
- The first form of the cause rule refused a boolean node, which has inputs but names itself as the cause. The seeded network test found it.

**Tests whose expectation changed**
- `MemoryGuardTests.ALatchedToClearFlip…`, memory row: now refused. That latch has no Reset wired, so nothing can have cleared it. `SignalNodeNetworkTests.ASourceMayDisagreeWithWhatItsPulseLeftBehind` covers a memory that a wired Reset cleared.
- `CapabilityNameGuardTests` and `WireEnumMirrorTests`: `MemoryRequest` is gone; the first now uses `ActivationNodeKind`.

**No reachable state is refused.** `NoStateANetworkReachesIsRefused` runs 400 seeded random networks for 60 ticks each, with resets and several sources in one tick. The blind reviewer's probes were run against the repaired code: 24 of 25 passed, including all the network, identity and sensor-date probes. The other, "cancel while an advance is held", sent a Cancel with no target, which the wire refuses before the simulation is reached. That case is still untested; the blind reviewer will supply a corrected probe.

**Slip:** the first `content/puzzles.json` edit was sent together with its Anvil validation, not after it. The same text had been validated earlier.

| Check, on the uncommitted repair | Result |
| --- | --- |
| Five builds | exit 0, 0 warnings |
| Static guard classes | 931 passed, 0 failed, 0 skipped |
| Affected classes of the main test project | 6,694 passed, 0 failed, 0 skipped |
| E2eRunner | 375 passed, 0 failed, 0 skipped |
| Coverage | 135 passed, 0 failed, 0 skipped |
| Maintainability, diff check | 0 violations, exit 0 |

- Not run: the full round, and the merge with `origin/main`. Both wait for the coordinator.

## E9 Second review round and repairs

24 December 2026, on `a09b749d`. The findings (R2-1, A, B, C) and repairs are in the contract's Review Triage Log. Main's `docs/design` held no rule against C: the sentence about the authored state was this branch's own, and it now names the exception.

**Shared allocator** (coordinator ruling). A covered budget now grants every request exactly.
- *How coverage is decided.* Requests and budget are rounded products. The total is added with each step rounded down and compared with the budget's next value up.
- *Offline check.* A scratch f32 model, not the engine, ran 180,000 random sets of 1 to 40 loads that add up to the rating, at three tick lengths. None was missed, and a copy of the committed read's budget check accepted all of them.
- *A true shortage is still scaled.* In the model one extra 1 W load always scaled every load. The largest shortage still taken as covered was 2e-7 of the demand for one load, 4e-7 for six and 4e-6 for a hundred.
- *Where the last rounding unit goes.* A power-limited source pays it from its balance, so it is debited. When the balance itself is the limit, payment stops at the balance. A store or standing draw then records only what was paid (for a standing draw this changed at the merge: it records its grant, E11). An airflow or drive lane could do that same sliver of work unpaid, in the source's last supplied tick only. In a shortage the unit stays with the source.

**Test mistakes corrected before the checks below:** the new grant-level fixture named the wrong output terminal, and the new coil fixture shared one demand parameter. The half-precision guard refused a word in a test comment, which was reworded.

| Check, on the uncommitted repair | Result |
| --- | --- |
| Five builds | exit 0, 0 warnings |
| Affected classes of the main test project, with supply, airflow, drive, store and lesson classes | 5,370 passed, 0 failed, 0 skipped |
| Static guard classes | 930 passed, 1 failed (the comment), 0 skipped |
| That guard and `SignalNodeNetworkTests`, after the rewording | 50 passed, 0 failed, 0 skipped |
| Maintainability, diff check | 0 violations, exit 0 |

- Not run: the full round, and the merge with `origin/main`.

## E10 Allocator repairs A1, A2 and C

24 December 2026, on `5787964d`, from the informed review (A1, A2) and the blind review (C). The findings and repairs are in the contract's Review Triage Log. This replaces how E9 says coverage is decided.

- *A1 and C.* Rounding the running total down gave every idle or tiny request a whole step of the total. The offline model in E9 held no such requests, which is how the defect was missed. By the coordinator's ruling each request is now rounded down one step of its own size, and their compensated `f32` sum is compared with the budget's next value up. The committed read's budget check is unchanged.
- *A2.* The allocator's summary now says who pays the rounding, as E9 does. A standing draw records its grant since the merge, because the allocator grants no more than the source offers apart from this rounding (E11).
- *Ruling.* The coordinator accepts the unpaid rounding step in a source's last supplied tick under the game-grade tolerance. The blind review confirmed that it never repeats in a shipped part.
- *Failing first.* With the rule of `5787964d` in place the new tests failed: the idle and tiny lanes, the read's acceptance, and the fan Run at 120 and 240 Hz with "Electrical source exceeded its tick grant." The first form of the fan bench had one ball, did not spend the whole grant and passed; two balls side by side do.

| Check, on the uncommitted repair | Result |
| --- | --- |
| Five builds | exit 0, 0 warnings |
| Signal node, supply, airflow, fan, motor, drive, energy, battery, lamp, store, ledger, read and lesson classes, before the fan bench got its second ball | 1,974 passed, 0 failed, 0 skipped |
| Signal node, electrical supply, airflow, composable supply, drive split and fan classes, on the final code | 376 passed, 0 failed, 0 skipped |
| Static guard classes | 931 passed, 0 failed, 0 skipped |
| Maintainability, diff check | 0 violations, exit 0 |

- Not run: the full round, and the merge with `origin/main`.

## E11 Merge with main, and a standing draw commits its grant

24 December 2026. Main `859295521a73294fa793943d7dfe22ad3661509e` merged into `89e40c1f`, which both reviewers had passed. The engine change below is newer than their approvals.

**Merge.** Seven conflicts: `AdmissionRefusal.cs` (main keeps 66 to 68, this branch's refusals are now 69 to 76), `sprint-status.yaml` and `TODO.md` (both sides kept), and the cards CAT-003, EL-090, GAP-09 and RAD-14 (this branch's text). Outside the conflicts, `ScalarObservations.cs` asks `HoldsBalance` whether a source holds charge, two test calls take main's new `shaftCollected` argument, and the cards' balloon citations follow the moved lines.

**Defect found.** Main's shaft-paid source holds only one tick's collected work. Three 5 W coils on a 15 W one left the third a rounding step below its rating on every tick, at 60, 120 and 240 Hz, so a full-power threshold on it never asserted.

**Coordinator ruling.** A standing draw commits its grant. This changes the rule in E9 and E10 for standing draws only.
- *Reason.* The allocator grants no more than the source offers apart from its own rounding, and a source still pays no more than it holds.
- *Paths checked by reading the code.* Each source reads its offer, reserves, then pays its stores and draws at once. Airflow and drives pay later, at L8. A draw has one source, and the re-split concerns drives only. No path empties a source between its offer and a draw's payment.
- *Mechanical work.* Airflow, drives and stores keep the paid amount.
- *A battery's last tick.* It reads full power only if what is left covers the request apart from rounding. Three 30 W coils on 36 J read full for 48 ticks and then nothing. On 36.36 J they read full for 48 ticks and then under 70 %.

**A test bound corrected twice.** `DrawsClaimNoMoreThanTheirSourceHeldApartFromRounding` failed at first on the assertion that the source's debit is at most what it held; it now reads the balance left. It then failed at 2.56e-7 against a bound of 2.5e-7. That bound had left out the rounding of the allocator's sum. The allocator's own comparison allows 1.2e-7 for the requests, 1.2e-7 for the budget and 0.6e-7 for the sum, so the bound is 3e-7.

**Defect in published main.** `HalfPrecisionGuardTests` fails on main `85929552`: it refuses a word in a comment of `native-clock.ts`. The comment is reworded here.

| Check, on the uncommitted merge | Result |
| --- | --- |
| Five builds | exit 0, 0 warnings |
| Wide affected classes, before the test bound was corrected | 2,643 passed, 7 failed, 0 skipped. One was that test. Six were guard classes, which need compiler logs this run did not have |
| Supply demand, shaft supply, signal node row and electrical supply classes, on the final code | 170 passed, 0 failed, 0 skipped |
| Static guard classes, with compiler logs | 957 passed, 1 failed (the comment above, reworded afterwards), 0 skipped |
| Diff check | exit 0 |

- Not run before the commit: the full round, registration, maintainability and `tsc`. They run on the merge commit.

## E12 Full round on the merge commit, and one repair after it

24 December 2026. The round ran on the merge commit `df5c4fbfc85c6176d8f337c49d9517c4b5325323`, with a clean tree before and after.

| Check on `df5c4fbf` | Result |
| --- | --- |
| Five builds | exit 0, 0 warnings |
| Main tests | 9,324 passed |
| E2eRunner | 378 passed |
| BundleElements | 366 passed |
| Coverage | 135 passed |
| WorkerAotGuard | 17 passed |
| **All projects** | **10,220 passed, 0 failed, 0 skipped** |
| Registration filter | 1,265 passed, 0 failed, 0 skipped |
| Diff check, `tsc` | exit 0 |
| Commit hook | 162 passed, 0 skipped |
| Maintainability | **failed, 1 violation**: `MachineWorld.PresentWorkshopRead` has complexity 29, limit 25 |

**Repair.** The violation came from main: its drag hotfix grew that method, and this branch does not change it. The telemetry block moved unchanged into its own method, `RecordTelemetry`, still inside the same `try`.

| Check, on the repaired code | Result |
| --- | --- |
| Five builds | exit 0, 0 warnings |
| Static guard classes | 958 passed, 0 failed, 0 skipped |
| Presentation, palette, hint, installation, link and catalogue classes | 1,033 passed, 0 failed, 0 skipped |
| Maintainability, diff check | 0 violations, exit 0 |

- The full round was not repeated after this repair.
- Not run: browser tests, the Release worker build and the web publish.

## E13 Both verdicts, and the merge with main `2f2e3e36`

24 December 2026. The blind review passed the code and tests of `3abfcf52` with one Low. The informed review passed its five items and ended Fail on one finding alone, R4-1, the same Low: text that still described the old rule for a standing draw. `4dbc91ac` corrects it in comments and one design sentence. Main `2f2e3e360a3cf9603ed320414288f3f96c53fb3c` is then merged into `4dbc91ac`.

- *Conflict.* `TODO.md` only: main's paragraph on its own lane, this branch's paragraph on this one.
- *Merged without a conflict, read line by line.* `workshop_wire.fbs`, `WorkshopObservationProjection.cs`, `workshop-observation.ts` and `WorkshopWireTests.cs`. Main adds the clock derivation's uncertainty to the reply observation and widens the recovery scenarios. This branch changes the signal, threshold and run length records. No line of one side reads a field of the other. The records `deferred-work.md` and `sprint-status.yaml` keep both sides' entries.
- *Refusal numbers.* Main still ends at 68; this branch's are 69 to 76.
- *Playable levels.* All 15 state `run_seconds`.

**Source lines this branch added in or after its merges.** Everything else in the merged tree is main's text or was in `89e40c1f`.

| File | Line | Commit |
| --- | --- | --- |
| `WorkshopPhysicsEngine.Supply.cs`, `GrantTickSupply` | A standing draw's debit is its grant; the source is paid through `SourcePayment` as before | `df5c4fbf` |
| `ScalarObservations.cs` | A source's charge level needs a payment kind that holds a balance | `df5c4fbf` |
| `AdmissionRefusal.cs` | Numbers 69 to 76 | `df5c4fbf` |
| `MachineWorld.Gpu.cs` | `RecordTelemetry`, moved out of `PresentWorkshopRead` unchanged | `3abfcf52` |
| `native-clock.ts`, `PhysicsGpuAbi.Electrical.cs`, `PhysicsElectricalRead.cs`, `ScalarObservationValues.cs`, `SupplyContractValues.cs`, `ElectricalSourceValues.cs` | Comments only | `df5c4fbf`, `4dbc91ac` |
| The merge with `2f2e3e36` | None | |

- The full round, registration, maintainability and `tsc` ran on the merge commit `01f3865a`: E14.

## E14 Full round, approval and Chrome trial on `01f3865a`

24 and 25 December 2026, on `01f3865a7ac9bee818d78b240ed531f3f7651ff5`, with a clean tree before and after.

| Check on `01f3865a` | Result |
| --- | --- |
| Five builds, with matching compiler logs | exit 0, 0 warnings |
| Main tests | 9,341 passed |
| E2eRunner | 378 passed |
| BundleElements | 366 passed |
| Coverage | 135 passed |
| WorkerAotGuard | 17 passed |
| **All projects** | **10,237 passed, 0 failed, 0 skipped** |
| Registration filter | 1,265 passed, 0 failed, 0 skipped |
| Maintainability | 0 violations |
| Diff check, `tsc` | exit 0 |
| Commit hook | 162 passed, 0 skipped |

**Approval.** The coordinator granted SnapshotApproval on `01f3865a`. It extends to the records commit that adds this entry.

**Chrome trial.** The Release bundle was published from `01f3865a` and served locally. The machines were built and run with pointer, keyboard and visible controls only, in the angled 3D view of a desktop window, one browser at a time.

| Machine | Seen in the final run |
| --- | --- |
| Struck switch and untouched switch | The struck one starts its Fan and lights its lamp; the untouched one does neither |
| Exactly-one gate, all four inputs, and one without supply | The Fan turns for the first or the second input only |
| Latch, reset by a Delay | The Fan starts, then stops |
| Hold timer and Delay | The Fan stops after the hold; the delayed lamp lights after the direct one |
| Three 108 W electrical Fans on a 324 W Battery | All three turn |
| Three Motors with shaft-driven Fans on a 330 W Battery (added) | All three turn |
| Small and full Battery, each with a Motor and a shaft-driven Fan | The Fan on the small one stops; the other keeps turning |
| Switch machine after Reset, and after Save, page reload and Load | Same picture and same behaviour each time |
| Lesson *Wait for it* | Solved |

**Every stopped attempt.** None was a fault of the game, and the game reported no fault or console problem in any attempt.

| Attempt | Cause | Correction |
| --- | --- | --- |
| Switch machine, first try | The script loader added a helper that does not exist inside the page | Run without that loader |
| Exactly-one gate, first try | The script placed the Battery behind the parts panel | Battery moved |
| Three electrical Fans, first try: one Fan read as still for a moment | The blades look the same every 116 ms, close to the time between two looks | Five looks at uneven times |
| Flat Battery, first try: the Fan never stopped | The script expected a Fan to use its rated power in empty air. A jet pays only for its work on what it blows at, so the Battery stayed full | A Motor and a shaft-driven Fan, which use 108 W |
| Save and Load, first try: 1.83 % of the picture differed | The picture included the parts panel, which had scrolled | Only the bench is compared |

- The switch, gate, latch, timer and lesson machines ran before the look times were corrected. They were not repeated; the switch machine ran again inside the Save and Load one.
- *Not played:* the other four gates, the Counter, the Pressure plate, the Linear pusher, the Battery switched during a Run, the Clutch, the other four lessons and the end of an unsolved Run. They follow publication.
- *Not tested:* a phone, touch, and the frame rate.
- Remote build, Pages and deployment are unverified. Browser qualification is pending until the post-catalogue phase.
