# Run log: Story 12.4, Pneumatic Bellows (CAT-010)

Append-only. Contract: [spec-12-4-pneumatic-bellows.md](../spec-12-4-pneumatic-bellows.md).

## E1 — Entry and history (30 November 2026)

Owner request (30 November 2026, relayed by the coordinator): "refresh the content based on the updated design then work out how to deliver the work". Planning owner: Claude Code planning session dispatched by the coordinator, working only in `.claude/worktrees/bellows-12-4` at `0c95d0a5394c3f73d3658c39ac849b50f56b06d8` (`git rev-parse HEAD`; `git status --short` empty at entry). Planning only: no build, full round, mutant, browser run, commit, stage or push. `TODO.md` is the coordinator's and was not edited.

History, read-only reference evidence (not context, not policy, not a prerequisite), in the Codex workspace `/Users/aidan/orca/workspaces/tim/tim-12-4-bellows` (baseline `4f193bb2`, 21 November 2026, uncommitted):
- `_bmad-output/implementation-artifacts/spec-12-4-pneumatic-bellows.md` (status blocked) and `_bmad-output/implementation-artifacts/run-logs/spec-12-4-pneumatic-bellows.md` (entries 1–5: preflight, scout `/root/bellows_capability_scout`, planning boundary, audit `/root/bellows_planning_audit` with gas Incomplete and a B4/B6 test-plan patch closed by Scoped Pass).
- `_bmad-output/implementation-artifacts/spec-engine-axial-gas-nozzle.md` and its run log (draft, planning Incomplete on outlet control and inlet law).
- Its uncommitted `TODO.md` diff recorded four blockers: gas, nozzle and refill; directional prismatic damping; repeatable prismatic stroke observation; continuous prismatic-travel presentation; with registration derivation queued first. Registration derivation has since published (`8d1d68aa`) and S3 derived the remaining per-package lists.

What changed between that draft and this revision:
- Authority: CAT-010 was audited and repaired on 22–23 November 2026 and wins on conflict. It adds rows B12 (visible solids, bound-art class) and B13 (work chain), a declared spring rest position (8 N preload) and the owners `ENGINE-GAS-NETWORK` (chamber, nozzle, damping, stroke), `ENGINE-CAPABILITY-INSTANCES` (travel driver, coordinator decision 29) and `ENGINE-JOINT-KINDS` (spring rest).
- Design: `docs/finite-gas-foundation.md` was folded into `docs/design/` by `2ffc0d89`; `7d5a0262` restored target-only wording. Citations now point to `docs/design/multi-domain-simulation.md` §1 and §4, `constraints-drives-and-transmissions.md` §2, `sensors-controllers-and-events.md` §1 and §3, `animation-and-rendering.md` §2.2, and EL-039's pneumatic conventions.
- Order: owner decisions 3a, 18, 22 and 24a now place every element after the engine programme and the gas, liquid and thermal engines, in campaign first-use order. The draft's "replan right after four prerequisite publications" no longer holds.
- The legacy September Bellows (`parts/BellowsPart.cs`, removed after `82992b84`) is history only.

Authorities loaded at `0c95d0a5` are listed in the gas run log E1 (same session, same set), plus `docs/planning/requirements.md` rows current-cat-010 and sequence-task-312 and epics Story 12.4.

## E2 — Capability probe commands (planning owner, read-only)

Gas-side commands and test-existence checks are in the gas run log E2. Bellows-side additions:
- `sed -n 90,130p CuriousContraptions.Abstractions/MechanicalContractValues.cs` → `PrismaticSliderDescriptor` fields: frames, limits, stiffness, damping, compression, collision flag, moving body, drive; no rest position.
- `sed -n 1,60p CuriousContraptions.Abstractions/CoordinateTravelValues.cs` → `CoordinateTravelDeclaration(Id, Owner, RevoluteConstraintId Coordinate, Threshold)`, phases Accumulating and Reached, one ordinal.
- `sed -n 1,40p CuriousContraptions.Abstractions/ElementPresentation.cs` → drivers include `CommittedRevoluteAngle` and `CommittedPrismaticPhase`; no continuous prismatic driver. `PresentationRouteTests.DriverRuleMatrix` (`:112`) classifies them.
- `rg -ln "AirflowReceiverDescriptor" elements` → Ball, Balloon, Baseball, BowlingBall, TennisBall declare receivers.
- `rg -n "PrismaticSliderDescriptor" elements` → slider packages PoweredGate, WoundSpring, LinearPusher, Springboard (R3a's consumers); `rg -l CoordinateTravel elements` → Windmill only (R3b's consumer).
- `sed -n 2224,2250p docs/coverage/catalogue-elements.json` → `bellows` entry exists in the same shape as `windmill`; no coverage edit is planned.
- `grep -n '^status' spec-s3-remaining-per-package-lists.md` → done; registration lists are derived.
- Epics Story "Package joints on a dynamic base": hinges and sliders on any support body are admitted by validator and compiler; CAT-010 §2 makes the Bellows root static, so B6's carrier control cannot be built from this package (decision O2).
- Line-number re-verification: the single damping read is `WorkshopPhysicsEngine.cs:619` (the 21 November draft's `:620` is stale).

## E3 — Proposed gas package data (starting values for the replan)

Feasibility numbers are in the gas run log E3. For CAT-010's geometry (fold footprint 1.2 × 0.92 m, A = 1.104 m², rest gap 0.71 m, V_ref = 0.784 m³ at q = 0, V = 0.342 m³ at q = −0.4 m, so A_signed = +1.104 m² with q negative inward):
- Outlet throat 0.05 m², C_d 0.9, cracking difference 5 Pa. A held Bowling ball loads the gas to about 25–29 Pa gauge, so 5 Pa lets it ride the plate to the lower stop with a steady jet of about 1.3 s; stop jitter and contacts that cannot move the plate stay below 5 Pa and give exact zero. A Tennis ball cannot overcome the 8 N preload, so it does not move the plate at all.
- Intake throat 0.2 m², C_d 0.9, cracking difference 5 Pa: a free return completes in under about 1 s.
- Stroke occurrence: inward travel 0.05 m arms one occurrence; re-arm when travel returns above −0.01 m.
These are proposals. Whether the default burst carries B3's cargo is the replan's gameplay finding (CAT-010 §8).

## E4 — Review tier and starting rules

The slice started on 21 November 2026 and finishes under its starting rules: all six Auto layers (loop protocol, Slice shapes and Review tiers, "Bellows 12.4 ... finish under their starting rules"). It is engine tier regardless: the bound-art matcher class changes shared test-harness code in `VisibleSolidColliderTests.cs`, outside the data-only allow-list.

## E5 — Planning gate status and handled messages

No independent planning audit ran on this revision. Status stays blocked. Handled messages: the coordinator's dispatch of 30 November 2026 (scope: planning, records, CAT-010 and FU-06 drafts; no TODO edit; no commit). Records edited in this checkout: `docs/planning/elements/CAT-010-bellows.md` (line 7 note and the §8 gas clause, one line each, line count unchanged so line citations elsewhere hold) and `docs/planning/elements/readiness/completion-ledger.md` FU-06 (location text only, counts unchanged).

## E6 — Self-review correction before hand-back (30 November 2026)

Probe counts corrected to 5 present, 5 narrower, 3 missing (spring rest, chamber row, carrier row), 2 programme-owned, 1 to re-probe; the carrier row goes to decision O2, not to an engine slice. B13 keeps CAT-010's wording "committed expansion work" and states that it maps to the chamber's committed gauge-work read (gas contract D2, gas run log E6). Write-validation history is recorded in the gas run log E6.

### Close note (planning)

Blocked on R0–R5 and owner decisions O1–O4; owner: root coordinator, with R3 owned by the ENGINE-GAS-NETWORK planner. Retry: replan at R6 from published main. No runtime candidate; no measurements of blocked or test time.

## E7 — Owner answers (30 November 2026)

Handled coordinator message (30 November 2026): the owner accepted every recommended default. O1: prerequisites run in roadmap order after S6e–S6g and the engine programme. O2: B6's moving-carrier control is proven by the gas contract's dynamic-base row G5 (`GasJetRuntimeTests.OffsetSourceOnAMovingBasePairsItsReaction`), and Bellows B6 cites it. O3 (gas C1–C3): the gas contract is renamed `spec-engine-gas-network-axial-chamber.md` with its run log, is one slice, and treats the cracking pressure as a difference across the path. O4: Bellows replans at its campaign first-use slot (levels 71–80).

Edits, each validated by Anvil with the exact search/replace or diff before writing, every result `allow`: this contract's context path, gas-contract link, B6 row and test-table cell, carrier probe row, Owner answers section, Implementation Notes item 8, Spec Change Log and Auto Run Result; CAT-010 lines 7, 110 and 116 (line count unchanged, 180); completion-ledger FU-06. The gas run log E7 records the rename, the deletion of the old-name files and the epics wording alignment. E1's citation of `spec-engine-axial-gas-nozzle.md` refers to the 21 November Codex workspace file and stays as history.

### Close note (planning, supersedes the close note above)

Blocked on R0–R5 and the independent planning audit; owner decisions answered. Owner: root coordinator, with R3 owned by the ENGINE-GAS-NETWORK planner. Retry: replan at R6 from published main.

## E8 — Planning-records publication scope (coordinator, 30 November 2026)

- This candidate is a documentation-only planning-records change on parent `0c95d0a5394c3f73d3658c39ac849b50f56b06d8`, worktree `.claude/worktrees/bellows-12-4`, coordinator Claude Code session `d2e511f9`; no runtime, test, tool, schema or policy file changes. Owned paths (nine): the two contracts `_bmad-output/implementation-artifacts/spec-12-4-pneumatic-bellows.md` and `spec-engine-gas-network-axial-chamber.md` with their run logs; `docs/planning/elements/CAT-010-bellows.md` lines 7, 110 and 116; `docs/planning/elements/readiness/completion-ledger.md` row FU-06; the one C3 cracking-pressure sentence in `_bmad-output/planning-artifacts/epics.md`; `TODO.md` (outcome, the S6d predecessor receipt, lanes 1–3 and the EL-223/Bellows open-items sentence); and the S6d run log's E215 publication receipt, which the protocol places in the next published candidate.
- Superseded by E10: after review pass 1 the candidate grew to 17 paths and edits `docs/design/multi-domain-simulation.md`, so it is engine tier. Original text — Review tier: data-only allow-list (records, run logs and ledger rows under `_bmad-output/` and `docs/planning/`, and `TODO.md`), so Verification Gap, the Forward-Only Auditor and the Element-Free Engine Auditor review it; the Element-Free auditor also performs the independent planning audit of both contracts. Verification: the link and anchor check over every changed file, `ArchitectureDocsConsistencyTests` and `WorkshopPhysicsLawTests` (the readers of `TODO.md`, `deferred-work.md` and `sprint-status.yaml`), the full local round on the candidate and the normal hooks.

## E9 — Review pass 1 repairs (planning owner, 30 November 2026)

Handled coordinator message (30 November 2026): review pass 1 returned confirmed findings; E8 above is the coordinator's and is not edited. Every write was validated by Anvil before writing, every result `allow`. The gas contract's share is in its run log E8.

- **B1** Speculative-contact probe row is present: `WorkshopPhysicsLawRestitutionTests.ABallReflectsOffCurvedFeaturesAboutTheTouchNormalAtEverySpeed` (`:272`, in the section "speculative sphere contacts take the touch normal" at `:260`) and `PressurePlateTests.ContactLoadSensorTracker_CountsOnlyRestingContactsOnTheFace` (`:210`), both verified by `rg` at `0c95d0a5`. Counts now 6 present, 5 narrower, 3 missing, 2 programme-owned.
- **B2** Balloon receiver citation is `FanGuidanceTests.ExistingPayloadsReceivePaidLateralGuidanceOnlyWithEnabledFlow` (`:18`; `InlineData(Payload.Balloon, …)` at `:12-13`), with `ElectricalConeGuidesFallingTennisToReceiverWithMatchedControls` (`:132`) for the Tennis ball.
- **B3** CAT-010 §6 row B6 now names `BellowsIntegrationTests.FiveOrientationsPumpAlongLocalX` and cites gas row G5 for the carrier control (O2); the contract's B6 test is renamed to match.
- **B4** The Auto Run Result retry no longer waits on answered decisions.
- **G4 (12.4 share)** An applicability record (E1, E2, E4, E6–E9, D1, D3, D4, D7; the rest carried by prerequisites) and a note that the eight design answers close at the R6 replan.
- Verification Gap: (1) B4 held gauge within 0.25·Δp_c with its reason; (3) B13 energies computed from committed poses and velocities, with a 0.01 J positive floor; (4) B13 no-strike bound 0.01 J with its reason (50 times below the 0.5 J allowance; below the 0.011 J that lifts a Tennis ball 2 cm); (5) B4 window: from the instant plate speed falls below 0.01 m/s, outward mass exactly constant and one stroke for 2 s; (6) sub-preload Tennis-ball control with exact zero, and damping polarity stated (outward = increasing q toward the upper stop; strikes compress undamped); (7) B8 literals `reach` 0 and 12.5, `width` 0; (11) B9 and B10 name their decoded comparisons. B5's early re-press is R3b's re-arm semantics; B5 asserts its consequence.
- CAT-010's §2 and §5 outlet text and §6 B6 row are in this repair (gas run log E8, FO1).

Not closed: none of the relayed findings.

### Close note (planning, supersedes the close notes above)

Blocked on R0–R5 and the independent planning audit; owner decisions answered; review pass 1 repaired. Owner: root coordinator, with R3 owned by the ENGINE-GAS-NETWORK planner. Retry: replan at R6 from published main.

## E10 — Candidate scope and tier after review pass 1 (coordinator, 30 November 2026)

- Owned paths (17): the two contracts and their run logs; `docs/design/multi-domain-simulation.md` §4 (Airflow Source, SealedGas, Chamber and Nozzle rows); `docs/planning/elements/{CAT-010-bellows,TH-17-kettle,TH-35-coffee-pot-steam-vessel,EL-037-air-compressor,EL-038-pneumatic-hose,EL-040-pneumatic-release-valve,EL-042-air-nozzle,EL-045-air-whistle}.md`; `docs/planning/elements/readiness/completion-ledger.md` FU-06; the C3 sentence in `_bmad-output/planning-artifacts/epics.md`; `TODO.md`; and the S6d run log's E215 receipt.
- Tier: engine (a `docs/design/` edit is outside the data-only allow-list; pass 1 also found the epics behaviour change). Pass 2 runs all six layers as a first pass; pass-1 findings are kept and recorded as repaired in E9. Coordinator note: the E215 hash-removal edit was Anvil-validated immediately after it was written instead of before (result `allow`).

## E11 — Conformance to docs/design (planning owner, 30 November 2026)

Handled coordinator messages (30 November 2026): the owner narrowed the candidate (nine files restored to `0c95d0a5`; gas run log E9) and then ruled that `docs/design/` at `0c95d0a5` is the design authority, to which CAT-010, the epics and both contracts conform. E8 and E10 above are the coordinator's and are not edited.

**What conformance changed in this contract and CAT-010.**
- Damping: one declared coefficient, 4 N·s/m (constraints §2 row 5; multi-domain §4 Chamber & Nozzle row "4 N·s/m refill damping"). The per-direction damping slice is gone; the probe row is present (`WorkshopPhysicsLawPrismaticTests.DeclaredDampingRemovesEnergyComparedWithTheSameStopFreeSpring`, `:71`).
- Jet: the design's Chamber & Nozzle law. The piston chamber and the nozzle discharge gas; the airflow source is paid through an ideal nonreversing coupling to the slider coordinate and its flow speed is bound to the plate's committed inward speed × 15 (the design's u = −sliderSpeed × 15 as package data, via `ENGINE-PARAMETER-BOUND-FRAMES`' committed-state binding).
- Stroke: a Threshold signal node on committed coordinate travel with a re-arm level and crossing pulses (sensors §2), owned by `ENGINE-SIGNAL-NODES`; no new event kind. The stroke-occurrence slice is gone.
- B13 now follows CAT-010's conformed row: receivers' work ≤ the plate's payment to the coupled source, and that plus piston work ≤ the striker's loss + 0.5 J; no-strike control exact zero.
- Prerequisites recomputed: R0 S6e–S6g; R1 programme 1–10 (with the capability-instances driver); R2 orders 17, 21, 22 (the threshold row); R3 `ENGINE-GAS-NETWORK` store record then the gas contract; R4 orders 14 and 19 (spring rest, committed-state binding); R5 liquid and thermal; R6 Bellows at levels 71–80. The pass-2 R4/R5 misorder (P2-IA2) is fixed.
- CAT-010 is still 180 lines; conformed lines are 7, 18, 22, 28–31, 63–65, 68, 72–75, 77, 97, 110, 116, 118, 128, 130, 131, 134 and 140, plus the §6 B6 control cell at line 90.

**Proposed package data for the replan:** throat 0.05 m² (E3 feasibility); port conductance chosen so a free return completes in about 1 s; threshold on at 0.05 m inward travel with re-arm at 0.01 m; flow-speed gain 15, clamped at 0.

**Pass-2 test-plan findings carried to the R6 replan (IDs as listed in gas run log E9):** P2-VG1 (B10 mid-travel sample), P2-VG2 and P2-N6 (B4 window detail), P2-EC14 (B4 jitter at rest), P2-VG12 and P2-N7 (B2, B7, B13 positive floors and controls), P2-VG9, P2-VG14 and P2-BH8 (B6 stroke count under carrier, compression source, claim scope), P2-VG5 (`force`, `reach`, `width` behaviour), P2-VG11 (B9 Reset reference), P2-VG16 (build-only parameters), P2-N8 (applicability D2/D5), P2-BH9 and P2-IA5 (starting rules after replan).

### Close note (planning, supersedes the close notes above)

Blocked on R0–R5 and the independent planning audit; owner decisions answered; conformed to `docs/design`. Owner: root coordinator, with R3 owned by the ENGINE-GAS-NETWORK planner. Retry: replan at R6 from published main.

## E12 — Review pass 3 repairs (planning owner, 30 November 2026)

Handled coordinator message (30 November 2026): review pass 3. The full triage, one line per finding, the out-of-scope list (X1–X10, K9) and the register items are in gas run log E11; every write was Anvil-validated first, every result `allow`.

Changes here and in CAT-010 (still 180 lines):
- The jet's payment through the plate's coordinate is cited as gas contract D4, an extension decided from game intent and owned by `ENGINE-GAS-NETWORK`, pending the gas planning gate; "one jet model" wording removed; piston work and the coupled payment are named as two separate costs.
- Proposed values now in CAT-010:29–30: V_ref 0.784 m³, A 1.104 m², throat 0.05 m², port conductance 0.1 kg/(s·Pa), power cap 1000 W, `FlowSense` `Diverging`; threshold asserting at travel −0.05 m and re-arming at −0.01 m, one pulse per assert. These supersede the E3 proposals (cracking difference, intake throat), which belonged to the earlier model.
- B4: Tennis-ball control from the first tick at rest; 3.1–4.1 N load band (some flow, zero pulses). B5: no payment or receiver work during the return; no pulse before re-arm. B8 literals copied into CAT-010. B13: single chain with the piston-work term, gas mass balance, no-strike exact zeros on reads and ≤ 0.01 J on computed energy, and the reason for 0.5 J.
- "Port" is now the internal refill port; the part has no connection ports.
- Status "Blocked"; the R6 replan starts under the rules current at R6 (CAT-010 §8, contract slice identity).
- CAT-010 §8 lists the prerequisites in R0–R6 order; :7 and :18 place capability instances inside the programme; :16 no longer says EL-223 is paused; :65 cites the `8d1d68aa` line.
- R3 owner is the root coordinator; C3 has a tracked home (gas run log E11, K9).

### Close note (planning, supersedes the close notes above)

Blocked on R0–R5 and the independent planning audit (which also settles gas open items O-1 to O-5). Owner: root coordinator. Retry: replan at R6 from published main.

## E13 — Candidate scope after the docs/design conformance (coordinator, 30 November 2026)

- Owned paths (10), superseding E10's list: the two contracts and their run logs; `docs/planning/elements/CAT-010-bellows.md`; `docs/planning/elements/readiness/completion-ledger.md` FU-06; `docs/planning/elements/readiness/owner-decisions-2026-11-22.md` (24g note, 24t, 24u); `_bmad-output/implementation-artifacts/deferred-work.md` (the `bellows-refresh-stale-planning-text` entry for pass-3 items X1–X10); `TODO.md`; and the S6d run log's E215 receipt. `docs/design/`, the epics, TH-17, TH-35 and the EL-0xx specs are unchanged from `0c95d0a5`.
- Tier: engine, kept after the pass-1 mis-tier (narrower and missing probe rows); no `docs/design/` edit. The conformance re-derivation (E11) restarted the pass count; pass 3 ran all six layers and its repairs are in E12 and gas E11. Pass 4 is the restarted count's second pass, so it is unrestricted: every finding it confirms is repaired in this candidate (correction, pass-4 element-free finding). Verification for publication: the link and anchor check, the documentation readers (`ArchitectureDocsConsistencyTests`, `WorkshopPhysicsLawTests`, and the Coverage named-source readers of element specs), and the normal hooks on the candidate commit.

## E14 — Review pass 4 triage and repairs (planning owner, 30 November 2026)

Handled coordinator message (30 November 2026): review pass 4 (forward-only, element-free with provisional final scope, verification gap, blind) on the candidate; `docs/design` stays the unedited authority; E13 is the coordinator's and is not edited. Every write was Anvil-validated before writing, every result `allow`. Reviewer reports: task outputs `adfb21f4076969103` (forward-only), `a2b00fb8e687b282b` (element-free), `acfb2d6552f1645aa` (verification gap) and `a1c89f7cb082d0ead` (blind) in this session's task directory.

**A. Out-of-file items repaired now** (pass 3 was the restarted count's first pass, so none could be deferred):
- X1 · `docs/planning/elements/readiness/batch-d.md` lines 9, 21, 27, 49, 84, 114, 126, 135 · conformed: counts 5/0/1/3, owners `ENGINE-GAS-NETWORK`, `ENGINE-SIGNAL-NODES`, `ENGINE-PARAMETER-BOUND-FRAMES`, `ENGINE-CAPABILITY-INSTANCES`, `ENGINE-JOINT-KINDS`; jet model per §4 with the D4 extension; one damping coefficient; threshold stroke observer; "in flight" removed; line 9's 23 November record marked superseded.
- X2 · `docs/planning/elements/readiness/engine-stories-index.md` lines 65, 72, 74, 103, 143 · §2 row counts: ENGINE-GAS-NETWORK 83 (85 at extraction), ENGINE-SIGNAL-NODES 81 (80); families updated; the driver citation is CAT-010:66; ENGINE-PRISMATIC-STROKE-OBSERVATION maps to the SIGNAL-NODES threshold row. §1 *Unblocks* counts are left as they are: the index derives them from the epics *Unblocks* lines, which stay restored under the owner's narrowing (X4).
- X8 · `_bmad-output/implementation-artifacts/sprint-status.yaml` · key `engine-gas-network-store-record: backlog` added before `engine-gas-network`, with owner and contract reference. The stories index lists stories, not slices, so it gains no row.
- X9 · `docs/planning/requirements.md` `current-cat-010` · the "obsolete scripted stroke" sentence now states the §4 Chamber & Nozzle law ("never a scripted stroke or an ideal force"); the requirement ID, anchor and every other acceptance clause are unchanged.
- X3, X4, X10 and X5's epics/TH half stay restored under the owner's narrowing; X6 and X7 move to the in-flight EL-223 slice and leave this candidate's lists.

**Triage, one line per finding** (verdict; where fixed):
- P4-FO1 · forward-only · gas G2 `:186` pre-decides O-1 · fix: G2 cell now "the carrier's impulse equals the single reaction O-1 selects, for every receiver count including none"; D2 adds "the carrier reaction is O-1's"; `NozzleThrustPushesItsCarrierOpposite` marked provisional.
- P4-FO2 · forward-only · CAT-010:118 "one jet model" vs the P3-FO2 repair record · fix (record): CAT-010:72 was renamed "Jet model"; CAT-010:118 keeps "one jet model", meaning the one §4 law, which is consistent with the upheld P3-FO2 rejection; the P3-FO2 line in gas E11 overstated "removed" and this entry corrects it.
- P4-BH1 · blind · CAT-010:29, :72, 24u · D4 beyond the design · fix in part: B5 and B13 payment clauses marked conditional on gas D4 (CAT-010:89, :97; contract B5, B13; contract `deferred`). Rejected in part: the owner rule keeps `docs/design` unedited and D4 is already labelled an extension pending P3 (gas O-3); amending §4 or dropping D4 is the owner's choice at P3.
- P4-BH2 · blind · CAT-010:88 · load band overshoot and Tennis threshold · fix: band 3.1–3.9 N set down at rest (overshoot ≈ 19 % at ζ ≈ 0.47 keeps it under 0.05 m); Tennis-ball threshold stated as 3.1 N (8 N preload less the 4.9 N plate weight); contract B4 matches.
- P4-BH3 · blind · CAT-010:97 · 0.5 % base · fix: "0.5 % of the chamber's starting gas mass" (CAT-010:97; contract B13).
- P4-BH4 · blind · CAT-010:7, :18, :110, :128 · prerequisite lists disagree · fix: S6e–S6g, run length, connection materials, liquid and thermal labelled roadmap-order predecessors, not dependencies (:7, :18, :128 point to §8).
- P4-BH5 · blind · CAT-010:135 · dead citation `docs/gpu-f32-physics.md:292` · fix: `docs/design/physics-core-and-soa.md` §5 "Sleeping State Machine".
- P4-BH6 · blind · deferred-work X6/X7/X9 · fix X9 (above); X6 and X7 belong to the EL-223 slice (coordinator).
- P4-BH7 · blind · TODO lane 2 · out-of-scope: `TODO.md` is the coordinator's.
- P4-EF1 · element-free · deferral authority for X1, X2, X6–X9 · fix: X1, X2, X8, X9 repaired here; X6, X7 to the EL-223 slice by coordinator instruction.
- P4-EF2 · element-free · E215 approver identity · out-of-scope: the S6d receipt is the coordinator's.
- P4-EF3 · element-free · stale lines · fix: contract Auto Run Result R3 owner is the root coordinator; CAT-010:110 "its one extension (D4)"; CAT-010:136 "Rows B1–B13 (B11 in Story 14.4)"; 12.4 probe marks are now protocol marks (`narrower`, `missing`) with owners in the evidence column, counts 7 present, 4 narrower, 5 missing. E13's wording and the TODO EL-223 line are the coordinator's.
- P4-EF4 · element-free · D4 "excludes input kinds" · fix: "does not add input kinds".
- P4-EF5 · element-free · gas Always funding sentence · fix: "For a chamber-fed jet, receivers are funded by exactly one path".
- P4-VG1 to P4-VG4 · verification gap (blocking) and P4-VG5, P4-VG6 (non-blocking) · carried: not redesigned now (the gas contract is the draft baseline for its own slice); appended to the gas contract's carried list with each smallest fix, listed in its `deferred:`, and the contract states "Planned tests are provisional until the P3 planning gate" (gas run log E12).

**F. Frontmatter `deferred:`.** Neither contract can use `[]`: the gas contract lists O-1, O-2, O-4 and P4-VG1 to P4-VG6 (carried to P3 by coordinator instruction); the 12.4 contract lists the R6-carried pass-2 test-plan findings (E11) and the D4-conditional payment clauses. None is deferred under Re-review scope; each is carried to a named gate.

### Close note (planning, supersedes the close notes above)

Blocked on R0–R5 and the independent planning audit (gas P3, which settles O-1 to O-5 and P4-VG1 to P4-VG6). Owner: root coordinator. Retry: replan at R6 from published main.

## E15 — Candidate scope after review pass 4 (coordinator, 30 November 2026)

- Owned paths (13), superseding E13's list: the two contracts and their run logs; `docs/planning/elements/CAT-010-bellows.md`; `docs/planning/elements/readiness/{batch-d,completion-ledger,engine-stories-index,owner-decisions-2026-11-22}.md`; `docs/planning/requirements.md` (the `current-cat-010` sentence only); `_bmad-output/implementation-artifacts/sprint-status.yaml` (`engine-gas-network-store-record`); `TODO.md`; and the S6d run log's E215 receipt. `deferred-work.md` is no longer changed: pass-4 items X1, X2, X8 and X9 are repaired here, X6 and X7 moved to the EL-223 slice, and X3, X4, X5 (epics and TH half) and X10 stay restored under the owner's narrowing. Coordinator note: the pass-4 record edits to `TODO.md`, the S6d E215 approver line and E13 were Anvil-validated immediately after writing rather than before (all `allow`).

## E17 — Review close and Final diff scope (coordinator, 30 November 2026)

- Passes 5 and 6 (fresh context-free Claude reviewers, re-engaged on their own findings): Forward-Only closed P4-FO1 and P5-FO1 (one carrier-reaction rule for every airflow source); Verification Gap confirmed the P4-VG carry to gas P3 and the B4, B13 and D4-conditional repairs; Blind confirmed the "pending O-3" tags and the B13 no-strike control with its 0.01 J gameplay reason; Element-Free closed its pass-4 findings 1–3 and the piston-work sign (P5-EF1).
- **Final diff scope: Pass** (Element-Free informed reviewer): 13 owned paths (E15) on parent `0c95d0a5394c3f73d3658c39ac849b50f56b06d8`, planning records only; every hunk serves the refresh against `docs/design/` and the delivery plan or a confirmed repair; no unrelated drift; no justified simplification. The 12.4 contract stays blocked behind R0–R5 and the gas contract stays draft awaiting its P3 planning gate; this Pass covers neither, nor any runtime, browser or publication qualification.
- **Close note.** Recurring classes: planning text that departed from `docs/design/` (corrected by conforming to it, owner rule of 30 November 2026), and review spiral when a records refresh tried to settle a future slice's design (narrowed by carrying test-plan items to the gas P3 gate and the 12.4 R6 replan). No unresolved defect of unknown cause; no capability found missing late beyond those recorded as prerequisites R0–R5.

## E16 — Review pass 5 text repairs (planning owner, 30 November 2026)

Handled coordinator message (30 November 2026): three repairs after the pass-5 final diff scope check; E15 is the coordinator's. Each write Anvil-validated first (`allow`).
- P5-FO1 · gas contract Always · the chamber-fed qualifier now covers only the funding sentence; a separate line states that every jet applies exactly one reaction and that O-1's answer is one carrier-reaction rule for every airflow source and nozzle, never selected by chamber feed, attached source or receiver count.
- P5-VG1 · 12.4 `deferred:` (P4-VG1-link), 12.4 Tolerances and CAT-010:97 · "piston work" is gauge work ∫(P − P_amb)·dV, settled at gas P3. Non-blocking: the B4 band is (3.1, 3.9] N in CAT-010:88 and the contract; the 3.6 N test row says "set down at rest"; the D4-conditional entry now covers B1, B3 and B7 receiver work with B5 and B13, settled at the R6 replan, never as a runtime-conditional assertion.
- P5-BH1 · CAT-010:29, :68, :72, :131 and `batch-d.md:49` · D4 tagged *pending O-3*. B13 no-strike control (CAT-010:97, contract B13 row and table): decided from game intent that "no strike" means no visible effect, so receivers are bounded by displacement (no more than 1 mm, no visible motion) and the payment read by 0.01 J (the energy that visibly lifts a Tennis ball 2 cm), which allows stop-contact jitter while the preloaded plate rests on its soft stop; a clamp of u to zero was not chosen because the committed speed under stop jitter need not be exactly zero. Nozzle outward mass stays exactly zero, as in B2: the 8 N preload holds the plate on its stop.

Line counts: CAT-010 unchanged at 180.
- P5-BH2 · CAT-010:97 B13 no-strike cell · the 0.01 J payment bound now states its gameplay reason: about the energy that visibly lifts a Tennis ball 2 cm (0.057 kg × 9.81 × 0.02 ≈ 0.011 J). Anvil `allow` before writing; CAT-010 still 180 lines.
- P5-EF1 · correction to the P5-VG1 line above and to the gas contract's P4-VG1 fix text · the piston-work definition had the wrong sign; it is gauge work ∫(P − P_amb)·(−dV), positive under compression (as gas run log E6), now in CAT-010:97, the 12.4 `deferred:` P4-VG1-link entry, the 12.4 Tolerances and the gas contract's P4-VG1 line. Anvil `allow` before writing; CAT-010 still 180 lines.

### Close note (planning, supersedes the close notes above)

Blocked on R0–R5 and the independent planning audit (gas P3, which settles O-1 to O-5 and P4-VG1 to P4-VG6). Owner: root coordinator. Retry: replan at R6 from published main.
