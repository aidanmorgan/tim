---
title: 'docs-planning-graph-consistency: the planning graph agrees with docs/design and with itself'
type: 'chore'
created: '2026-12-19'
status: 'done'
tier: 'engine'
baseline_revision: '1571fbb922e3947fdea786f464164144e7437c93'
review_loop_iteration: 0
followup_review_recommended: false
context: ['{project-root}/_bmad-output/implementation-artifacts/deferred-work.md', '{project-root}/docs/design/README.md']
warnings: ['documentation-slice-no-test-round']
deferred: []
---

<intent-contract>

## Intent

**Problem:** The [deferred-work entry](deferred-work.md#docs-planning-graph-consistency) lists 44 places where the planning graph disagrees with docs/design or with itself. Examples are admission routes that wait for S7, which no longer admits those identities; stale counts and ledger states; owners that are missing or doubled; per-slice Chrome wording; and design text that names MNA, a linear gas law and fixed optical capacities.

**Approach:** Correct each item at its source in one documentation candidate, following docs/design and the owner's standing decisions. Open choices are decided under the owner's 19 December 2026 delegation and recorded below. Item 28 is not applied, for the reason recorded in the Spec Change Log.

## Boundaries & Constraints

**Always:**
- docs/design on main is the authority; edits to it are limited to items 36 and 39 to 41, which name it.
- Every requirement ID and acceptance criterion is preserved.
- Renames are forward-only: inbound links are repointed, with no alias anchors.
- The parsers in `tools/Ownership` and `tools/Coverage` still read every invest heading and the P0 table. The LEGACY-0 heading keeps its first token.
- No link runs from design docs, stories, element specs or the roadmap into run logs.

**Never:**
- No source code, test or fixture changes.
- No test round: documentation slices run none (owner, 7 December).
- No edits to the lanes' own lines:
  - `engine-drive-source-settlement` (Multi-Domain §1, its TODO, sprint-status and deferred-work lines);
  - `test-quality-cleanup` D (testing guidance, role cards, `_bmad/custom/*`).
- Nothing claims this candidate's own review or approval.

</intent-contract>

## Code Map

Documentation only:
- `docs/design/` (multi-domain, README, scene-graph, physics-core, architecture, element-packages, constraints);
- `docs/delivery-workflow.md`;
- `docs/planning/` (invest docs, requirements, element specs, readiness ledgers);
- `_bmad-output/planning-artifacts/epics.md`;
- the S7 contract;
- the sprint-status and deferred-work lines owned by this slice.

### Capability probe

Documentation only. No runtime capability is claimed or needed.

Facts the corrections rest on, verified at the baseline:
- `e228254a`, `daba83d0`, `4cea6a85` and `91264972` are ancestors of origin/main (CP-03 to CP-05).
- `ContactRowAssembly.cs:147` takes the larger rolling resistance. Item 36 cited `WorkshopConstraintSolver.cs:231`, but the rule has since moved.
- `DriveLedgerGrantTests` (`:185`) debits a source's capacity by drive work (EL-196, EL-241).
- `BalloonTests` (comment at `:256`) debits on the substep after the rupture (item 25).
- `.githooks/pre-commit:39` builds the PlaytestDiagnostics Debug gate (item 36).
- The next sequence task for each own anchor, element-071 to element-242, is in `requirements.md` (item 31).

### Review tier

Engine tier: docs/design and the delivery workflow change. The Element-Free Engine and Forward-Only layers apply. Two changes are design statements and do not describe engine code:
- the throat law (item 41) is ENGINE-GAS-NETWORK's one throat law;
- the per-emitter optical limits (item 39) are bundle data.

## Tasks & Acceptance

<a id="item-dispositions"></a>
### Item dispositions

Line references are from the committed tree. "Done" means the fix the entry names was applied, or the variant recorded in the Spec Change Log.

| # | Item | Disposition | Where |
|---|---|---|---|
| 1 | Admission routes for EL-071, EL-076, EL-092 to EL-095 | Done: own-slice rule stated once with an anchor; six cards take EL-091's Status, Prerequisites, section-7 and Acceptance wording; no S7 wait remains in them | `EL-223-passive-impact-scoop.md:136`; `delivery-batches.md:92`; `EL-071…:154`; `EL-076…:202`; `EL-092…:189`; `EL-093…:180`; `EL-094…:176`; `EL-095…:192` |
| 2 | Own-anchor reader change has two owners | Done: one owner, the first element slice ([own-anchor reader case](../../docs/planning/elements/EL-223-passive-impact-scoop.md#own-anchor-reader-case)); S7 Outcome and Decision 1 build on it | `EL-223…:136`; `delivery-batches.md:370`; `spec-s7-coverage-named-identity-admission.md:119` |
| 3 | Fracture-fragment admission | Done: ENGINE-FRACTURE named, S7's Excluded list linked, S7 keeps the companion fish only | `EL-088…:102`, `:153`; `EL-084…:91`, `:137` |
| 4 | P0-032 to P0-035 placement | Done: one placement per ID in all four statements | `engine.md:35`; `general-physics-capability-audit.md:13`; `requirements.md:60`; `vertical-delivery.md:252` |
| 5 | PARALLEL-ISLANDS trigger | Done: trigger read at ENGINE-LARGE-ISLAND's close (R1-1, superseding D1); PARALLEL-ISLANDS depends on it | `epics.md:4935` (trigger and anchor), `:5700`, `:5702`; `engine-stories-index.md:56`; `vertical-delivery.md:25`; `sprint-status.yaml:652` |
| 6 | Per-slice Chrome wording | Done: native proof required now, Chrome at the browser phase | `engine.md:5`, `:16`; `gpu-physics.md:5`; `physics-puzzle-gap-audit.md:129`; `scope-corrections.md:135` |
| 7 | CP-03 to CP-05 open | Done: CP-03 and CP-04 done with ancestry of the four commits; CP-05 stays open while XB-08 is open; counts 83 open, 193 done, 6 false positive, 282 | `completion-ledger.md:24`, `:28`, `:331` to `:333` |
| 8 | Counts paragraph and DC-13 | Done: recount restated (16 done, 72 open) with the 19 December totals | `completion-ledger.md:30` |
| 9 | Face-marks repair without a key | Done: sprint key `face-marks-bindings-repair` (backlog); PD-37 records the planning row only | `sprint-status.yaml:590`; `delivery-batches.md:249`; `vertical-delivery.md:10`, `:23`; `completion-ledger.md:282` |
| 10 | EL-215 A8 bounds | Done: 10 s stall guard, no rebound at the default stiffness (A1's bound), at most 0.05 m only at `stiffness` 120, arrival at most 4.43 m/s, failure named; perch input fixes the mouth height | `EL-215-damped-cushion.md:158`, `:175` |
| 11 | CAT-059 P5/P6 zero tolerance | Done: not more than 5 mm above, with EL-196 B7's basis | `CAT-059-solar_panel.md:83`, `:85` |
| 12 | EL-196 wording | Done: B7 links Physics Core §7; maximum speed cites CAT-042 and the drive ledger; debit present (ROW-KERNEL); row 6 and verdict corrected | `EL-196-battery.md:29`, `:31`, `:44`, `:79`, `:107` |
| 13 | CAT-058 run-log rest height | Done: run-log clause deleted; BalloonTests bound kept | `CAT-058-rope_anchor.md:34` |
| 14 | Lost refusal checks | Done: half-depth 1/512 m and width 1/256 m refusals in PROFILE-COLLIDER; solid strand 1/512 m in CONNECTION-MATERIALS | `epics.md:5351` (PROFILE-COLLIDER), `:5385` (CONNECTION-MATERIALS) |
| 15 | EL-223 147° | Done: about 146.2° either way (147° at whole degrees) | `EL-223…:132` |
| 16 | EL-200 120 W | Done: restated under the drive request (400.002 W) | `EL-200-drive-belt.md:138` |
| 17 | new-identities EL-241 capabilities | Done: ROW-KERNEL (drive debit), SUPPLY-DEMAND (shared source), ISLANDS-SLEEP; counts 7/2/0/2 | `new-identities.md:41` |
| 18 | Rows 1a and 10, Unblocks | Done: row 10 depends on 1a; row 1a and ROW-KERNEL *Unblocks* name STATE-DELTAS and LARGE-ISLAND; row 1a Done (published `9a8ffa2a`) | `engine-stories-index.md:14`, `:26`; `epics.md:4693` |
| 19 | invest-index 62 levels | Done: links current consumers for the count; mode records 70 + 34 | `invest-index.md:18` |
| 20 | LEGACY-0 gate lines | Done: split links added; delivered-purges heading renamed (LEGACY-0 token kept) | `engine.md:31`, `:275`; `gpu-physics.md:62`, `:67`; `scope-corrections.md:100`, `:135`; `physics-puzzle-gap-audit.md:129` |
| 21 | Roadmap lead and Promotion | Done: lead limited to rows marked delivered or superseded; Promotion says the current programme's order is the programme | `vertical-delivery.md:164`, `:252` |
| 22 | "thirteen" engine stories | Done: count dropped, range named (decision D5) | `delivery-batches.md:251` |
| 23 | P0-003 retained manifest | Done: names the file and says it is in git history only | `docs/work-orders/P0-003/contract.md:3` |
| 24 | epics :107 stale entry | Done: says the entry records it resolved | `epics.md:107` |
| 25 | SIGNAL-NODES planning inputs | Done: B8/OO1 on the substep after the rupture citing BalloonTests; BH-3, VG-2 and PP3 corrected | `epics.md:5246` to `:5252` |
| 26 | JOINT-KINDS NoResponse | Done: asserts the row via the kernel diagnostics; failure about 20 mm/s and 43 µm | `epics.md:5174` |
| 27 | Attachment-limit case owner | Done: FRACTURE proves its law on the test-only fixture; ASSEMBLY-JOINTS owns a player-made limited-mount case and depends on FRACTURE (R1-4) | `epics.md:5509`, `:5517`, `:5604`, `:5609`, `:5613`; `engine-stories-index.md:45`, `:49`, `:170` |
| 28 | Merge clause in loop protocol and role cards | Not applied: its files belong to the in-flight `test-quality-cleanup` D lane; the rule question is an owner question (R1-6) | `deferred-work.md:790`, `#parallel-work-rule-owner-question` |
| 29 | Stage table CAT exemption | Done: existing CAT migrations run inside the engine programme's stories | `delivery-workflow.md:286`, `:288`, `:289` |
| 30 | EL-241 debit row two owners | Done: debit row (present) and sharing row (missing, SUPPLY-DEMAND); counts 7/2/0/2 | `EL-241-ball-hopper.md:71`, `:75`, `:79` |
| 31 | EL-242 and peers' planned Acceptance | Done: `element-NNN` own anchors with the verified sequence task in EL-071 to EL-077, EL-091 to EL-095 and EL-242 | `EL-072…:155`; `EL-073…:156`; `EL-074…:158`; `EL-077…:157`; `EL-091…:158`; `EL-242…:153`; and the item-1 lines |
| 32 | Observer-to-outlet wording | Done: EL-090:42's wording in all three | `CAT-003-balloon.md:39`; `EL-101-thumb-tack.md:70`; `EL-090-steerable-blimp.md:128` |
| 33 | Unrecorded 8 December ruling | Done: cites the ROW-KERNEL drive ledger and SUPPLY-DEMAND ownership anchors | `CAT-042-motor.md:204`, `:235`; `CAT-051-powered_gate.md:172`; `epics.md:4605`, `:4721` |
| 34 | EL-223 §5 files and banner | Done: Specs row named; banner exempts the coverage binding | `EL-223…:71`, `:90` |
| 35 | epics wording | Done: item 3 general; `PhysicsDeclarationValues.ColliderShapeKind`; pair-order sentence | `epics.md:81`, `:4649`, `:4486` |
| 36 | Citations | Done: Δt written h; Constraints example restated; D records cite the hook and local test authority; Physics Core cites today's rule | `multi-domain-simulation.md:58`; `constraints-drives-and-transmissions.md:92`; `delivery-workflow.md:304`; `physics-core-and-soa.md:241` |
| 37 | S7 contract A5 citation | Done: "(A7, main's anchor refusals)" | `spec-s7-coverage-named-identity-admission.md:134` |
| 38 | epics order and Early level proofs | Done: order linked to the LEGACY-0 gate, campaign slices and browser phase; proofs bounded before the LEGACY-0 gate | `epics.md:84`, `:5712` |
| 39 | Fixed optical limits | Done: per-emitter declared segment and interaction limits; the range and power floors are the engine's numerical path-termination floors in §5; optical conventions item 10 cites §5 and gives the catalogue emitters' own values; the story's *Limits* aligned (R1-2, superseding D6) | `multi-domain-simulation.md:74`; `EL-176-red-laser-emitter.md:181`; `epics.md:5432` |
| 40 | MNA as canonical | Done: removed from docs/design; heading renamed and its one inbound link repointed | `multi-domain-simulation.md:7`, `:34`, `:36`; `README.md:27`, `:64`; `scene-graph-and-compilation.md:49`; `architecture-and-isolation.md:119`; `physics-core-and-soa.md:101`, `:265`; `element-packages-and-bundles.md:97`, `:114`; `deferred-work.md:831` |
| 41 | Linear gas path law | Done: the one compressible throat law, choked and subsonic, with the path clamp stated once; GAS-NETWORK deletes `IsobaricGas.Discharge` and cites the clamp; CAT-003 and EL-208 deflate by the throat law (R1-3) | `multi-domain-simulation.md:61`; `epics.md:4966`, `:4993`; `CAT-003-balloon.md:37`, `:81`, `:124`; `EL-208-balloon.md:150` |
| 42 | Offset centre-of-mass defect | Done: owned by ENGINE-WIRE-ABI with a named case; CAT-023c and EL-193 repointed (decision D3) | `epics.md:4824`, `:258`; `EL-193-domino.md:57` |
| 43 | Story 15.0 scope | Done: native stage covers CAT-015, CAT-048, CAT-054 and EL-190 with CAT-049 and CAT-050; four specs cite it | `epics.md:5717`; `CAT-015-bumper.md:76`; `CAT-048-pipe.md:84`; `CAT-054-ramp.md:43`; `EL-190-ramp.md:51` |
| 44 | Large-island story | Done: ENGINE-LARGE-ISLAND story, order 10b (decision D2), repaired in round 1 (island 12, E24's definitions, Island Energy tolerance, its diagnostics counters, a wall-clock guard, no P0-034 obligation) | `epics.md:4919`, `:4924`, `:4926`, `:4929`, `:4930`, `:4935`; `engine-stories-index.md:28`; `sprint-status.yaml:613`; `owner-decisions-2026-11-22.md:119`; `vertical-delivery.md:10` |

**Acceptance Criteria:**
- Given the 44 items, when the candidate is read, then each item is either fixed at the lines above or recorded as not applied with its reason.
- Given the link checker at the baseline (85 broken, all pre-existing), when it runs on the candidate, then no new broken link or anchor appears.
- Given `git diff --check`, when it runs, then it reports nothing.
- Given the requirement IDs and acceptance criteria in the changed files, when compared with the baseline, then none is lost.
- Given the six repaired cards, when searched, then none waits for S7.
- Given docs/design, when searched, then none of these remain: MNA, the linear `conductance·max` law, or the fixed optical capacities.

## Spec Change Log

Entries D1 to D7 were decided on 19 Dec 2026 by the implementer under owner delegation; the round-1 entries R1-1 to R1-6 below are coordinator decisions and supersede D1, D6 and D7 where they say so.

- **D1 (item 5), superseded by R1-1.** The PARALLEL-ISLANDS trigger is SOA-SIMD's own recorded R1/R2 after-figure, measured on the development device's normal Debug build against REQ-04.
  - If it misses, PARALLEL-ISLANDS becomes the first slice of capability row 3.
  - If it meets, PARALLEL-ISLANDS does not run, and LEGACY-0 does not reopen it.
  - This does not change the programme order. Parallel islands help scenes with many islands; the single large island is ENGINE-LARGE-ISLAND's. The owner may still move the trigger.
- **D2 (item 44).** ENGINE-LARGE-ISLAND is order 10b, the last engine story of step 2, after SOA-SIMD and before the post-programme repairs.
  - It depends on ROW-KERNEL, ISLANDS-SLEEP and SOA-SIMD.
  - It keeps the exact kernel and changes how its factor is updated, as 24af requires ("no change of method").
  - Its facts are stated in the story and do not link to the run log.
- **D3 (item 42), ratified by the coordinator (R1-5).** The offset centre-of-mass correction and its case belong to ENGINE-WIRE-ABI, because the pose wire is that story's. CAT-023c waits for it.
- **D4 (item 20).** The heading keeps `LEGACY-0` as its first token, because the Ownership parser reads it as the owner ID.
- **D5 (item 22).** The count is dropped and the range is named, so the list cannot go stale again.
- **D6 (item 39), superseded by R1-2.** The segment and interaction limits are bundle data, as ENGINE-OPTICAL's *Limits* states. The catalogue values, and the range and power floors that end a segment, stay in the element specs under optical conventions item 10, which ENGINE-OPTICAL confirms or resets once. §5 does not make the floors declared data, because the story does not.
- **D7 (item 28), not applied; rationale corrected by R1-6.**
  - The fix would delete the clause "the later publisher merges main once and repeats the full local round on the merged candidate before approval" from the Early level proof rule.
  - The rationale first recorded here leaned on owner decision 24m's parallel lanes; 24m was retired by 24z (8 December 2026), so it does not hold. R1-6 gives the reason that stands.
- **Confirmed defects fixed beyond the literal items:**
  - EL-196 row 6 and its verdict, which are narrower now the debit is present;
  - engine-stories-index row 1a's status;
  - scope-corrections `:135`'s Chrome wording;
  - EL-076 `:165`'s stale S7 Files clause;
  - `vertical-delivery.md:252`'s P0 placement;
  - EL-223 `:136`, which tells the remaining scope-index identities' slices to repair their own S7 waits.
- **R1-1 (item 5, finding F3).** Coordinator decision 19 Dec 2026 under owner delegation: the PARALLEL-ISLANDS trigger is read at ENGINE-LARGE-ISLAND's close, not at SOA-SIMD's. A single island's cost is LARGE-ISLAND's, and parallel islands cannot reduce it. The anchor moved with the trigger; PARALLEL-ISLANDS depends on LARGE-ISLAND.
- **R1-2 (item 39, finding F2).** Coordinator decision 19 Dec 2026 under owner delegation: §5 states the range floor (1e-4 m) and power floor (0.001 W) as the engine's numerical path-termination floors, owned by no element; interaction and segment limits stay declared per emitter; optical conventions item 10 cites §5 and keeps the catalogue emitters' own 16 and 128 (requirements current-cat-041 and current-cat-008), not as engine constants; ENGINE-OPTICAL *Limits* states the floors.
- **R1-3 (item 41, findings F1 and F10).** Coordinator decision 19 Dec 2026 under owner delegation: GAS-NETWORK *Deletes* names the linear conductance outlet `IsobaricGas.Discharge`; CAT-003 and EL-208 deflate by the throat law, the conductance value becoming a declared throat area at re-qualification; §4 states the per-step path clamp once (never past pressure equality, never below ambient through a path to ambient), and GAS-NETWORK cites it.
- **R1-4 (item 27, finding F4).** Coordinator decision 19 Dec 2026 under owner delegation: ENGINE-FRACTURE keeps its prototype-gate fixture proof; ENGINE-ASSEMBLY-JOINTS has its own integration case on a real player-made rigid mount with a declared load limit (breaks above, holds below, a no-limit control) and depends on FRACTURE for the break law; neither story points at the other's fixture. FRACTURE no longer depends on ASSEMBLY-JOINTS.
- **R1-5 (item 42).** Coordinator decision 19 Dec 2026 under owner delegation: D3 is ratified.
- **R1-6 (item 28, finding F11).** Coordinator decision 19 Dec 2026 under owner delegation: item 28 stays unapplied because the role cards and `_bmad/custom/*` belong to the in-flight `test-quality-cleanup` D lane. The tension between AGENTS.md :28 (parallel work only as read-only drafting) and :51 (Early level proofs in their own worktrees) is recorded as an owner question, [`parallel-work-rule-owner-question`](deferred-work.md#parallel-work-rule-owner-question); AGENTS.md is not edited.
- **R1, same-kind extension.** Adding 10b to the engine-programme dependency was asked for FRACTURE, GAS-NETWORK and LIQUID (B11); the other engine-stories-index rows that depend on "1–10" (13, 14, 16, 17, 19, 21, 23) received the same correction, because 10b is now part of the engine programme they wait for.
- **R1-7 (stale drive-debit citations).** Coordinator decision 19 Dec 2026 under owner delegation, applying the review repair policy to defects the implementation owner reported in E7: every current citation of `deferred-work.md:209` (EL-068, EL-199 and `readiness/batch-c.md`) links the [`engine-supply-demand`](deferred-work.md#engine-supply-demand) entry instead of a line number, and EL-068 and EL-199 state that ENGINE-ROW-KERNEL (published `9a8ffa2a`) delivered the drive debit, citing `SourcePayment` (`WorkshopPhysicsEngine.EnergyAccounting.cs:49`) and `DriveLedgerGrantTests.ASourcesBalanceFallsByTheDrivesCommittedWorkAndBrakingRefillsNothing` (`:185`), in place of "missing". Same-kind cells in the same two specs were corrected with them: both Status rows, EL-199's clause table, its paragraph after the capability table, and its slice file list, which no longer names `FanIntegrationTests.cs:612` as a zero-debit assertion to flip. The two readiness audits keep their original citations: they are verbatim historical copies, and an edit to them was reverted (round 2, blind 3).
- **R1-8 (parallel-islands trigger reads multi-island cost only).** Coordinator decision 19 Dec 2026 under owner delegation: the PARALLEL-ISLANDS trigger reads R1's after-figure and R2's tick time while its pile topples as several islands; it does not read R2's settled single-island phase, because parallel islands cannot reduce a single island's cost. Stated at `epics.md:4935` and mirrored at `:5700`, `engine-stories-index.md:56`, `sprint-status.yaml:652` and `vertical-delivery.md:25`.

## Review Triage Log

### Round 1, 19 December 2026 (blind and informed reviews of `eda9a7b5`, triaged by the coordinator)

Verdicts: both reviewers Fail. Every finding was accepted as high and repaired in the amended candidate; none was rejected or deferred. Coordinator decisions are R1-1 to R1-7 in the Spec Change Log.

| Finding | Route | Action | Where |
|---|---|---|---|
| F3 / blind 1 | coordinator decision R1-1 | trigger read at ENGINE-LARGE-ISLAND's close; anchor moved; PARALLEL-ISLANDS depends on LARGE-ISLAND | `epics.md:4917`, `:4935`, `:5700`, `:5702`; `engine-stories-index.md:56`; `sprint-status.yaml:652`; `vertical-delivery.md:25` |
| F2 / blind 7 | coordinator decision R1-2 | floors stated in §5 as engine numerical floors; item 10 cites §5 with per-emitter values; *Limits* aligned | `multi-domain-simulation.md:74`; `EL-176-red-laser-emitter.md:181`; `epics.md:5432` |
| F1 / blind 3 | coordinator decision R1-3 | `IsobaricGas.Discharge` in *Deletes*; Balloon deflation restated | `epics.md:4993`; `CAT-003-balloon.md:37`, `:81`, `:124`; `EL-208-balloon.md:150` |
| F10 | coordinator decision R1-3 | path clamp stated once in §4 (`#gas-path-clamp`), cited by GAS-NETWORK | `multi-domain-simulation.md:61`; `epics.md:4966` |
| F4 / blind 4 | coordinator decision R1-4 | ASSEMBLY-JOINTS' own limited-mount case and its FRACTURE dependency; FRACTURE keeps its fixture proof and drops its ASSEMBLY dependency | `epics.md:5509`, `:5517`, `:5604`, `:5609`, `:5613`; `engine-stories-index.md:45`, `:49`, `:170` |
| D3 | coordinator decision R1-5 | ratified | Spec Change Log |
| D7 / F11 | coordinator decision R1-6 | reason corrected; owner question recorded | `deferred-work.md:790`, `:837` |
| B2 | patch | ElementProof required-now proof is native; Chrome accumulated for the browser phase | `delivery-workflow.md:288` |
| B5 | patch | anchor lines | `EL-076-programmable-ball.md:206` |
| B6 | patch | Domino citations to `deferred-work.md:117`–`:118`; EL-196 links the `engine-supply-demand` entry | `EL-193-domino.md:57`; `CAT-023-domino.md:63`; `EL-196-battery.md:44` |
| B8 | patch | placement wording; browser-phase items of P0-032 to P0-035 | `engine.md:35`; `vertical-delivery.md:13` |
| B9 | patch | heading names the delivered purge slices, not the gate; `LEGACY-0` token kept | `engine.md:275` |
| B10 / I5 | patch | island 12; the settle and guard definitions cited (they are entry E24's, the R2 by-phase run, not E25's); Island Energy tolerance; the story's counters; a wall-clock guard; no P0-034 obligation | `epics.md:4924`, `:4926`, `:4929`, `:4930`, `:4935` |
| B11 | patch | 10b added | `epics.md:5526`; `engine-stories-index.md:29`, `:30`, `:45` (and the same-kind rows in the Spec Change Log) |
| B12 | patch | default: no rebound; 0.05 m only at `stiffness` 120 | `EL-215-damped-cushion.md:158` |
| B13 | patch | CP-03 names the four verified commits (the next commit on that path, `0959e883`, is not an approval fix); CP-05 open; counts 83 and 193 | `completion-ledger.md:24`, `:28`, `:30`, `:331`, `:333` |
| B14 / I6 | patch | enumeration dropped, decider named | `EL-223-passive-impact-scoop.md:136`; Design Notes |
| B15 / I9 | patch | symbol cited | `physics-core-and-soa.md:241` |
| B16 | patch | MNA clause marked historical | `epics.md:1274` |
| I7 | patch | ROW-KERNEL status Done | `epics.md:4586` |
| I8 | patch | "about 0.0003 N·m" | `EL-200-drive-belt.md:138` |
| Returned in run log E7 | coordinator decision R1-7 | `deferred-work.md:209` citations repointed to `#engine-supply-demand`; drive debit stated as delivered by ROW-KERNEL (`9a8ffa2a`) with symbol and test | `EL-068-tin-snips.md:19`, `:114`; `EL-199-electric-motor.md:19`, `:20`, `:29`, `:70`, `:72`, `:134`; `readiness/batch-c.md:79` |

### Round 2, 19 December 2026 (blind and informed rechecks of `84803935`, triaged by the coordinator)

The informed recheck closed F1 to F11. Every new finding was accepted and repaired in the amended candidate; none was rejected or deferred. The coordinator decision is R1-8 in the Spec Change Log.

| Finding | Route | Action | Where |
|---|---|---|---|
| N1 (Medium; blind recheck the same) | patch | R1-4's consumers now give the order ENGINE-FRACTURE, then ENGINE-ASSEMBLY-JOINTS; TH-03 states that a limit on a player-made connection is ASSEMBLY-JOINTS' case, which waits for FRACTURE (C9), and keeps its conclusion that the block does not need ASSEMBLY-JOINTS; swept: no other current text puts ASSEMBLY-JOINTS before FRACTURE as an order (ownership lists, verdicts and audits are not orders) | `EL-159-tension-limited-connector.md:15`, `:19`, `:122`; `EL-160-shear-limited-connector.md:15`, `:19`, `:118`; `EL-161-bending-limited-connector.md:15`, `:19`, `:129`; `EL-186-temporary-bridge.md:19`, `:145`, `:147`; `TH-03-combustible-block.md:71`, `:133`; `vertical-delivery.md:25` |
| N2 (Low; blind recheck the same) | patch | discharge follows the pressure difference by the delivered linear conductance law; ENGINE-GAS-NETWORK replaces it with the one throat law (§4) at a declared throat area | `CAT-003-balloon.md:81` |
| R1-8 (blind recheck the same) | coordinator decision R1-8 | trigger reads multi-island cost only | `epics.md:4935`, `:5700`; `engine-stories-index.md:56`; `sprint-status.yaml:652`; `vertical-delivery.md:25` |
| Blind 3 (Medium) | patch | R1-7's edits to two verbatim historical audit copies (`completion-ledger.md:7`, CP-02, FU-03) reverted to their text at `1571fbb9` | `readiness/audits/elements-batch-c.md:38`; `readiness/audits/elements-batch-j.md:180` |

### Round 3, 19 December 2026 (final pass on the merged `7792cfde`, triaged by the coordinator)

One Low blocker; everything else approved. Repaired in a new commit on top of the merge (no amend, no second merge).

| Finding | Route | Action | Where |
|---|---|---|---|
| C22 wording (Low) | patch | the attachment read is ENGINE-ASSEMBLY-JOINTS', which carries the broken state ENGINE-FRACTURE already commits, from when ASSEMBLY-JOINTS lands; EL-186's Counts line, the same claim, changed with it; the cross-batch audit's historical copy is unchanged | `EL-186-temporary-bridge.md:77`, `:80`; `engine-stories-index.md:115` |

## Design Notes

Item 41's throat law is the isentropic nozzle relation for one upstream mixture. It is choked at or below the critical pressure ratio and subsonic above it, with flow from high to low pressure only. ENGINE-GAS-NETWORK's *Valves and paths* names the one throat law, choked or subsonic by the pressure ratio, at the mixture's mass-weighted $R$ and $C_v$, with no discharge coefficient. §4 already defines $R$ and $C_v$ as those mass-weighted values, so the design and the story now give one law.

Other scope-index identities whose cards still wait on S7 for their own admission are repaired by each identity's own slice under EL-223's own-anchor rule (`:136`; coordinator decision 19 December 2026 under owner delegation). A card keeps S7 only for an admission S7 still makes: a declared companion package, the not-placeable declaration, or a non-EL identity.

## Verification

**Commands:**
- `python3 -I .tools/dpgc/mdlinks.py . --runlog-check` -- expected: no broken link or anchor beyond the baseline's 85.
- `git diff --check` -- expected: no output.
- `dotnet run --file tools/anvil/VerifyPolicy.cs -- --maintainability --project-root <root>` -- expected: exit 0, a coupling summary and two canary PASS lines.

**Manual checks:**
- Grep docs/design for `MNA`, `Nodal`, `conductance}\cdot\max`, `**16**` and `**128**`. Expected: none.
- Grep EL-071, EL-076 and EL-092 to EL-095 for `S7`. Expected: none.
- Recount the completion-ledger state cells. Expected: 83 open, 193 done, 6 false positive, 282 rows.

### Acceptance-to-check table

| Acceptance | Check |
|---|---|
| Each item fixed or recorded | Item dispositions table; the line-number sweep in the run log |
| No new broken link | Link checker before and after |
| Whitespace | `git diff --check` |
| No requirement or acceptance lost | Diff review of the changed rows: every changed acceptance row keeps its ID |
| No S7 wait in the six cards | Grep |
| docs/design free of MNA, linear law, fixed capacities | Grep |

## Auto Run Result

Implementation is complete in one candidate. The workflow's review step is the coordinator's (dispatch). Results are in the [run log](run-logs/spec-docs-planning-graph-consistency.md).

## Publication receipt — 19 December 2026

- **SnapshotApproval:** Pass on `b618463d06c87fce82b9abdaff383f7f956a7ec6`, granted by the coordinator after the final pass (review rounds 1 to 3 above). The candidate is `8037e4a6`, merged once with origin/main `429d76d5` as `7792cfde`, plus the round-3 repair `b618463d`.
- **Push:** `git push origin b618463d06c87fce82b9abdaff383f7f956a7ec6:refs/heads/main`, a fast-forward by SHA (`429d76d5..b618463d`).
- **ls-remote `refs/heads/main`:** before the push `429d76d5fc843cc8f364c53cb9914bff7e3bf985`; after it `b618463d06c87fce82b9abdaff383f7f956a7ec6`.
- **Checks on `b618463d`:** links 85 broken against the 85-pair baseline (1,279 files; no new pair, none gone); `git diff --check 429d76d5..HEAD` clean; the slice diff touches only `.md` and `.yaml` files; the pre-commit hook passed on every commit (151 passed, 0 skipped).
- **No test round:** documentation slice.
- **Remote qualification:** CI production build, Pages artifact and deployment are unverified, under the owner's instruction of 29 October 2026 not to wait for CI.
