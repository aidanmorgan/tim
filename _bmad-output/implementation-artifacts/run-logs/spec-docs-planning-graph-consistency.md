# Run log: docs-planning-graph-consistency

Append-only run log of [the contract](../spec-docs-planning-graph-consistency.md).

## E1 — entry and session environment (19 December 2026, implementation owner)

- Worktree `.claude/worktrees/lane-basketball-seam-flush`, branch `docs-planning-graph-consistency`, at `1571fbb9` (origin/main); clean at entry.
- Toolchain (pinned, `~/.local/share/tim-toolchain`): node v26.12.1; dotnet 10.0.403; `dotnet restore` exit 0 (`.tools/dpgc/env-and-bmadcheck.log`).
- Render: the `bmad-build-auto` workflow rendered at `_bmad/render/bmad-build-auto/lane-basketball-seam-flush-b2613b5d4320/82d81e6c55a423c102f1/workflow.md`. Its review step is the coordinator's (dispatch).
- `dotnet run --file tools/anvil/VerifyPolicy.cs -- --bmad-check --project-root <root> --route Auto`: exit 0, structural findings 0; semantic conditions blind-hunter, edge-case-hunter and intent-alignment are noted for the engine-tier review.
- Source: `deferred-work.md#docs-planning-graph-consistency`, 44 items (its status line counted 43 before item 44 was appended).
- Documentation slice: no test round (owner, 7 December). Checks: links and anchors, preservation, dependencies, consistency, `git diff --check`, and the maintainability gate.
- Anvil: every write was validated on its exact text before it was made, with `workspaceRoot` set.

## E2 — link baseline

- Checker: `.tools/dpgc/mdlinks.py` (read-only). It resolves relative Markdown links and GitHub-slug or `<a id>` anchors, and flags links from design docs, stories, element specs and the roadmap into run logs.
- Baseline at `1571fbb9` (`.tools/dpgc/links-baseline.txt`): 1,275 files, 85 broken (84 missing files, 1 missing anchor), all pre-existing and none in a line this slice owns.

## E3 — implementation

- All 44 items worked; dispositions and committed lines are in the contract's [item dispositions](../spec-docs-planning-graph-consistency.md#item-dispositions). Item 28 is not applied (contract D7).
- Verified facts used: the CP-03 to CP-05 commits are ancestors of origin/main (`git merge-base --is-ancestor`); every own anchor's next sequence task in `requirements.md` (element-071 → 624, 072 → 625, 073 → 626, 074 → 627, 076 → 629, 077 → 630, 091 → 644, 092 → 645, 093 → 646, 094 → 647, 095 → 648, 242 → 800); `ContactRowAssembly.cs:147` takes the larger rolling coefficient; `.githooks/pre-commit:39` builds the PlaytestDiagnostics gate; `DriveLedgerGrantTests` and `BalloonTests` hold the debit contracts cited.
- Inbound links to the renamed Multi-Domain §2 heading: one (`deferred-work.md:831`), repointed. The renamed engine.md purges heading had none.
- Parser-sensitive headings: the engine.md LEGACY-0 heading keeps its first token; the P0 table keeps four columns.

## E4 — checks on the candidate tree

- Link checker on the staged candidate: 1,277 files (the baseline's plus the contract and this log), 85 broken, the same set as the baseline. One transient addition (the deferred-work link to the contract's anchor) cleared once the contract was written.
- Identifier preservation (IDs on removed lines that no added line in the same file restores): `todo-199`, `todo-217` and `todo-197` in EL-072 to EL-074, EL-077, EL-091 and EL-242, replaced by each identity's own `element-NNN` anchor (item 31); `EL-199` in EL-196 (item 12 recites CAT-042); `CAT-049`/`CAT-050` in EL-190 (item 43 restates the cell); `P0-034` in two PARALLEL-ISLANDS trigger notes (item 5, D1). P0-034 itself remains placed at both gates (item 4). No acceptance criterion was removed.
- `git diff --check`: no output, exit 0.
- Grep, docs/design: no `MNA`, `Nodal`, `conductance}\cdot\max`, `**16**` or `**128**`.
- Grep, EL-071, EL-076, EL-092 to EL-095: no `S7`.
- Completion ledger recount of the state cells: 82 open, 194 done, 6 false positive, 282 rows, matching its Counts table.
- Maintainability gate, `dotnet run --file tools/anvil/VerifyPolicy.cs -- --maintainability --project-root <root>` (`.tools/dpgc/maintainability.log`): exit 0; `Coupling dependencies: contract=4673, model=4, intrusive=0; violations=0`; metric canary PASS; coupling canary PASS; gate PASS, violations 0.

## E5 — close note

Implementation is complete in one candidate commit through the normal pre-commit hook. The workflow's review step is the coordinator's. Return to the coordinator:
- item 28 is not applied and is an open decision: deleting the merge clause would contradict the owner's 24 November parallel-lanes decision and AGENTS.md's "merges main at most once" (contract D7);
- decision D1 keeps the programme order, and the owner may still move the PARALLEL-ISLANDS trigger;
- decision D3 chose ENGINE-WIRE-ABI for item 42, a choice the entry gave to the coordinator.
- the remaining scope-index cards that still wait for S7 are delegated to their own slices by EL-223's own-anchor rule (contract Design Notes).

## E6 — pre-handback corrections (same candidate, amended)

- Line sweep: every file:line in the contract's dispositions table was printed from `git show HEAD:<path>` (`.tools/dpgc/lineref-sweep.txt`), and three wrong cells were corrected: `architecture-and-isolation.md:119`, `new-identities.md:41`, and EL-242's Acceptance at `:153` with its five peers. Item 14's cells were reordered.
- Item 39: §5 no longer makes the range and power floors declared data, because ENGINE-OPTICAL's *Limits* declares only the segment and interaction limits. The floors stay at optical conventions item 10.
- Item 41: checked against ENGINE-GAS-NETWORK's *Valves and paths* (`epics.md:4966`): one throat law, choked or subsonic by the pressure ratio, at the mixture's mass-weighted R and Cv, with no discharge coefficient. §4 already defines R and Cv that way.
- Item 36: the Constraints claim (79 then 82 against 80 N × 1/480 s, past the limit in the second awake substep) matches ENGINE-FRACTURE's sleep case (`epics.md:5522`).
- ENGINE-LARGE-ISLAND: the fixture is tracked (`CuriousContraptions.tests/Fixtures/row-views/r2-tick414-step3-certificate.view`), and `9a8ffa2a` is an ancestor of origin/main. The fixture acceptance now states the gameplay outcome, no energy added beyond the envelope, rather than the certified face itself.

## E7 — review round 1 repairs (19 December 2026, implementation owner; same candidate, amended)

- Input: the coordinator's triage of the blind and informed reviews of `eda9a7b5` (both Fail). Its decisions and every finding's action are in the contract's Review Triage Log and Spec Change Log (R1-1 to R1-6).
- Checked while repairing:
  - ENGINE-ROW-KERNEL's R2 settle and guard definitions (60 ticks below 0.05 m/s, a 1,440-tick guard, a 10-minute no-progress watchdog) are in its run log's entry E24 (the R2 by-phase paragraph), not E25; the story cites E24.
  - The commit after `91264972` on its ancestry path to origin/main is `0959e883`, "Record the owner's confirmation of the engine start order…", not an approval fix, so CP-03 names only the four verified commits.
  - `ContactRowAssembly.AssemblePatches` contains the rolling-coefficient maximum.
  - The throat law in GAS-NETWORK's *Valves and paths* carries the mass-weighted mixture and the clamp; §4 already defined R and Cv as mass-weighted.
  - The `engine-supply-demand` entry of deferred-work holds the ROW-KERNEL debit resolution and leaves the rest of EL-196's demand law with ENGINE-SUPPLY-DEMAND.
- Seen and not changed (outside this round's findings): EL-068:114, EL-199:19 and :70, `readiness/batch-c.md:79` and two readiness audits still cite `deferred-work.md:209`, and EL-068 and EL-199 still call the drive debit missing, which ROW-KERNEL delivered. These are returned to the coordinator.
- Checks: the link checker finds 1,277 files with 85 broken links, the same set as the baseline; `git diff --check` is clean; every file:line cell of the contract's dispositions and triage tables was printed from the tree (`.tools/dpgc/lineref-sweep-r1.txt`) and lands on its edit; the completion-ledger recount is 83 open, 193 done, 6 false positive, 282 rows. No test round (documentation slice).

## E8 — R1-7, stale drive-debit citations (19 December 2026, implementation owner; same candidate, amended)

- Input: the coordinator's instruction to repair the defects returned in E7 under the review repair policy (contract Spec Change Log R1-7).
- Checked: `deferred-work.md:232` holds the `engine-supply-demand` anchor and its status records the ROW-KERNEL resolution; `SourcePayment` is defined at `WorkshopPhysicsEngine.EnergyAccounting.cs:49`; `DriveLedgerGrantTests.cs:185` debits a 1,000 J finite source by the drive's committed work; `FanIntegrationTests.cs:612` is now the unconnected case's zero-work check, not a source-debit assertion, so EL-199's file list drops it.
- Changed: the eleven cells listed in the contract's R1-7 triage row. No line was added or removed in those files, so no earlier file:line cell moved.
- Checks: no `deferred-work.md:209` citation remains under `docs/`; the link checker finds 1,277 files with 85 broken links, the same set as the baseline (no new broken link or anchor); `git diff --cached --check` is clean; each R1-7 file:line cell was printed from the tree and lands on its edit. No test round (documentation slice).

## E9 — review round 2 repairs: N1, N2, R1-8 and blind 3 (19 December 2026, implementation owner; same candidate, amended)

- Input: the coordinator's triage of the informed and blind rechecks of `84803935` (contract Review Triage Log, round 2; Spec Change Log R1-8).
- Checked: ENGINE-ASSEMBLY-JOINTS' *Depends on* (`epics.md:5613`) names ENGINE-FRACTURE, and FRACTURE's own *Depends on* does not name ASSEMBLY-JOINTS; `completion-ledger.md:7` records the audits as verbatim copies. A sweep of every current line naming both stories with ASSEMBLY-JOINTS first found orders only in the cells repaired; the rest are ownership lists, verdicts or the design-section heading, and the audits are historical copies.
- Changed: N1's fifteen cells, N2's one, R1-8's five (`vertical-delivery.md:25` carries both N1 and R1-8), and the two audit cells restored to their `1571fbb9` text (`git diff 1571fbb9 -- docs/planning/elements/readiness/audits` is empty). No line was added or removed in those files.
- Checks: the link checker finds 1,277 files with 85 broken links, the same set as the baseline; `git diff --cached --check` is clean; each round-2 file:line cell was printed from the tree and lands on its edit. No test round (documentation slice).

## E10 — merge and the round-3 C22 repair (19 December 2026, implementation owner; new commit on top of the merge)

- Merge: origin/main `429d76d5` (engine-drive-source-settlement) merged once into `8037e4a6` as `7792cfde`, through the hook (151 passed, 0 skipped). No conflicts; Multi-Domain §1 lines 20–29 are main's text, this slice's §2, §4 and §5 edits are kept, and sprint-status.yaml and deferred-work.md keep both sides. The first merge commit skipped the hook, since the repository has only a `pre-commit` hook and a clean `git merge` commits without it; it was reset (never pushed) and redone with `--no-commit` and `git commit`.
- Input: the coordinator's final pass on `7792cfde`: one Low blocker, the C22 wording (contract Review Triage Log, round 3).
- Changed: `EL-186-temporary-bridge.md:77` and `engine-stories-index.md:115` take the coordinator's wording; EL-186's Counts line (`:80`) made the same claim and changed with it. `readiness/audits/cross-batch.md:225` quotes the old wording as a historical copy and is unchanged.
- Checks: see the coordinator report for the new SHA's link check against the 85-pair baseline, `git diff --check 429d76d5..HEAD` and ls-remote. No test round (documentation slice).

## E11 — publication (19 December 2026, implementation owner)

- SnapshotApproval Pass on `b618463d06c87fce82b9abdaff383f7f956a7ec6` (coordinator).
- ls-remote `refs/heads/main` before the push: `429d76d5fc843cc8f364c53cb9914bff7e3bf985`. Pushed `b618463d…:refs/heads/main` as a fast-forward by SHA (`429d76d5..b618463d`). ls-remote after: `b618463d06c87fce82b9abdaff383f7f956a7ec6`.
- Checks on `b618463d`: links 85 broken, the same 85 pairs as the baseline (1,279 files); `git diff --check 429d76d5..HEAD` clean; only `.md` and `.yaml` files in the slice diff; the hook passed on every commit (151 passed, 0 skipped). No test round (documentation slice). CI, Pages and deployment unverified (owner instruction, 29 October 2026).
- This records-only receipt commit sets the contract to done, sprint-status to done, closes the deferred-work entry (item 28 still points at `#parallel-work-rule-owner-question`) and sets TODO's Next; its own push is checked the same way and reported to the coordinator.
