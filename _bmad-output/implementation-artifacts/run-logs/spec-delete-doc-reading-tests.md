# Run log: delete-doc-reading-tests

Append-only run log of [the contract](../spec-delete-doc-reading-tests.md).

## Entry 1 — baseline (9 December 2026, implementation owner)

- Checkout `.claude/worktrees/design-solver-docs`, branch `delete-doc-reading-tests`, baseline `6d8cfbd7` (origin/main), clean tree.
- Toolchain: `dotnet --version` 10.0.403, `wasm-tools` installed, `node --version` v26.12.1 (pinned toolchain under `~/.local/share/tim-toolchain`).
- Commands: the compiler-proof capture and full solution round of `docs/delivery-workflow.md#local-test-authority`, exactly, with `CSHARP_STATIC_GATE_BINLOGS` set to a fresh physical temp directory and the `deferred-filter` from E2eRunner. Raw log: `.tools/delete-doc-reading-tests-evidence/baseline-6d8cfbd7.log`.
- Results (failed/passed/skipped/total): WorkerAotGuard.Tests 0/17/0/17; BundleElements.Tests 0/329/0/329; Coverage.Tests 0/132/0/132; E2eRunner.Tests 1/373/0/374; CuriousContraptions.tests 1/7807/0/7808.
- Baseline failures, not this slice's: `E2eRunner.Tests.TypeCheckBoundaryTests.TheGeneratedWireEntryModuleMustExistBeforeSuitesRun` (`Assert.Throws` saw no `RunnerException`) and `CuriousContraptions.Tests.WorkshopWireBuildTests.RuntimeBuildRefusesIncompleteAndStaleGeneratedSourcesWithACurrentEntry` ("the build was not refused", exit code 0). Both expect a refusal of a stale or missing generated wire source on a copied tree; neither reads a document. Reported to the coordinator.

## Entry 2 — search and classification (implementation owner)

- Literal sweep of all five test projects and the Node harnesses for reads of `docs/`, `.md`, `_bmad-output/`, `TODO.md`, `AGENTS.md`, `epics.md`, `.yaml`, `.toml`, `README`, `DESIGN.md` and `CLAUDE.md`; call-path sweep for `CurrentCatalogue.Read`, `RequirementDiscovery.Discover`, `CapabilityInputs.Prepare`/`Discover`, `CurrentOwnerMembership.Read`, `CountDeclaredHeadings`, `CurrentOwnerRelations.Read`, `NamedPackageSources.Read` and the ownership oracles; E2eRunner's `ImpactRules`, `ArtifactSource`, `MeasuredWorkers` and `BrowserDeferral` classify paths only. The classification table is in the contract.
- A minimal fixture tree runs `CapabilityInputs.Prepare` with no production seam: its tasks (265, 266, 530) and catalogue keys (ball, laser) are rows of the static production tables.

## Entry 3 — implementation and final round (implementation owner)

- Changes as listed in the contract's Files changed. No production code changed.
- Scoped check after the edits: `dotnet test tools/Coverage.Tests` 0/130/0/130 (132 less the two deleted live tests).
- Final full round on the candidate (the same commands; raw log `.tools/delete-doc-reading-tests-evidence/final-round.log`): WorkerAotGuard.Tests 0/17/0/17; BundleElements.Tests 0/329/0/329; Coverage.Tests 0/130/0/130; E2eRunner.Tests 1/373/0/374; CuriousContraptions.tests 1/7777/0/7778 (7808 less the 29 `ArchitectureDocsConsistencyTests` and `EveryPinnedViolationsOwnerIsOpenAndTheListIsEmptyOnce9A19IsDone`). The two failures are exactly the baseline's two; no new failure; `Skipped: 0` in every project.
- New-package registration filter with the final round's compiler logs (raw log `registration-filter.log`): WorkerAotGuard.Tests 0/17/0/17; Coverage.Tests 0/82/0/82; BundleElements.Tests 0/203/0/203; E2eRunner.Tests 0/97/0/97; CuriousContraptions.tests 0/517/0/517.
- The two failures' error messages are identical in both rounds (the `Error Message` blocks of the two logs, durations aside, diff empty).
- Written after the final round began: this run log, the contract and the `sprint-status.yaml` status line. No remaining test reads them: `rg` for `sprint-status`, `implementation-artifacts` and `run-logs` over the `.cs` and `.ts` files of the five test projects finds nothing (the only reader was the deleted `EveryPinnedViolationsOwnerIsOpenAndTheListIsEmptyOnce9A19IsDone`). No test input changed after the round, so the candidate needs no second round.
- `git diff --cached --check` clean; the changed documents' relative links and anchors (`#documentation-slices`, `#new-package-registration-check`, `#local-test-authority`) resolve.
- Committed as `33b886c9` through the hook (no push).

## Entry 4 — repairs after review (9 December 2026, implementation owner)

- Coordinator instruction, repair policy: the two baseline failures are a pre-existing time-dependent test defect from `1b9dffe1`. Each test set its "stale" generated leaf to its own time minus one day, which is stale only while the checkout's inputs are under a day old (here 8 days). Made deterministic: `TypeCheckBoundaryTests.CheckLeaves` and `WorkshopWireBuildTests.RuntimeBuildRefusesIncompleteAndStaleGeneratedSourcesWithACurrentEntry` now set the leaf to the copied schema's time minus one minute. No repository input timestamp is touched. Scoped run of the two tests: 1/1 passed in each project.
- Review of `33b886c9` failed; coordinator rulings D1–D6 applied: D1 the Baseball tail's behaviour recorded as retiring documentation content; D2 the stand-in scenes gain a well-formed `ext_resource` (positive artwork case), and the new live check `CurrentCapabilityInputsTests.EveryElementPackageSceneIsNativeArtwork` runs `ReadResourceClosure` over every real element package (no existing test did); D3 fixture `docs/component-research.md` (sources 7 → 8, research ids asserted); D4 the `WorkshopPhysicsLawTests` exemption machinery and `TheKnownViolationListRemainsEmpty` deleted, the scan renamed `TheShippedSolverNamesNoElement`; D5 `deferred-work.md` census entry, `spec-s7-coverage-named-identity-admission.md` and `spec-early-level-proof-batch-1.md` repointed; D6 `DeclaredHeadingCount` and the root oracle's comparison deleted, the bump duty removed from `campaign-coverage.md` and `deferred-work.md`.
- Rootless `dotnet run --project tools/Ownership -- --oracles`: exit 0, `CurrentOwners.Positive` true, 15 rejections. The rooted run stops in the unchanged `CheckCurrentPolicy` part, which needs Release build outputs (CS0006); not run further, as the local rules forbid the Release build.
- One full round on the repaired candidate (same commands; raw log `.tools/delete-doc-reading-tests-evidence/repair-round-2.log`; an earlier round started before the review findings was stopped unfinished): WorkerAotGuard.Tests 0/17/0/17; Coverage.Tests 0/131/0/131 (130 plus the new live scene check); BundleElements.Tests 0/329/0/329; E2eRunner.Tests 0/374/0/374; CuriousContraptions.tests 0/7777/0/7777 (7778 less `TheKnownViolationListRemainsEmpty`). Zero failures, `Skipped: 0` in every project.
- Registration filter with that round's compiler logs (`registration-filter-2.log`): 0/17/0/17, 0/83/0/83, 0/203/0/203, 0/97/0/97, 0/517/0/517.
- Written after that round began: this entry only. No test reads it.
