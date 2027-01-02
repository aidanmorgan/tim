---
title: 'Delete the source capture, the audit, the policy and the oracles of tools/Ownership'
type: 'chore'
created: '2027-01-02'
status: 'in-review'
baseline_commit: '539f6b3a'
review_tier: 'engine'
---

# Contract

`tools/Ownership` keeps one job: it reads which work IDs the planning documents declare as owners (`CurrentOwnerMembership`, `WorkId`), for `tools/Coverage`. Everything else goes: the source capture, the audit, the policy, the oracles, the program and the count of owner headings (`CountDeclaredHeadings`), which only the oracles ran. No game code changes, and the reading of owners does not change.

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
- Two entries in `deferred-work.md`: the oracles are resolved, and the entry on `LEVEL-` headings no longer relies on the count of headings.

# Run log

SDK 10.0.403, Node 26.12.1, two processors, one test process.

- `CurrentOwnerMembershipTests` with the moved cases, before the deletion: 32 passed, 0 failed, 0 skipped. 16 of them are new. After the deletion, which takes the one test of `CountDeclaredHeadings` too: 31 passed, 0 failed, 0 skipped.
