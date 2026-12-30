---
title: 'A solution build cannot delete the enum generator it has built'
type: 'bugfix'
created: '2026-12-24'
status: 'published at 8be01611'
baseline_revision: '9ac2ebc018d32d9b637481f632e1f743664e0233 (origin/main)'
---

# Pages build race

**Problem.** Six of the last eight Pages runs failed, so the game was not deployed. The five that were read failed in the "C# static gate" step on `tools/EnumMirror`: four with CS0006, one with the generator missing its libraries.

**Cause.** `CuriousContraptions.Abstractions` built the generator through a nested MSBuild call, which asked for its build but not its clean. The solution's rebuild asks for the same project instance. If the nested call came first, the rebuild's clean deleted the generator afterwards, and MSBuild does not build an instance twice.

**Change.** The generator is a build-only project reference of Abstractions, declared in `tools/runtime/RuntimeTypeScript.targets`. The SDK restores it with that project and cleans it before building it, whichever project reaches it first. The nested Restore and Build are deleted.

The reference sits in the targets file, not the csproj, because it is a build-only tool that adds no assembly to the workers. `ElementIsolationTests.WorkerProjectClosureContainsOnlyRuntimeCapabilities` reads only csproj files, so it does not see this reference.

| Row | Acceptance | Proof |
| --- | --- | --- |
| R1 | The gate commands pass from clean trees with 0 warnings | Five runs in a row |
| R2 | The order that failed now passes | The solution build on one node, twice |
| R3 | A build, clean or restore of an output folder whose order nothing fixes is refused | `CSharpStaticGateTests.EveryOutputFolderIsWrittenInAnOrderTheBuildFixes`, and six rule cases |
| R4 | The generated TypeScript and the published bundle are unaffected | Generated trees compared; publish and its file checks |

R3 is an architecture guard: it reads the solution, playtest and web gate logs. The publish is not in those logs.

Proof is scoped to a build-order change by the owner's instruction of 24 December 2026, so there is no full round. Results are in the [run log](run-logs/spec-pages-build-race.md). Independent review is pending.
