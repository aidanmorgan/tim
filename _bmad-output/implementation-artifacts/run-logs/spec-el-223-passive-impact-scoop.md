# Run log: EL-223 Passive impact scoop

Contract: [spec-el-223-passive-impact-scoop.md](../spec-el-223-passive-impact-scoop.md). Baseline `ff7ccb63` (origin/main). Worktree `lane-basketball-seam-flush`, branch `el-223-scoop-delivery`. Implementer: the lane's implementation subagent (Claude Opus 5.5), planning and implementation in one pass under the owner's 19 December direction; review step skipped by instruction (the coordinator runs independent review). Raw outputs live under `.tools/el-223-evidence/` (not committed).

## Session environment

- node v26.12.1; dotnet 10.0.403 (global.json 10.0.403, rollForward latestFeature); wasm-tools 10.0.114/10.0.100 for SDK band 10.0.400; restore OK (`.tools/el-223-evidence/env.log`).
- `VerifyPolicy --bmad-check --route Auto`: 0 structural findings; its semantic conditions (blind-hunter, edge-case-hunter, intent-alignment) follow the review tier. This slice is engine tier (contract Code Map).
- Skill rendered from this checkout's `.claude/skills/bmad-build-auto` (policy is this checkout's policy).

## Planning scout

Read-only scout (haiku-discovery). Its unverified items were checked directly:
- Constant moving-body mass with a non-identity principal frame is present (Motor and Clutch hinge bodies). The scout's "narrower" reading was wrong.
- An offset centre of mass on a hinge moving body flows through the compiler (`engine/gpu/WorkshopPhysicsCompiler.cs:20`) and the revolute rows' arms (`engine/gpu/RevoluteRows.cs:67-68`), but no Run exercises it on a hinge: present, untested. The probe's empty-swing return is its first exercising check.
- Zero ports: present (`Ports => []`, Ramp). No per-body collider ceiling exists.
- The coverage reader refuses a ledger entry with no S owner today (`tools/Coverage/NamedPackageSources.cs:101-108`), and the live `CurrentCatalogueTests.ActualPartIdentityTableDeclaresEveryCatalogueResource` admits a package Id only through a catalogue or a named binding, so the reader change and the binding are required for the package to exist.
- The own-anchor reader case is not this slice's: `todo-412` appears once in requirements.md, immediately followed by `sequence-task-377`, and the ledger entry holds that one todo link.

## Design probe (declared before the first run)

Inputs: the adopted design (card §6, OD6) exactly as recorded, written as the package itself (the adopted design, not tuning; the card's "no production code changes" is about the engine). Probe file `CuriousContraptions.tests/ImpactScoopDesignProbe.cs`, deleted before the candidate.

Rig, world frame, pivot at (0, 3, 0):
- Deck: Ramp length 1.0, width 1.3, level, top at y 2.05 (pivot frame −0.95), spanning x −1.56 to −0.56.
- Run-up, rising towards −x from the deck's far end: a 12° Ramp of nominal 3.0 m (slab 3.1 m, extended 0.05 m past both joints); a 25° Ramp of nominal 2.835 m (slab 2.935 m); a top 25° Ramp of nominal 2.835 m (slab 2.885 m, extended at its lower joint only).
- Ball start: at rest, its contact point 0.45 m below the top Ramp's upper end, 2.830 m above the deck top. The drop is chosen from the 30 November rig's v ≈ 3.27 √h: h = (5.5 / 3.27)² = 2.83 m.
- Tennis ball run: `tennis` with mass 1 kg and radius 0.34 m; its other parameters keep their defaults (bounce 0.85, drag 0.04 s⁻¹), because the card fixes only radius and mass.

Pass conditions, per ball, one run each, no tuning:
1. Fixture validity first: the deck speed, read at the first tick whose centre is at or past x −1.06 (0.5 m before the deck's end), is 5.5 ± 0.2 m/s. Outside the band, the run is a fixture fault and is re-run with a corrected drop.
2. Over the 8 s guard that starts at the deck read, from committed reads: the same body throughout; no move above 0.15 m between ticks; every value finite.
3. At the guard's end: the ball's centre within 0.02 m of the rails' rest height, pivot-frame y −0.168 (−0.25 + √(0.34² − 0.33²)), which is 0.442 m above the −0.61 entry centre; speed under 0.1 m/s at every tick of the last 1 s; centre x ≤ 0.34 (swing-clear) and ≥ −0.13 (over the rails).
4. The empty swing back below 10°.
5. The hinge angle inside ±146° at every tick.

Predictions:
- Deck speed about 5.5 m/s for both balls.
- Capture at 5.5 m/s (ball centre 0.66 m below the pivot, spin opposing): L = 5.5 × 0.66 − 0.0462 × 5.5 / 0.34 = 2.88 kg·m²/s; I_tot = 0.1607 + 0.4392 + 0.046 = 0.646 kg·m²; ω = 4.46 rad/s; 6.43 J after capture. Lift cost 8.13 (1 − cos θ) J, so the pair would stop near 78°, past the guide's 70°. The perch is reached, but with little margin.
- Both balls perch at pivot-frame y −0.168 ± 0.01, x between −0.05 and 0.3. The empty swing settles near −3°, the angle that puts its centre of mass under the pivot (atan(0.0428 / 0.8281)).

### C1 result (`.tools/el-223-evidence/probe-run1.log`)

- **Basketball: fail, in band.** Deck speed 5.564 m/s (inside 5.5 ± 0.2). The pair swung up with the predicted energy: at 74° the ball was nearly at rest (0.2 m/s) at pivot-frame (0.54, −0.27), 0.34 m above entry, held against the guide's near-vertical lower wall. The swing reached its 80° stop. Nothing was left to carry the ball round the guide to its top (−0.089, a 0.08 m hump over the perch height). Ball and cup fell back together. The ball dropped out of the tilted cup onto the frame base (centre y −0.960, its bottom on the base top at −1.30), and the cup came to rest on it at 36.6°. Every tick was finite, the largest move between ticks was 0.047 m, and the hinge stayed within [−2.4°, 80.0°].
- **Tennis ball: fixture fault.** Deck speed 5.865 m/s, outside the band, so the run does not count. For the record, it left over the back of the scoop (x 4.2 m), with the swing peaking at 70.9°. Its corrected drop is (5.5 / 5.865)² × 2.83 = 2.49 m.
- **Prediction against observation.** Energy after capture and the stall angle match the prediction: stop near 78° against 80° observed. About 1.6 J was lost between 54° and 74° as the guide engaged (guide friction, ball slip in the cup, facet bumps). "Perch with little margin" was wrong: the margin was negative. The hump to the guide top, together with those losses, exceeds the energy left at 5.5 m/s.
- **Escalation (card, design probe):** C1 failed in band, so it is not tuned. Under OD7's rule, up to two further candidates may be derived on paper and probed once each, the same way. If neither passes, the step stops and reports to the owner.
- **Tennis verdict.** It is not re-run on C1. The in-band Basketball failure already fails C1. The Tennis ball did not escape over the back wall or the guide. Like the Basketball, it fell back out of the cup onto the frame base (pivot-frame y −0.960 at t 420), then rolled off the base's +x end. C2 needs no separate fix for an escape path.
- **Offset centre of mass reaches the solver.** Before arrival the empty swing hung at −2.39°. Its centre of mass is under the pivot at −2.96°, and hinge friction holds it anywhere within ±asin(0.05 / (0.2 × 9.81 × 0.829)) = ±1.76° of that, so the band is −4.72° to −1.20°. A centre of mass at the pivot, or one without its x offset, would have stayed at the authored 0°. This is the first Run that exercises the present-but-untested capability. The final test asserts the hang band from the declared values.

### C2 (derived on paper from the C1 budget, declared before its run)

**Budget.** Capture conserves the pair's angular momentum about the pivot, L = 3.63 (orbit) − 0.0462 × 16.2 (opposing spin) = 2.88 kg·m²/s. How much of it becomes swing energy depends on the cup's grip:
- C1's grippy cup (friction 0.5) locks the ball's spin to the cup, so the spin's −0.75 counts against the orbit: 2.88² / (2 × 0.646) = 6.43 J.
- With a slick cup, only normal impulses act through the ball's centre, so the spin does not couple and the orbit keeps 3.63: 3.63² / (2 × 0.600) = 10.98 J.

Lift to the guide top is 6.38 J (ball 5.10, swing 1.28). C1 lost 1.55 J between 54° and 74° (guide transition and in-cup slip). Scaled up to C2's energy that is 2.65 J, a deliberate over-estimate. The ball needs at least 0.98 J at the guide top to stay on the inside of a 0.20 m arc (v² ≥ g × 0.20). Margin: 10.98 − 6.38 − 2.65 − 0.98 = +0.97 J, positive after C1's measured loss.

**Changes from C1, each traced to the budget:**
1. Swing material friction 0.5 → 0 (restitution 0.05 unchanged). This removes the spin lock, worth +4.55 J.
2. Frame material friction 0.05 → 0 (restitution 0 unchanged). This removes the guide's friction loss. It also prevents a paper-predicted defect on the perch:
   - A ball delivered round the inside of an arc arrives with a clockwise spin of about v / 0.31, which is rolling towards +x on a floor, while it is moving −x.
   - On rails that contact the ball at |z| 0.33 (an effective rolling radius of 0.082 m), any friction turns about 0.07 × ω of that spin back into +x travel: about 0.7 m/s at 10 rad/s, towards the swing.
   - With a frictionless frame the spin does not couple. Rolling resistance (pair maximum 0.035, angular only) spins it down.

Geometry, mass, hinge and the rails' rest height are unchanged. The rest height stays 0.442 m above entry, which is at or above 24x's 0.40 m floor.

**Per-ball drops (deck band 5.5 ± 0.2 m/s):** Basketball 2.83 m (C1's, in band at 5.564); Tennis ball (5.5 / 5.865)² × 2.83 = 2.49 m, which puts its contact point 0.805 m further down the top Ramp.

**Pass conditions:** conditions 1–5 above, unchanged.

**Predictions:**
- Each deck speed is in band.
- At about 56° the pair has 6.8 J and the ball moves at about 3.2 m/s. The swing reaches its 80° stop and the ball rides the guide alone, reaching the top at about 2 m/s, above the 1.4 m/s it needs to stay on the guide.
- The ball leaves the last plate heading −x, drops 0.09 m to the rails, and slides to the end plates, which contact it when its centre is at x ≈ −0.05.
- Perch: pivot-frame y −0.168 ± 0.01, x −0.06 to 0.1. The empty swing returns to between −4.7° and −1.2°.
- Hinge range [−5°, 80°].

### C2 result (`.tools/el-223-evidence/probe-run2.log`): pass, both balls

| Condition | Basketball | Tennis ball (1 kg, 0.34 m) |
|---|---|---|
| 1. Deck speed in 5.5 ± 0.2 m/s | 5.564 | 5.536 |
| 2. Same body; largest move between ticks ≤ 0.15 m; finite | yes; 0.047 m; yes | yes; 0.047 m; yes |
| 3. Perch height within 0.02 of 0.442 above entry | 0.441 (y −0.169) | 0.441 (y −0.169) |
| 3. Speed < 0.1 m/s over the last 1 s | 0.0000 | 0.0000 |
| 3. Centre x in [−0.13, 0.34] | −0.049 | −0.049 |
| 4. Empty swing back below 10° | −4.44° | −4.44° |
| 5. Hinge inside ±146° | [−5.00°, 80.00°] | [−5.00°, 79.99°] |

**Basketball trajectory.** About 6 ticks after the deck read the ball entered the cup at 5.4 m/s. The pair rose together to the 80° stop, reached about 40 ticks after the deck read, with the ball at 1.6 m/s. The ball then rode the guide alone. It crossed the top at pivot-frame y −0.090 at 1.25 m/s, dropped to the rails 0.09 m lower, slid at about 1.23 m/s, and stopped dead against the end plates at x −0.049, 110 ticks (0.9 s) after the deck read. The empty swing fell back, touched its −5° stop and settled at −4.44°.

**Against prediction:**
- The deck speeds, the perch height (−0.169 against −0.168 ± 0.01), the end-plate stop (−0.049 against ≈ −0.05) and the hinge range all match.
- The top speed of 1.25 m/s was below the predicted 2 m/s and below the 1.4 m/s estimate for staying on the arc. The ball still stayed on the guide, because the plates are a polygon and the arc is shorter than a semicircle. The transition loss was larger than the scaled 2.65 J.
- The empty swing's settle angle (−4.44°) is inside the predicted band −4.72° to −1.20°, at its stop-side end because it returned onto the −5° stop.

**Coverage reader (C1 row).**
- Red: `.tools/el-223-evidence/coverage-red-build.log`. The new tests do not compile against the baseline reader (xUnit2002: `Decision` is a non-nullable value type), so a binding without a decision cannot be expressed.
- Green: `.tools/el-223-evidence/coverage-green.log`, 132 of 133 passing. The one failure is the live `ActualPartIdentityTableDeclaresEveryCatalogueResource`: the package exists, but the card's binding section has not been added yet.

## Test predictions (declared before the first run of `ImpactScoopTests`)

The tests run on the probe rig, with the two 25° Ramps at the card's maximum of 3.8 m so that A5's trailing ball fits. The deck-speed guard re-checks that the run-up still gives each band.

- **A1:**
  - Basketball (2.83 m drop): rise 0.441 and x −0.049, perched. Tennis ball (2.49 m): the same.
  - Empty swing between −5° and −1.2°.
  - 1 m/s control (0.09 m drop): the ball rolls into the cup or rocks back onto the deck; maximum rise about 0.01 (only the swing's small tilt), final about −0.05 (on the cup floor) or 0 (back on the deck).
- **A2 (0.82 m drop, about 3 m/s):** swing peak about 53° (3.27 J against 8.1 (1 − cos θ) J). Ball maximum rise about 0.26, while still in the cup. It falls back and ends at a rise of about −0.05 to 0.
- **A3:**
  - Back: the ball strikes the guide's lowest plates head-on and rebounds up the run-up. Maximum rise about 0.05.
  - Side (scoop turned 90° about y, moved 0.3 m along x): the ball strikes the post and the side wall along the hinge axis, which turns nothing. Maximum rise about 0.05.
  - Off centre (rig at z 0.5): the ball strikes the side wall's front edge and the post. Not carried; maximum rise below 0.15.
  - Front control: perched.
- **A4:**
  - r 0.425: rides onto the side-wall tops and arms, or is stopped by them. It never settles 0.025 below its entry over the cup.
  - r 0.38: drops 0.05 onto the cup floor.
  - r 0.30: is carried, falls between the rails (gap 0.66 > 0.60) and is not perched.
- **A5:** the trailing ball reaches the deck 0.2–0.3 s after the first. The first is perched. Both are present at every tick, with steps at most 0.05 m.
- **A6 (0.37 m drop, about 2 m/s):** kinetic energy at the deck read about 2.8 J, so the bound is about 0.34 m. Maximum rise about 0.12 (θ about 35°).
- **A7:**
  - After Reset the ball is at its start within 1 mm and the swing at 0° (its authored angle).
  - The second Run perches the ball again.
  - Save and load preserve the instances. The forged parameter is refused as `OutOfRange` (the same refusal as ImpactLever's out-of-range parameter).
- **A8:** about −2.4° after 2 s.

### First run of `ImpactScoopTests` (`.tools/el-223-evidence/scoop-tests1.log`, trajectories `dump0–2.txt`)

**Passed as predicted:**
- A1, both balls, including the 1 m/s control.
- A3 Front, Side and OffCentre.
- A6, A7 and A8.
- The collider Specs row.
- A7's forged parameter was refused as `OutOfRange`, as predicted.

**Failed:**
- **A3 Back: fixture.** Turned 180°, the guide overhangs the deck by 0.33 m, so the ball stopped dead against plate k0 at x −1.17, before the deck read at −1.06. Not carried, as intended. The scoop moves 0.5 m along +x so that the read comes before the obstacle; the guide plates then stand 0.1 m clear of the deck's end.
- **A5: fixture.** The lead ball read 5.807 m/s. Both balls start from rest on the same slope, so their 0.75 m spacing (0.07 m clear) closes where the lead reaches the gentler 12° Ramp, and the trailing ball pushes it. The spacing becomes 1.5 m (0.634 m higher). Predicted gap about 0.35 s; the guard band becomes 0.1–0.6 s.
- **A2: wrong prediction, no gameplay defect.** At 2.865 m/s the ball rose only 0.144 m (to the guide's lower wall at x 0.47), then fell back out under the cup onto the base and rolled off it. The swing peaked at 71.9°, against the predicted 53°. The slick cup lets the ball separate from the back wall as the floor tilts, so the swing, relieved of the ball, rises alone. The swing's peak is therefore not the stall's observable; the ball's rise is.
  - The row becomes: the ball's centre never reaches the perch floor (0.40 above entry).
  - A carried ball crosses the guide top 0.52 above entry. A stalled ball is stopped by the guide's lower wall: C1 at 0.34, here 0.14.
  - The threshold is the 24x floor, not fitted to 0.144.
- **A4 oversize: wrong observable, no gameplay defect.** The r 0.425 ball struck the arms and side-wall tops, knocked the swing up to its 80° stop, and rolled under the raised cup across the frame base (its centre at y −0.875, 0.425 above the base top), then off the base. It never sat in the cup and rose at most 0.055 over the scoop. "Inside the cup" (x ≥ 0 and below the deck height) also catches a ball rolling on the base under a raised cup, so it is not the observable for entry.
  - The row becomes: the oversize ball is not carried (rise over the scoop below 0.2).
  - Boundary r 0.38: carried (rise over the scoop at least 0.2), the same threshold from the other side.
  - Undersize r 0.30: not perched (unchanged).

**Predictions for the rerun:**
- Back: rise over the scoop about 0.0, since the ball stops against the guide or falls into the 0.1 m gap.
- A5: lead in band, gap 0.3–0.4 s, first ball perched.
- A2: rise 0.144 < 0.40.
- A4: oversize 0.055 < 0.2. r 0.38 carried to at least the guide's lower wall (≥ 0.3): it is 0.76 m across, inside the arms' 0.79 m, and its centre is 0.62 below the pivot like the Basketball's. r 0.30 not perched.

### Rerun (`scoop-tests3.log`; final form `scoop-tests4.log`, 12 of 12 passing; per-row values in `metrics.txt`)

- **A4: r 0.38 not carried, against the prediction.** It rose 0.102, knocked the swing to 80° and rolled off, as the oversize ball does. The guide is sized for the 0.34 m ball: a 0.76 m ball's centre runs 0.159 m from the guide's centre, not 0.200, so it wedges at the lower wall earlier. This supports the card's narrowed cargo band; it is not a defect. The r 0.38 boundary row is dropped. The row's inner boundary is the supported ball itself, A1's Tennis ball at r 0.34, as the card's P4 paragraph states. Design answer 5 is rewritten accordingly.
- **One rise measure.** The "over the scoop" rise (x > −0.56) was −∞ for the back and side arrivals, which never pass the deck's end, so the assertion passed vacuously. Every row now uses the maximum rise after the deck read. The values below are that measure.

| Row | Observed (prediction) |
|---|---|
| A1 Basketball | 5.565 m/s; perched at rise 0.441, x −0.049, at rest; guide top crossed at 0.519; swing peak 80.0°, end −4.44° (0.441, −0.049) |
| A1 Tennis ball | 5.537 m/s; the same, guide top 0.520 (the same) |
| A1 control | Basketball 0.808 m/s, Tennis ball 1.036 m/s; maximum rise 0.000 for both (about 0.01) |
| A2 | 2.865 m/s; maximum rise 0.145 < 0.40; swing peak 71.9° (53°, missed: see the first run) |
| A3 back / side / off centre | 5.565 m/s; maximum rise 0.018 each (≈0.05, ≈0.05, < 0.15). Back and side stop dead on the deck against the guide or post (frame restitution 0). Off centre knocks the swing to 80° and rolls off past it. |
| A4 | Oversize 0.056 < 0.2 (as predicted). Undersize r 0.30 carried (0.591), fell between the rails and was rocking in the returning cup at 8 s (0.71 m/s); not perched (as predicted). |
| A5 | Gap 0.200 s (0.3–0.4); first perched, rise 0.441; largest step 0.061 m (≤ 0.05; the trailing ball's fall off the base); finite. The second ball ran under the raised cup and off the base. |
| A6 | 1.907 m/s; KE 2.547 J, bound 0.310 m; maximum rise 0.000 (0.12, missed). The swing took the momentum (peak 69.6°) and the ball fell back out at the bottom. |
| A7 | Ball at its start within 1 mm and swing at 0° after Reset; second Run perched; save and load equal; forged parameter `OutOfRange` (all as predicted) |
| A8 | Within [−4.72°, −1.20°] (−2.4°) |

**A stalled ball can prop the cup.** In the A1 control the 0.8 m/s Basketball fell from the cup's front onto the frame base, at x −0.22 under the swing's sweep, and the returning cup rested on it at 31.3°. C1 did the same at 36.6°. The Tennis ball at 1 m/s and the A6 ball instead rolled off the base.
- Why: as the cup tilts, the gap between the deck's end and the lip opens, and a slow ball slides out of the frictionless cup through it.
- Recorded as plain physics of a stall, the same reading as OD9's propped cup. Decided 19 Dec 2026 by implementer under owner delegation.
- No row asserts where a stalled ball rests. The card states the behaviour, and the report flags it for the coordinator.

**Adopted design: C2.** C1 geometry and mass, with a slick cup and a slick frame (friction 0). Decided 19 Dec 2026 by implementer under owner delegation, inside the card's escalation rule: one paper-derived candidate, probed once, passed. The probe file is deleted before the candidate, and the rig moves into `ImpactScoopTests` as the shared fixture.

## Full round 1 (20 December 2026)

- **Setup.** The compiler-proof capture (five binlogs), with 0 warnings and 0 errors in each solution and web build. Raw output: `.tools/el-223-evidence/round.log`.
- **Maintainability gate:** violations 0 and both canaries PASS (`.tools/el-223-evidence/maintainability.log`). Coupling dependencies: contract 4705, model 4, intrusive 0.
- **Result.**
  - WorkerAotGuard 17, Coverage 133, BundleElements 334 and E2eRunner 374 all passed.
  - CuriousContraptions.tests: 8,190 passed, 2 failed, Skipped 0.
  - The registration filter failed on the first of the two.
- **Failures.** Both are shared guards that read every package. Neither is a gameplay defect.
  - `PackageRuntimeParityTests.EveryDerivedCompiledLaneIsItsF32ClosedForm`: "body 40 inertia tensor [0,0] is 0.0332786…, closed form 0.00606…".
    - The oracle takes a dynamic body's first collider as its closed form. The swing's first collider is an arm box; the body is a compound of thirteen boxes whose hinge declares the compound's moments.
    - The compiled 0.03328 is the declared 0.03325 turned into the body axes, so the compiled lane is right.
    - Repair: a named compound branch beside the Windmill's (whose disk model is likewise not its first solid). The swing's closed form is its hinge's declared principal moments and frame.
  - `WorkshopPhysicsLawTests.TheShippedSolverNamesNoElement`: "WorkshopPhysicsEngine.RowLedger.cs:141: element-specific code 'Passive'".
    - The scan's element words come from the catalogue Ids, so `passive_impact_scoop` adds "passive". The solver's `ContactWorkEffect.Passive` is the generic contact-work effect (an occurrence paying no debit) and names no part.
    - Repair: that exact qualified form joins the reviewed qualified names, as `CaptureLatchPhase.Clear` did, with theory rows: the qualified form is generic, and a bare `Passive` is still found. No solver code changes.
  - Decided 20 Dec 2026 by implementer under owner delegation. Renaming the package Id was rejected, because the Id is the card's identity; renaming the solver enum was rejected, because it would be an engine change made for an element's name.
- **Recheck.** Parity, both scan theories, the catalogue-word fact and `ImpactScoopTests`: 85 passed, 0 failed, Skipped 0 (`.tools/el-223-evidence/fix1-tests.log`). Full round 2 follows.

## Full round 2 and close (20 December 2026)

- **Capture.** A fresh compiler-proof capture: five binlogs, 0 warnings and 0 errors, with no analyzer warning lines anywhere in the log (`round2.log`).
- **Tests.** Registration filter 928/0/0. Full round 9,052 passed, 0 failed, Skipped 0 (CuriousContraptions 8,194). Against the baseline 9,031 / 8,177 that is +21 / +17, from the new scoop, art-row, scan-row and catalogue-reader tests.
- **Other gates.** Maintainability gate repeated with violations 0 and both canaries PASS. `git diff --check ff7ccb63` clean.
- Committed as `4bd60c39` through the hook (151/0/0), unpushed.

## Pre-handback audit and full round 3 (20 December 2026)

- **Findings** from the advisor audit of `4bd60c39`:
  - Round 1's parity repair compared the compiled lanes with the declaration they came from. It proved passthrough, not that the declared moments match the swing.
  - The registration filter missed `WorkshopPhysicsLawTests`, a guard a new package Id trips. The workflow's rule adds such a class in the same slice.
- **Parity repair.** The scoop branch is now an independent compound oracle.
  - The swing's compiled boxes take their share of 0.2 kg by volume. Each box tensor is turned by its pose and moved to the declared centre of mass; the sum is compared with the compiled tensor within 2e-4 kg·m². The smallest declaration slip that changes the swing, a dropped 0.063 rad frame, moves an element 4.5e-4.
  - The boxes' volume-weighted centroid is compared with the declared centre of mass within 1 mm.
  - Prediction: both hold, since the declaration was derived from these boxes and rounded to four figures. Observation: both held.
  - The branch asserts that every collider on the swing body is a box. An empty box set would give NaN and fail, so the branch cannot pass vacuously.
- **Filter.** `FullyQualifiedName~WorkshopPhysicsLawTests` added to the filter in `docs/delivery-workflow.md`, with its selection count.
- **Anchors.** Every anchor the rewritten card links resolves: `el-223-probe-rig`, `el-223-adopted-design`, `el-223-coverage-reader`, `el-223-first-planning-step`, `el-223-design-probe-result`, `todo-412`, `sequence-task-377` and `element-223`.
- **Round 3** (`round3.log`), all 0 failed and Skipped 0:
  - a fresh capture: five binlogs, 0 warnings;
  - the registration filter: 1,058 tests;
  - the full round: 9,052 tests, CuriousContraptions 8,194.
- The scoped check before it, parity plus both scan theories, the catalogue-word fact and `ImpactScoopTests`, passed 85/0/0 (`fix2-tests.log`).
- The candidate is amended through the hook, unpushed; its SHA is in the coordinator handback. Publication waits for test-quality-cleanup sub-slice D.

## Review round 1 repair: candidate C3, derived on paper (20 December 2026, before any run)

The coordinator's rulings on `eb20e35f` are in the contract's Review Triage Log. Candidate C3 keeps C2's swing (geometry, 0.2 kg, slick cup, hinge) and guide, and changes three frame details.

**1. Open floor (ruling 1, stall clearing).**
- A stalled or refused ball leaves the cup's front through the gap that opens between the deck's end (x −0.56) and the tilting lip. It then lands on the base slab (top y −1.30) near x −0.22, under the cup's rest position (x ±0.45, floor bottom −1.05).
- The base cannot be sloped to clear the ball:
  - toward −x the deck's end face holds the ball at x −0.22 (−0.56 + 0.34);
  - in z the posts (x ±0.075, |z| 0.475–0.625, down to y −1.30) stand in the way of a 0.68 m ball centred at x −0.22;
  - toward +x the cup's floor is only 0.25 m above the slab.
- C3 replaces the slab with two feet under the posts: 0.9 × 0.1 × 0.175 at (−0.25, −1.35, ±0.5625), |z| 0.475–0.65. The floor between them is open, 0.95 m wide against the 0.68 m ball, and lies under the whole sweep.
- A ball leaving the cup's front then falls clear below the part: in the rig onto the workbench, pivot frame y −3.12, 2.98 m below the pivot. That is outside the swing's reach (1.142 m) plus the ball's radius, 1.48 m. Nothing is left under the cup, so the swing returns to its hang.
- The carry never touches the base, so the carry is unchanged.

**2. Secure perch (ruling 3).**
- C2's rails held the ball on their inner edges at |z| 0.33, a contact normal asin(0.33/0.34) = 76° from vertical, with a 0.66 m gap against a 0.68 m ball.
- The carried ball sweeps radius 0.32–1.00 m from the pivot at z = 0. A support nearer the ball's centre band would be struck during the carry, or by the arriving ball, and the fingers' depth bands rule out moving it elsewhere. So the stance can only narrow so far.
- Inner edge |z| 0.29 is the narrowest stance that clears both balls:
  - contact normal asin(0.29/0.34) = 58.5°;
  - gap 0.58 m, so the ball is 0.10 m wider than the gap (0.02 before);
  - each rail's normal force falls from 2.06 mg to 0.96 mg.
  - At 0.28 the arriving ball's clearance falls to 0.007 m; at 0.27 the rails would strike it.
- **Rails:** 0.38 × 0.03 × 0.05 at (0.0556, −0.3625, ±0.315), turned 5° about z so they fall towards the end plates. The top line runs from y −0.364 at x −0.135 to −0.331 at x 0.244. The rails share the fingers' depth band at |z| 0.29–0.31, but they never meet: the rails lie within 0.44 m of the pivot, and the fingers are at least 0.72 m from it.
- **End plates:** 0.03 × 1.375 × 0.05 at (−0.145, 0.2925, ±0.315), reaching down to the rails' bottom. **Beams:** moved to z ±0.315.
- **Rest point:** the ball stops against the plates' inner edges with its centre at x −0.13 + √(0.34² − 0.29²) = 0.047, and rests on the rails with its centre at y −0.170. That is 0.440 above entry, over 24x's 0.40 floor, and within 0.52 m of the pivot, inside the returning swing's 0.72.
- **Clearances:**
  - arriving ball (its top at |z| 0.29 is at y −0.4325 on the deck): 0.038 m under the rails' low end;
  - carried ball (radius 0.663, inner reach 0.4855 at |z| 0.29): 0.049 m from the rails' far corner, radius 0.437;
  - ball on the guide path: 0.07 m, at its top (0.345, −0.101).
- The 5° fall holds a perched ball against the plates with gravity: 0.86 m/s² along the rails, against whatever spin it lands with.

**3. Frame friction 0.3 (ruling 2, the catalogue value); the cup stays at 0.**
- The ball enters the guide still spinning at about −16 rad/s, its deck roll, because the slick cup cannot change its spin. Its speed along the guide is lower, so it is spinning faster than rolling there.
- On the guide's inner face that spin has the rolling sense of a loop, so friction there turns spin into speed along the path. The carry should gain, not lose.
- On the rails the ball lands moving −x with the loop's sense of spin, which is backspin for rolling −x. Its rolling speed is (5v − 2v)/7 = 3/7 v, still towards the plates, which stop it dead (restitution 0).
- Rolling resistance and the 5° fall then bring the spin to rest against the plates.

**Mass (ruling 8).** The 0.2 kg swing is fixed by the card's adopted design (OD6, "Swing (0.2 kg, uniform)"), the probe input "exactly as recorded", and by the card's original §2. It is kept, and the card cites it.

**Undersize row (ruling 3).** With a 0.58 m gap, a ball of radius 0.30 (0.60 m wide) now rests on the rails, low and insecurely: it sits 0.077 above the edges, 0.38 above its entry. The undersize row therefore uses radius 0.27 (0.54 m wide), which falls between the rails.

**Predictions** (Run outcomes; each row's tolerance is set by its defect, not by these numbers):

| Case | Predicted |
|---|---|
| 5.5 m/s Basketball and r 0.34 Tennis ball | Perched at (0.047, −0.170) at rest; rise 0.440; swing peak 80.0°, minimum −5.0°; the empty swing back in its hang band |
| Perched ball's spin | Under 0.05 rad/s by the end of the 8 s guard |
| 0.8, 2 and 3 m/s Basketball | The ball falls through the open floor to the workbench, its centre about 3.0 m from the pivot. The swing ends at rest (under 0.02 rad/s) in −4.72° to −1.20° by the end of the guard. Rise at 3 m/s about 0.15; at 0.8 m/s 0.000, under the 0.097 bound |
| Depth offsets ±0.03 and ±0.05 | All perched; the 58.5° edges centre the ball |
| Undersize r 0.27 | Lifted above 0.40, then passes between the rails inside their span |
| Oversize r 0.425 | Not lifted (under 0.2) |
| A5 trailing ball | Falls through the open floor, ending outside the 1.48 m reach |
| Island energy, ball and swing, 5.5 m/s | No sustained gain over the admitted state, and transients under 7.8 mm |
| A8 | The empty swing stops after one half-swing at −2.40° (Coulomb: 2.96 − 2 × 1.76 = −0.56 past equilibrium), at rest by 2 s |

The island-energy reading depends on how the engine's per-tick contact-island count treats the hinge rows. The probe measures that count before the row is written.

### Probe 1: C3 with frame friction 0.3 (`.tools/el-223-r4/probe1.log`, `probe2.log`)

| Case | Predicted | Observed |
|---|---|---|
| Perch rest point | (0.047, −0.170), rise 0.440 | Exactly that, at depth ±0.03 |
| Centred 5.5 m/s carry, both balls | Perched | **Failed.** The ball reaches the end plate at t+78 s/120 still spinning at 3.8 rad/s. Friction turns that spin into a roll back up the rails at 0.5 m/s, off their top end (x 0.244) and onto the swing's back. It rests there at (0.54, −0.33) and holds the swing on its −5° stop: a jam. |
| Depth ±0.05 | Perched | **Failed.** Guide friction steers the ball from side to side (z swings between ±0.06), and it reaches the guide's top at 1.7 m/s instead of 2.8. It rises 0.431 and falls back out of the cup's front, to the workbench. |
| Stalls at 0.8, 1.9 and 2.9 m/s | Fall through; the swing at rest in its band | As predicted: the balls end 3.3–5.5 m from the pivot on the workbench; the swing ends at −4.44°, still to 1e-4 rad/s |
| A5 trailing ball | Clear | Clear, 11.5 m |
| Back, side and 0.5 m off centre | Not lifted | Rises 0.018, 0.139 and 0.039 |
| Oversize | Not lifted | Rises 0.056 |
| Velocity lane | Centre-of-mass velocity | The swing's speed equals ω × its centre-of-mass arm (ratio 1.0000) |
| Contact count | The swing's hinge counted | From tick 1 the count is 2: the ball on the Ramp and the swing on its hinge. Measured against the admitted state, a free 0.44 m lift (4.3 J) would hide under the run-up's 7 J of losses, so that reference cannot catch the defect. The energy row therefore launches the ball in free flight at the cup (count 1 until it touches) |

**Decided by implementer under coordinator ruling 2:** the frame stays at friction 0. The catalogue's 0.3 fails both the carry and the perch. The reasons are per surface:
- the guide steers an off-centre ball and slows it;
- the end plates and rails turn leftover spin into a roll off the perch;
- the posts and feet share the frame body's single material.

**Prediction for probe 2 (frame friction 0), recorded before the run:**
- the centred, ±0.03 and ±0.05 arrivals perch at (0.047, −0.170) and come to rest;
- the perched ball's spin decays under 0.1 rad/s through rolling resistance, which is uncertain;
- the stalls are unchanged;
- the r 0.27 ball falls between the rails;
- in the free-flight energy run the count is 1 (the swing) until the ball touches, and the sustained excess stays within 12 μJ.

### Probe 2: C3 with frame friction 0 (`.tools/el-223-r4/probe3.log`)

| Case | Observed |
|---|---|
| Centred Basketball and Tennis ball, depth ±0.03, A5's first ball | Perched at (0.047, −0.170), as predicted |
| Perched Tennis ball | **Still spinning at 16.3 rad/s.** Its rolling resistance is 0, and so is the frame's, so on slick edges nothing removes the spin it brought from the deck. The Basketball (0.035) is still. |
| Depth ±0.05 | **Failed.** The ball rises 0.477, falls back out of the cup's front and rests on the deck. |
| Stalls, A5's trailing ball, back, side, 0.5 m off centre, oversize | As predicted, unchanged |
| r 0.27 ball | It is lifted 0.61 but never reaches the rails' span. It loses the guide at its top and drops through the open middle between the guide and the rails' end (x 0.28), then leaves through the open floor to the workbench. |
| Free-flight energy | The count is 1 (the swing on its hinge) until the ball touches at tick 6. The reference is tick 5 and the sustained excess is −0.283 J. The ball perches at (0.047, −0.170), at rest. |

**Cause of the ±0.05 failure (paper check against the path):**
- A ball 0.05 off centre is 0.24 from the nearer rail's inner edge, not 0.29.
- Its section in that plane therefore reaches 0.241 above its centre, not 0.1775.
- On entry its centre is at about −0.60, so it reaches −0.36, while the rails' underside at their low end was at −0.39.
- The ball clips the rail (z velocity −1.25 m/s between t+18 and t+24), then rocks between the guide fingers (z ±0.13) and the sides (inner face 0.40), and loses its speed below the guide's top.
- The paper clearance of 0.038 assumed a centred ball.

**Repair, decided by implementer under coordinator ruling 3:**
- **Rails raised.** The top now runs from (−0.137, −0.290) to (0.202, −0.261). The box is 0.34 × 0.03 × 0.05 at (0.0338, −0.2902, ±0.315), still 5°, with its underside at −0.320 at the low end.
- **Clearances for a ball 0.05 off centre:**
  - entering: 0.039;
  - during the carry: the rails' far corner lies 0.34 from the pivot, inside the carried ball's reach of 0.42.
- **End plates** shortened to the rails' underside: 0.03 × 1.305 × 0.05 at (−0.145, 0.3275, ±0.315).
- **Frame rolling resistance 0.035**, the catalogue Ball's, so slick rails still spin a Tennis ball down. Every static catalogue frame has 0. On slick edges only rolling resistance can remove spin, through rows bounded by C_rr·r·ΣN with C_rr the larger of the pair's two coefficients.
- **Undersize row:** it asserts "lifted, then fell back below entry, ending clear of the swing". The r 0.27 ball drops through the perch's open middle before it reaches the rails' span. That rules out the same defect, an undersize ball held like the supported one.

**Prediction for probe 3, recorded before the run:**
- the centred, ±0.03 and ±0.05 arrivals perch at about (0.047, −0.097), rise 0.51, at rest;
- the ball lands on the rails' high corner and continues to the plates;
- the perched Tennis ball's spin falls under 0.1 rad/s within the guard (paper decay about 2.5 rad/s², so 16 rad/s takes about 6.3 s; marginal);
- the r 0.27 ball is lifted, falls and ends clear;
- the stalls and A5 are unchanged.

### Probe 3: rails raised and shortened (`.tools/el-223-r4/probe4.log`)

| Case | Predicted | Observed |
|---|---|---|
| Centred Basketball and Tennis ball, A5's first ball | Perched at about (0.047, −0.097), rise 0.51 | As predicted: (0.047, −0.096), rise 0.514, at rest, spin 0 for both balls |
| Perched Tennis ball's spin | Under 0.1 rad/s | 0.000 |
| Depth ±0.03 | Perched | **Wrong.** The ball rises 0.511 and falls back out onto the deck |
| Depth ±0.05 | Perched | **Wrong.** It rises 0.485 and falls back out onto the deck |
| r 0.27, stalls, A5's trailing ball, refusals | As before | As predicted |

**Cause, from the paths:**
- The entry was clean: the offset balls kept their depth offset through t+36.
- On the guide every offset ball rocks from side to side between its two strips (z ±0.13), with an amplitude near its arrival offset; friction 0 never damps it.
- It leaves the guide's top slower and lower than the centred ball: the 0.03 ball at (0.316, −0.121) at 1.06 m/s, against (0.31, −0.097) at 1.30 m/s centred.
- It then strikes the rails' high corner, (0.202, −0.261), from the side, with a contact normal about 39° from vertical. Restitution 0 stops it dead, and it falls back into the gap between the rails' end and the guide's end.
- Probe 2's longer rails (end at 0.244) had caught the ±0.03 ball; the ±0.05 ball stalls further out, near x 0.36, in both geometries.

**Advisor checkpoint after three attempts (CLAUDE.md, three attempts per issue).** The perch is restored to probe 2's rails and end plates, keeping the frame rolling resistance of 0.035. A paper feasibility check follows, not a fourth variant.

### Probe 4: probe 2's rails with rolling resistance 0.035 (`.tools/el-223-r4/probe5.log`)

Predicted and observed:
- both centred balls, the ±0.03 rows and A5's first ball perch at (0.047, −0.170), at rest, spin 0;
- the stalls fall through and the swing settles at −4.44°;
- the r 0.27 ball is lifted 0.612, falls and ends clear;
- ±0.05 rises 0.477 and falls back onto the deck.

**Feasibility check on paper (from the logged numbers):**
- A rail edge that catches the ±0.05 ball where it drops, near (0.37, −0.35) at |z| 0.29, lies 0.157 m from the centred carry's path point (0.525, −0.375). That is inside the centred ball's 0.1775 section in that plane, so the carry would strike it.
- Probe 2's entry clip on the ±0.05 ball came from where the end-plate bottom meets the rail's low end, near (−0.13 to −0.137, −0.395). The ball's 0.241 section, centred at (−0.2, −0.61), comes within 0.226 of it.
- No straight rail at |z| 0.29 catches the ±0.05 ball and also clears the centred carry.
- **STOP: cut to acceptance** (contract, Review Triage Log).

**Scoped run after the test rewrite** (`.tools/el-223-r4/scoped-tests.log`, `scoped-coverage.log`; uncommitted tree):
- `ImpactScoopTests`, `VisibleSolidColliderTests` and `PackageRuntimeParityTests`: 126 passed, 2 failed (`ASlightlyOffCentreArrivalIsStillPerched` at ±0.05), 0 skipped.
- `Coverage.Tests`: 135 passed, 0 failed, 0 skipped.
- The parity guard passes with its bounds tied to the declaration's rounding (centre 1e-4 m, tensor 3e-5 kg·m²).
- The free-flight energy row passes: reference tick 5, sustained excess −0.283 J.
- No full round was run and the candidate is not amended, pending the coordinator's decision on the ±0.05 rows.

**Correction (advisor review).** The ±0.05 ball never crests the guide. On probe 2's geometry it peaks at (0.43, −0.134), turns back at x 0.378 (the guide's top is at x 0.345), and falls back through the guide's middle and out of the cup's front. No perch on the far side can catch it. The cause is lost crest speed, not the perch's reach.

### Probe 5: the deck band's edges, centred Basketball (prediction recorded before the run)

- **Concern.** With frame friction 0 the centred ball crosses the guide's top at about 1.3 m/s (probe 3); at friction 0.3 it crossed at about 2.3 m/s (probe 1). The band's low end has never been run.
- **Drops**, by the √h scaling from 2.83 m → 5.565 m/s:
  - 5.3 m/s needs 2.83 × (5.3 / 5.565)² = 2.57 m;
  - 5.7 m/s needs 2.97 m.
- **Prediction:**
  - at 5.3 m/s the arrival has 1.44 J less kinetic energy. About half of that reaches the orbit, so the crest speed falls from 1.3 to about 0.5 m/s. The ball probably still crests and perches, with little margin;
  - at 5.7 m/s it perches.
- If 5.3 m/s fails, the carry is not reliable inside its own band. That is the coordinator's STOP condition, and it outranks the ±0.05 rows.
- **Observed** (`.tools/el-223-r4/probe6.log`; the probe test was then deleted):

| Arrival | Crest speed | Rise | Outcome |
|---|---|---|---|
| 5.282 m/s | 1.18 m/s | 0.440 | Perched at (0.047, −0.170), at rest, spin 0; the swing back at −4.44° |
| 5.699 m/s | 1.35 m/s | 0.440 | Perched, the same |

- The crest-speed prediction was too pessimistic: 1.18 m/s against about 0.5. The centred carry holds across the deck band, so the STOP stays scoped to the ±0.05 rows.
- **Material lever.** A frame body takes one material (`SceneBodyGeometry`: entry zero owns the base body). Separate guide and perch materials, a grippy guide for crest speed with a slick perch, would therefore need an engine or schema change, not a declaration change.

## Coordinator ruling on the ±0.05 STOP (20 December 2026)

- **Ruling** (under owner delegation): design C3 is accepted. The scoop's alignment tolerance is ±0.03 m: arrivals within ±3 cm of the centre line perch. The ±0.05 rows were the coordinator's round-1 addition, not owner acceptance, so they become boundary rows that pin the defined outcome. The undersize observable (lifted, fell back below entry, ended clear) is accepted. A frame with two materials is deferred to [`#static-frame-per-surface-material`](../deferred-work.md#static-frame-per-surface-material), owned by the engine queue.
- **Boundary row A3c** (`BeyondTheAlignmentToleranceTheBallIsRefusedClearOfTheSweep`, depth ±0.05). After the arrival fixture it asserts: not perched; the ball in front of the sweep; the ball at rest; the swing settled in its hang at rest; finite positions; no move between ticks above 0.15 m.
- **"Clear of the sweep" for this row.** The radial **Clear** (centre farther than 1.142 + r from the pivot) cannot hold here: the refused ball rests on the deck 1.115 m from the pivot, against 1.482. It is still out of the swing's reach, on the deck side. The row uses a second sufficient condition, **in front of the sweep**: the ball's nearest x, centre x + r, lies below the swing's least x over its hinge range.
  - The least x comes from the swing boxes (card §6), not from the observation. Turned by θ, a swing point (x, y) lies at x cos θ − y sin θ. Every swing point has y ≤ 0 and x ≥ −0.45, so its least x over −5° to 80° is at the −5° stop, and the least corner there is the floor's front-bottom corner (−0.45, −1.05): −0.45 cos 5° − 1.05 sin 5° = −0.540 m. The lip's front corner gives −0.535; at 80° every point lies at x ≥ −0.005.
  - The plane x = −0.540 then separates the ball from every swing box at every angle and depth.
  - Defect it excludes: a refused ball left inside the sweep (in the cup, against the lip or under the swing) blocks the swing's return or the next ball's entry.
- **Expected, not blind.** Probe 4 and the scoped run already showed the end state (`.tools/el-223-r4/scoped-tests.log`): both depths end at (−0.934, −0.610) on the deck, last-second speed 0.000, spin 0.054; the swing ends at −4.44° with last-second spin 0.0000. The row is therefore expected to pass, with the ball's nearest x at −0.594, 0.054 m in front of the plane.
- **Observed** (`.tools/el-223-r4/scoped-tests2.log`; build `scoped-build2.log`, 0 warnings): `ImpactScoopTests`, `VisibleSolidColliderTests` and `PackageRuntimeParityTests` passed 128 of 128, 0 failed, 0 skipped. These are the same 128 cases as before the ruling: A3b keeps ±0.03 and A3c takes ±0.05. A3c passes at both depths, as expected.
- **Count prediction for full round 4**, against round 3's 9,052 on `eb20e35f`:
  - `ImpactScoopTests` goes from 12 cases to 19. Removed: A3's front row. Added: A3b ×2, A3c ×2, A9 ×3 and A10.
  - `CurrentCatalogueTests` gains 2 cases, the two new refusals.
  - No other test file changes its case count.
  - Predicted totals: CuriousContraptions 8,201; Coverage 135; WorkerAotGuard 17; BundleElements 334; E2eRunner 374; total 9,061. All with 0 failed and Skipped 0.

## Full round 4 on `895263c0` (20 December 2026)

- **Identity.** `.tools/el-223-evidence/env4.log` records HEAD `895263c0ce081c75c29397594123e7908e1ba5a5` and an empty `git status --short`; Node v26.12.1, SDK 10.0.403. The amend ran through the pre-commit hook (`commit-hook3.log`: its scoped tests passed 151, 0 failed, Skipped 0).
- **Compiler-proof capture** (`round4.log`): five binlogs (`playtest`, `solution`, `web`, `check-staged-tests`, `verify-policy`), 0 warnings and 0 errors.
- **Registration filter:** 1,060 passed, 0 failed, Skipped 0: WorkerAotGuard 17, Coverage 87, BundleElements 208, E2eRunner 97, CuriousContraptions 651. The two new `CurrentCatalogueTests` refusal rows account for 1,058 → 1,060.
- **Maintainability gate:** violations 0, both canaries PASS; coupling contract 4705, model 4, intrusive 0.
- **`git diff --check ff7ccb63`:** clean (`diff-check3.log`).
- **Full round:** 9,061 passed, 0 failed, Skipped 0: WorkerAotGuard 17, Coverage 135, BundleElements 334, E2eRunner 374, CuriousContraptions 8,201. Every per-project count matches the prediction.
- This section and the contract's Verification results were added after the round by a documents-only amend.

## Merge with main and the recheck's Low items (20 December 2026)

- **Merge.** `git merge --no-commit origin/main` (`fd8bd173`), committed through the hook as `a9917323` (parents `7b160f0e`, `fd8bd173`; `merge-hook.log`, its scoped tests 151 passed). `TODO.md` conflicted on its Next line: main's line kept, with EL-223's branch and contract restored. `deferred-work.md` and `sprint-status.yaml` merged cleanly; the `named-el-223` comment now names the merge.
- **Recheck items** (blind N1–N3, informed R1–R2, all Low), in one commit on top of the merge:
  - N1/R2: the `PerchFloor` comment now gives C3's 0.44 rise.
  - N2: `Clear` takes the hinge-plane distance √(x² + y²), where the 1.142 m reach is defined; in 3D some corners reach about 1.185 m, for example (0.45, −1.0, 0.45).
  - N3/R1: card §2 states C3's distance clearances, derived from the boxes:
    - rails: corners at most 0.437 m from the pivot (the rail's low outer corner, (0.246, −0.361)); fingers at least 0.721 m (the back walls' top inner corners, (0.40, −0.60));
    - end plates: x −0.16 to −0.13 from y −0.395 upwards. A finger point reaches x ≈ −0.145 only from a hang angle of −93° or lower turned through the hinge range, which holds only for floor and lip points, all at least 1.0 m out, so at y −0.99 or lower;
    - beams: underside 0.92 m, above the swing's highest point, 0.339 m.
- **Prediction.** No row changes outcome. Every ball that `Clear` checks ends far beyond the reach in the hinge plane: the stalls on the workbench at y −3.12, the r 0.27 ball 4.68 m out, A5's trailing ball 12 m out. The A3c ball's in-plane distance is the same 1.115 m (z ≈ 0). Merged full round: CuriousContraptions 8,196 and total 9,056 (main's 8,172 and 9,026, plus this slice's +24 and +30).

## Full round 5 on `a819b309` (20 December 2026)

- **Identity.** `.tools/el-223-evidence/env5.log` records HEAD `a819b309cd089bb97f8d5b2206a6ae9c21d8d4ba` and an empty `git status --short`; Node v26.12.1, SDK 10.0.403. The recheck commit ran through the hook (`recheck-hook.log`: its scoped tests passed 151, 0 failed, Skipped 0).
- **Compiler-proof capture** (`round5.log`): five binlogs, 0 warnings and 0 errors.
- **Registration filter:** 1,060 passed, 0 failed, Skipped 0: WorkerAotGuard 17, Coverage 87, BundleElements 208, E2eRunner 97, CuriousContraptions 651.
- **Maintainability gate:** violations 0, both canaries PASS; coupling contract 4705, model 4, intrusive 0.
- **`git diff --check origin/main`:** clean (`diff-check-main.log`).

| Project | Predicted | Observed |
|---|---|---|
| WorkerAotGuard | 17 | 17 |
| Coverage | 135 | 135 |
| BundleElements | 334 | 334 |
| E2eRunner | 374 | 374 |
| CuriousContraptions | 8,196 | 8,196 |
| Total | 9,056 | 9,056 |

- All with 0 failed and Skipped 0. Every test from main passes on the merged tree. As predicted, no row changed outcome under the hinge-plane `Clear`.
- This section and the contract's round 5 results were added by a documents-only commit after the round.
