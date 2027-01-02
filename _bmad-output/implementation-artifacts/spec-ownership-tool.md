---
title: 'Delete the source capture, the audit, the policy and the oracles of tools/Ownership'
type: 'chore'
created: '2027-01-02'
status: 'in-review'
baseline_commit: '539f6b3a'
review_tier: 'engine'
---

# Contract

`tools/Ownership` keeps one job: it reads which work IDs the planning documents declare as owners (`CurrentOwnerMembership`, `WorkId`), for `tools/Coverage`. Everything else goes: the source capture, the audit, the policy, the oracles, the program and the count of owner headings (`CountDeclaredHeadings`), which only the oracles ran. No game code changes, and which owners are read does not change. The names of the seven documents stand in one list (`CurrentOwnerMembership.Documents`), which `CurrentOwnerRelations.Read` in `tools/Coverage` uses too, instead of its own.

Why: it no longer works, and nobody noticed, because nothing runs it ([deferred work](deferred-work.md#ownership-oracles-do-not-run)). Since 30 October 2026 (71135ecd) one member that the policy names lies outside the projects that the tool captures. Since 5 November 2026 (c36abf99) the sources it captures do not compile the way it puts them together, which stops it earlier.

The 24 files in `docs/work-orders/P0-004/ownership` stay unchanged, as evidence of that work.

# Nothing runs the tool

Searched on 539f6b3a, before the deletion, for the folder, the project, the program and its four operations.

| Place | Found |
|---|---|
| GitHub workflow (`pages.yml`) | Runs `BundleElements` and `E2eRunner` only |
| Git hooks, `.claude/hooks`, `.claude/settings.json` | Nothing |
| `package.json`, `tools/lint`, `tools/anvil`, `tools/TestRound` | No run. `complexity-list.json` listed nine of its scores |
| Every `Exec` in the project, props and targets files | `flatc`, `npm`, `node`, `tsc`, `BundleElements`, `EnumMirror`, `WorkerAotGuard` |
| Skills, rules, `_bmad/custom` | Nothing |
| The solution and `tools/Coverage` | They build it. Coverage calls `CurrentOwnerMembership.Read` |
| `tools/E2eRunner/ImpactRules.cs` | Names the folder, to say that a change there affects no browser suite. This stays true |
| `docs/README.md`, `docs/planning/elements/readiness/campaign-coverage.md` | They point to the README and to `CurrentOwnerMembership.cs`. Both stay. `campaign-coverage.md` also named `CountDeclaredHeadings` as a check; that sentence is gone |
| `docs/design` and the current requirements | No sentence describes this tool as a check |

`OwnershipPolicyTests` stands in no class list: only its own file, a comment in `Coverage.Tests.csproj` and `spec-unused-csharp.md` named it. So no list changed.

`AGENTS.md` asks for "the source-scan classes", and no document lists them. Taken here: the classes outside `tools/CodeGate.Tests` that read C# sources or project files and that this change could touch. They are `WorkshopAbiLiteralScanTests`, `HalfPrecisionGuardTests`, `ClosedSetTests`, `TypedTransportCommandTests`, `WireFaultTests`, `EnumMirrorTests`, `AgentRuleFilesTests`, `MemoryGuardTests`, `ClockGuardTests` and `CapabilityNameGuardTests`, and those already in the registration check.

# Where each deleted test went

`CurrentOwnerMembershipOracles`, by case. The tests are in `CurrentOwnerMembershipTests`, and each now also checks the reason of the refusal. The oracle accepted any `InvalidDataException`.

| Case | Now in |
|---|---|
| The whole set of owners, with repeats, ranges, prose and the placeholder `ELEMENT-n` | `TheOwnersAreExactlyThoseThatHeadingsAndTablesDeclare` |
| `ReversedRange`, `OverflowRange`, `UnknownSyntax`, `MissingTable` | `AMalformedP0TableIsRefused` |
| `MissingCatalogueOwner`, `MalformedFixture`, `MissingFixtureAnchor`, `DuplicateFixtureTable`, `DuplicateFixture`, `ConflictingFixture` | `AMalformedFixtureTableIsRefused` |
| `MalformedHeading`, `MalformedSubSlice`, `UppercaseSubSlice`, `UnnumberedSubSlice` | `AMalformedOwnerIdentityIsRefusedNamingIt`, until now `AMalformedLetteredLevelIdentityIsRefusedNamingIt` |
| `EmptyDocument` | `ADocumentThatDeclaresNoOwnerIsRefused` |
| The audit refuses an owner that only history knows, and changes no assignment | Gone with the audit. That `S010-D` in prose is no owner is in the first test of this table |
| The census of the real documents, only with `--oracles .` | Gone with `CountDeclaredHeadings` |

The other deleted tests have no successor, because what they tested is gone:

| Deleted | What it tested |
|---|---|
| `OwnershipPolicyTests`, two tests | That the policy names only declared members, and that its refusal names the missing one |
| `CurrentOwnerMembershipTests.TheInvestHeadingCensusCountsEachDeclaredHeadingAndRefusesAnUndeclaredOne` | `CountDeclaredHeadings`: the number of owner headings, and the refusal of a heading such as `GAP-18` that looks like an owner and is none. Apart from the oracles, this test was its only caller. Which headings do declare an owner stays tested, in the first test of the table above |
| `OwnershipOracles`: the attacks on a contract | The audit of sources, members, writers and fingerprints |
| `OwnershipOracles`: `CheckPolicyPlacements`, `CheckReferenceFlows`, `CheckCurrentPolicyAsync` | The policy |
| `OwnershipOracles`: `CheckPortableAssembly`, `CheckPortableSnapshot` and the assembly attacks | The source capture |

# What the policy protected

Each entry is held by the language and by tests that run. So no test replaces the policy.

| Entry | Held by |
|---|---|
| `AnimationBatch._slots` | It is private. `PortableAnimationTests`: `PortableAssemblyHasNoSceneDependencyAndWarmFramesAllocateNoScratch`, `WriterOwnershipUnitsStaleHandlesAndGenerationRemainExact` |
| `AnimationBatch._free` and who may call for it | It is private. `RegistryGrowsFromCommonReserveKeepsHandlesAndResetsToCommonStorage` |
| `WorkshopSimulation._operation` | It is private. `ElementIsolationTests.RuntimeAssemblyOwnsCapabilitiesAndCannotReferenceAuthoring`; `WorkshopSimulationTests`: `OldAdvanceCannotClearNewEpochsInFlightOwner`, `ResetSupersedesPendingRunWithoutLateOverwrite` |
| `MachineWorld._parts` | It is private, and `Parts` is read-only. `ElementIsolationTests.WorkerProjectClosureContainsOnlyRuntimeCapabilities` |

# What changed with it

- `Ownership.csproj` is a library without the compiler's assemblies. `Coverage.Tests.csproj` loses them too: only `OwnershipPolicyTests` used them.
- The comments in `EnumMirror.csproj` and `CuriousContraptions.tests.csproj` no longer point to this tool as their example.
- `complexity-list.json` loses eight entries. `ReadP0Disposition` stays listed.
- `tools/Ownership/README.md` describes what is left.
- Three entries in `deferred-work.md`: the oracles are resolved, the entry on `LEVEL-` headings no longer relies on the count of headings, and the entry on the two lists of document names is deleted, because it is done here.

# One list of documents

`deferred-work.md` held this since 25 November 2026 (content housekeeping review, pass 3, finding FO3 borderline 3): `CurrentOwnerRelations.cs` and `CurrentOwnerMembership.cs` each listed the seven document names, so the two could drift. Its owner was the next slice that changes either reader, which is this one.

`CurrentOwnerRelations.Read` now reads `current-consumers` second instead of sixth. Nothing depends on that order:

- `Parse` forgets the owner at the start of each document, and collects by clause in sets.
- `Freeze` sorts the owners of each clause by name, so the candidates of an issue keep their order.
- `CapabilityInputs` looks clauses up by key and never walks through them. The order of its issues comes from the requirements.
- Only when two documents are malformed at once can another of the two refusals come first. Neither names its document.

No test read a clause from `engine`, `gpu-physics`, `current-consumers` or `campaign`, so a name missing from the list would have gone unnoticed there. `AnOwnerAndItsClauseAreReadFromEachInvestDocument` is new. It uses the fixture tree, because tests do not read the repository's own documents (owner decision 24ac).

# Review

Two independent reviews of 0d0b674f (the slice 017b0279, merged with main 1b39ec13). Both verdicts, as the coordinator passed them on: nothing blocking. Repaired after it, and not yet seen by a reviewer:

- the missing space in `ClauseLink = "` in `CurrentOwnerMembershipTests.cs`;
- the README now says that a heading with an unknown prefix is ignored without a message;
- the two lists of document names are one, as described above. `EngineDocument` and `ConsumersDocument`, which 017b0279 had deleted, are back for it.

Both reviewers then gave `f783cc4e`, which holds these repairs, a Pass. Its test totals, in the run log below, have 0 failed and 0 skipped.

# Run log

SDK 10.0.403, Node 26.12.1, two processors, one test process.

- `CurrentOwnerMembershipTests` with the moved cases, before the deletion: 32 passed, 0 failed, 0 skipped. 16 of them are new. After the deletion, which takes the one test of `CountDeclaredHeadings` too: 31 passed, 0 failed, 0 skipped. Both ran on uncommitted files, so neither is recorded as a pass; the second ran on the code that became 017b0279.
- On `f783cc4e`, the commit with the repairs of the review: the five builds with their logs, 0 warnings. All of `tools/Coverage.Tests` with the 31 cases above and the new one, all CodeGate classes, and the registration and source-scan classes: 50 classes, 3,487 passed, 0 failed, 0 skipped, run `20270102T033048.5961220Z-83d7218d`. The coupling has no violation. The anvil policy check: 78 passed, 0 failed. It was pushed in the merge `5412e302`; what ran on that is in [the record of commit-check-5](spec-commit-check-5.md). No pack check: the slice changes no file that asks for one.
