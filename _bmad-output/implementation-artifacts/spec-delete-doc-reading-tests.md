---
title: 'Delete the documentation-content tests and move document-parser tests to fixtures'
type: 'refactor'
created: '2026-12-09'
status: 'done'
baseline_revision: '6d8cfbd78920cdff5d575dab7f440d9e170e1224'
review_loop_iteration: 0
context:
  - '{project-root}/docs/planning/elements/readiness/owner-decisions-2026-11-22.md'
  - '{project-root}/docs/delivery-workflow.md'
  - '{project-root}/docs/testing-guidance.md'
deferred: []
---

# delete-doc-reading-tests

Sprint key `delete-doc-reading-tests`, a code slice before ENGINE-ROW-KERNEL ([owner decision 24ac](../../docs/planning/elements/readiness/owner-decisions-2026-11-22.md), [documentation slices](../../docs/delivery-workflow.md#documentation-slices)). Run log: `run-logs/spec-delete-doc-reading-tests.md`.

## Goal

No committed test asserts the content of a documentation file, so a documentation-only slice, which runs no test suite, cannot leave a later code slice's full round failing on prose. The tests of tools that parse documents in production keep their parser and rule coverage, reading committed fixture files under their test project instead of the repository's documents. Two live repository-consistency checks are kept as named exceptions (the catalogue check and the element-scene artwork check); every other live check is deleted with its cover recorded. No live check becomes a hand-kept membership list.

**Scope line.** The slice deletes one test class (`ArchitectureDocsConsistencyTests`) and renames none. None of the classes in the [new-package registration filter](../../docs/delivery-workflow.md#new-package-registration-check) is renamed or deleted, and the catalogue check that section names (`CurrentCatalogueTests.ActualPartIdentityTableDeclaresEveryCatalogueResource`) is kept live, so neither the filter nor the section text changes. Production game code is unchanged. One deliberate, small tool-code change (coordinator ruling D6): `tools/Ownership` loses the hand-kept heading count `DeclaredHeadingCount` and its comparison in the root oracle; the census keeps refusing a counted heading that is not a declared owner.

## Classification

Classes: **(i)** the assertion is documentation content; **(ii)** a parser or rule test of a tool that parses documents in production; **(iii)** a live repository-consistency test.

| Test | Class | Decision | Cover |
| --- | --- | --- | --- |
| `ArchitectureDocsConsistencyTests` (whole class, 29 tests: AGENTS.md links the isolation authority, no authority presents retired design, every relative link and anchor in the checked documents resolves, and the self-tests of its Markdig link checker) | (i) | Deleted, with the test project's `Markdig` package reference (its only user). | None; the behaviour retires. The link checker was test-only code with no production consumer, so its self-tests retire with it. A documentation slice's link and anchor check is review work ([documentation slices](../../docs/delivery-workflow.md#documentation-slices)). |
| `WorkshopPhysicsLawTests.EveryPinnedViolationsOwnerIsOpenAndTheListIsEmptyOnce9A19IsDone` (reads `_bmad-output/implementation-artifacts/sprint-status.yaml`) | (i) | Deleted. | `WorkshopPhysicsLawTests.TheKnownViolationListRemainsEmpty` asserts the same empty list without reading the planning record; 9a-19 is done. |
| `WireSchemaGuards.TheSchemaIsOneFileWithOneRootTypeAndNoInclude` (asserted that `schemas/README.md` exists, as the control for a non-schema file) | (ii) | Kept; the control now adds a synthetic `notes.md` entry, so no documentation edit can fail it. | Not deleted. |
| `CurrentCatalogueTests.ActualCurrentContractRetainsAllIdentitiesModesAndFixtures` (hand-kept 72/104/72/122 counts of the real documents) | (iii) | Deleted. | The counts are documentation content and retire. `CurrentCatalogue.Read` over the real tree, including the fixture-row-to-content agreement (`ValidateFixtures`, both directions), still runs in the kept live check below; the parse rules are covered by the fixture tests `PlannedIdentitiesModesAndFixturesSurviveUnavailableResources`, `MalformedDuplicateAndUnknownModesReject`, `FixtureKindLockIdentityAndProofCriterionDriftReject` and `CurrentCapabilityInputsTests.PlannedAbsentResourcesDoNotBlockCurrentInputsButAdmittedRemovalDoes`. |
| `CurrentCatalogueTests.ActualPartIdentityTableDeclaresEveryCatalogueResource` | (iii) | **Kept live, named exception.** | It is the only check that the generated bundle's identities, the discovered `*ElementDeclaration.cs` packages and the catalogue's admitted identities agree, and it is the catalogue check the registration section names. Every expectation is derived from the repository; none is a hand-kept list or count. Its doc comment names it as the exception. |
| `CurrentCatalogueTests.NamedPackageUsesItsExistingTaskAcceptanceWithoutCatalogueAlias` (synthetic body plus a live tail reading the real catalogue for Baseball) | (ii) + (iii) tail | Synthetic body kept; live tail deleted. | Behaviour retires: the tail asserted that the real documents bind Baseball as a named package to `sequence-task-530`, which is documentation content. The parsing rule stays covered by the synthetic body and the fixture tests; "not a catalogue alias" by the body's `original.Elements == plan.Elements` and the `CatalogueCollision` case of `NamedPackageRejectsMissingDuplicateAndUnknownSourceBindings`. |
| `CurrentCatalogueTests.CurrentNamedDecisionCannotDetachItsAcceptanceAndFreshness` (parsed the real EL-239, requirements, ledger and decision documents) | (ii) | Kept; reads the committed fixture documents. | Not deleted. |
| Other `CurrentCatalogueTests` (13 methods) | (ii) | Unchanged; their inputs were already inline. | Not deleted. |
| `CurrentOwnerMembershipTests.ALetteredLevelHeadingInTheCampaignDocumentIsADeclaredOwner` (copied the real invest documents; asserted every `LEVEL-001`–`LEVEL-150`) | (ii) | Kept; copies the fixture tree and asserts its `LEVEL-069`, `LEVEL-069c`, `LEVEL-070` plus the whole-set equality. | Not deleted. |
| `CurrentOwnerMembershipTests.TheCampaignDocumentDeclaresExactlyThePlacedLetteredLevels` (a hand-kept list of 21 lettered levels, 122 `FIX-` rows, two absent owners) | (iii) | Deleted. | The lettered list is documentation content and retires. The `FIX-` rows stay held to authored content by the kept live check (`ValidateFixtures` refuses a row without content and content without a row). The lettered grammar is covered by `AWellFormedLetteredLevelIdentityIsAdmitted` and `AMalformedLetteredLevelIdentityIsRefusedNamingIt`. |
| `CurrentOwnerMembershipTests.TheInvestHeadingCensusEqualsTheDeclaredCount` (live equality with `DeclaredHeadingCount` = 566, then +1 and undeclared-heading rules on copies) | (iii) + (ii) | Live equality deleted; the rules kept on the fixture tree as `TheInvestHeadingCensusCountsEachDeclaredHeadingAndRefusesAnUndeclaredOne` (12 headings, 13 after one insertion, `GAP-18` refused by name). | Behaviour retires: the census-equals-566 assertion is documentation content (a hand-kept count of headings). The production constant `DeclaredHeadingCount` and the root oracle's comparison with it are deleted too (D6); the census's refusal of an undeclared heading stays, in production and in the fixture test. |
| Other `CurrentOwnerMembershipTests` (3 theories) | (ii) | Unchanged; inline inputs. | Not deleted. |
| `CurrentCapabilityInputsTests.CurrentPreparationPreservesObligationsAndReportsAllUnresolvedRoles` (live: 1293/72/122/104 counts and real-document issues) | (iii) | Deleted as live; its rules kept on the fixture tree under the same name. | The fixture test asserts the separate obligations, catalogue classification (admitted ball `CurrentPart`, planned laser `FutureDeclaration`), symbols, capabilities, owners, the `UnknownOwner S010-D`, `AmbiguousScope` (266: S257, S270) and `MissingScope` (530) issues, the granted control (265 → S269) and `Discover`'s refusal. The real counts retire. |
| `CurrentCapabilityInputsTests.PlannedAbsentResourcesDoNotBlockCurrentInputsButAdmittedRemovalDoes` (live copy of the real tree) | (iii) | Deleted as live; its rules kept on the fixture tree under the same name. | Shared id, undeclared id, restore and removed-declaration refusals run on the fixture's Baseball and Ball packages. |
| `CurrentCapabilityInputsTests.NamedPackageClosureIsRequiredWithoutGrantingCompletion` (live copy of the real tree) | (iii) | Deleted as live; its rules kept on the fixture tree under the same name. | Missing scope, no mode without a grant, the closure artifacts, symbols and capabilities, the explicit S636 grant, stale provenance, and the scene and declaration removals run on the fixture tree. |
| Other `CurrentCapabilityInputsTests` (5 methods) | (ii) or none | Unchanged; inline or temporary inputs. | Not deleted. |
| `CurrentCapabilityInputsTests.EveryElementPackageSceneIsNativeArtwork` (new, review D2) | (iii), reads no document | **Kept live, second named exception.** It runs `CapabilityInputs.ReadResourceClosure` (one Node3D root, no script, well-formed external resources) over every discovered element package declaration. No existing test enforced that rule over the real scenes once the live capability tests moved to fixtures. Element scenes are code; the packages are discovered, not listed. | New. |
| `WorkshopPhysicsLawTests` exemption machinery (`ViolationOwner`, `ScanVisibility`, `SprintKey`, `KnownViolation`, `KnownViolations`, the excused-span loop) and `TheKnownViolationListRemainsEmpty` (review D4) | dead code after the (i) deletion | Deleted. The scan is renamed `TheShippedSolverNamesNoElement` and reports every element-specific hit in a shipped solver file, with no exemption. | `TheKnownViolationListRemainsEmpty` asserted only the empty exemption list, which no longer exists; the scan itself is the cover. |
| `E2eRunner.Tests.TypeCheckBoundaryTests.TheGeneratedWireEntryModuleMustExistBeforeSuitesRun` and `CuriousContraptions.Tests.WorkshopWireBuildTests.RuntimeBuildRefusesIncompleteAndStaleGeneratedSourcesWithACurrentEntry` (read no document) | Pre-existing test defect from `1b9dffe1` (repair policy, coordinator instruction) | Repaired, made deterministic. Each set its "stale" generated leaf to its own time minus one day, which is older than the schema input only while the checkout's inputs are under a day old. Each now sets the leaf to the copied schema's time minus one minute, always older than that generation input; no repository input timestamp is touched. | Not deleted. |

Reviewed with no document read (path strings, comments or exclusions only): `SelectionTests`, `ArtifactTests`, `ElementIsolationTests` and `BrowserDeferralTests` (path classification and comments); `HalfPrecisionGuardTests`, `EventRingProducerTests` and `WireSchemaGuards.cs:1235` (exclusion prefixes); `CapabilityTests` (requirement location strings); `CSharpStaticGateTests` and `WireSchemaGuards` refusal messages; and comment-only citations in `EventRingConsumerTests`, `WorkshopTickLoopTests`, `RigidMassPropertiesTests`, `CampaignContentTests`, `TrampolineTests` and `WorkshopWireFlatBuffersTests`. The Node harnesses under `tools/runtime` and `tools/workshop-close-findings.test.ts` read only shipped JS and suite sources.

## Fixtures

`tools/Coverage.Tests/Fixtures/current-inputs/` holds minimal synthetic documents in the current documents' shapes: `docs/planning/requirements.md`, the seven invest documents, `named-elements.md`, `CAT-001-ball.md`, `CAT-036-laser.md`, `EL-239-baseball.md`, `docs/physics-puzzle-gap-audit.md`, `docs/component-research.md` and `content/puzzles.json`. They are copied to the test output (`None Update="Fixtures/**"`) and are not pinned by hash. `CurrentInputsFixture.Copy()` copies them to a temporary directory and writes the code-side inputs there (the bundle JSON, the Ball and Baseball declarations and scenes, and the three construction sources), so no committed fixture is a `.cs` or `.tscn` file. The kept live check still finds the repository by walking up from the test output, which never passes through the fixture directory.

## Follow-ups for the coordinator

- `DeclaredHeadingCount` was deleted under coordinator ruling D6 (see the scope line); the root oracle reports the census count without pinning it.
- The rooted `dotnet run --project tools/Ownership -- --oracles <root>` fails locally in its separate `CheckCurrentPolicy` part, which needs Release build outputs (CS0006 for `obj/Release/.../CuriousContraptions.Abstractions.dll`); that part is unchanged by this slice and the local rules forbid the Release build. The rootless `--oracles` run passes (exit 0, `CurrentOwners.Positive` true, 15 rejections).
- The `deferred-work.md` VG-1 entry citing `ArchitectureDocsConsistencyTests` as evidence is already **Resolved** (historical); it is not edited.

## Files changed

- Deleted: `CuriousContraptions.tests/ArchitectureDocsConsistencyTests.cs`.
- Changed: `CuriousContraptions.tests/CuriousContraptions.tests.csproj` (Markdig removed), `CuriousContraptions.tests/WorkshopPhysicsLawTests.cs`, `CuriousContraptions.tests/WireSchemaGuards.cs`, `CuriousContraptions.tests/WorkshopWireBuildTests.cs` and `tools/E2eRunner.Tests/TypeCheckBoundaryTests.cs` (the two repaired tests), `tools/Coverage.Tests/Coverage.Tests.csproj`, `tools/Coverage.Tests/CurrentCatalogueTests.cs`, `tools/Coverage.Tests/CurrentCapabilityInputsTests.cs`, `tools/Coverage.Tests/CurrentOwnerMembershipTests.cs`.
- Added: `tools/Coverage.Tests/CurrentInputsFixture.cs` and the 15 files under `tools/Coverage.Tests/Fixtures/current-inputs/` (including `docs/component-research.md`, the positive case of the `docs/*research.md` discovery, review D3).
- Tool code: `tools/Ownership/CurrentOwnerMembership.cs` and `tools/Ownership/CurrentOwnerMembershipOracles.cs` (D6).
- Documents: `docs/planning/elements/readiness/campaign-coverage.md` (sections 2 and 9 no longer tell slices to update the deleted pins or the census constant), `_bmad-output/implementation-artifacts/deferred-work.md` (the census-literal entry keeps only the heading-authoring work), `spec-s7-coverage-named-identity-admission.md` and `spec-early-level-proof-batch-1.md` (repointed to the kept live check and the fixture tests), `_bmad-output/implementation-artifacts/sprint-status.yaml`, this contract and its run log.

## Verification

The full local round of [local test authority](../../docs/delivery-workflow.md#local-test-authority) on the baseline and on the candidate, with `Skipped: 0` in every project; results in the run log. The baseline fails two time-dependent tests (`E2eRunner.Tests.TypeCheckBoundaryTests.TheGeneratedWireEntryModuleMustExistBeforeSuitesRun` and `CuriousContraptions.Tests.WorkshopWireBuildTests.RuntimeBuildRefusesIncompleteAndStaleGeneratedSourcesWithACurrentEntry`); the slice repairs them (classification table), and the candidate round has zero failures.

## Publication receipt — 9 December 2026

- Candidate `ff998d88` (sole parent `6d8cfbd7`), the amended slice commit made through the pre-commit hook (hook checks 151/0/0).
- Independent review: Pass on `ff998d88`, which is the SnapshotApproval (an earlier review of `33b886c9` failed; its findings D1–D6 and the wire-test repair are in `ff998d88`, run log Entry 4).
- Push: `origin/main` fast-forwarded `6d8cfbd7..ff998d88`.
- Final full local round on the candidate (failed/passed/skipped/total): WorkerAotGuard.Tests 0/17/0/17; Coverage.Tests 0/131/0/131; BundleElements.Tests 0/329/0/329; E2eRunner.Tests 0/374/0/374; CuriousContraptions.tests 0/7777/0/7777. Zero failures, `Skipped: 0` in every project.
- Remote CI build, Pages artifact and deployment: unverified (owner instruction of 29 October). Browser qualification is not implied.
