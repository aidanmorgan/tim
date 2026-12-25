---
title: 'The page is always compiled (PAGE-COMPILED)'
type: 'performance'
created: '2026-12-25'
status: 'in-review'
baseline_revision: 'd1128e49'
context:
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/docs/design/architecture-and-isolation.md'
  - '{project-root}/docs/design/performance-and-qualification.md'
---

# The page is always compiled

**Aim.** The owner, 25 December 2026: "Just always compile, everything compiled." Both workers were compiled ahead of time already. The page's C# ran in Mono's interpreter. Now it is compiled the same way, and a build whose page is not compiled cannot be published. There is no switch and no partial or profile-guided way. The download grows; that is reported and does not decide.

**Changes.**

1. *Settings.* The web host is published with `RunAOTCompilation`, `WasmEnableSIMD` and `WasmStripILAfterAOT`. Its mode is `LLVMOnlyInterp`, for the exception below.
2. *Our own start callback.* A compiled page stopped before its first frame. Godot asks for its C# plugins through a native callback, and 2dog's callback is so short that the compiler merges its body into the wrapper around it. The merged wrapper reads the method it belongs to before Mono has set that up. `PluginsCallback` registers a callback of our own that is never merged. A test fails when 2dog protects its own callback, so ours can then be deleted. Where the page stopped is measured; the merging is read from Mono's source.
3. *Guard.* `WorkerAot.targets` made its checks on the workers only. It now makes them on the page too: compiled at all, linked in, stripped, compiled for SIMD, and the native module that is shipped is the one that was linked. A new check (e) reads the names in the compiled objects and fails for each method that is not generic and has no compiled code.

**What is not compiled, and why.** Mono compiles no wrapper for a call through a native function pointer: the wrapper holds an address that is known only while the program runs. Godot's C# calls the engine through 191 kinds of such calls, 2dog through 7 while it starts. The interpreter runs these wrappers, about 1 ms a frame with 142 parts, the called code included. The publish log names them (`WORKER_AOT_NOT_COMPILED`), and such a call in any other assembly fails the publish. Check (e) does not read the .NET core library, because Mono names its functions by another rule; that it is not left to the interpreter is check (c).

| Row | Acceptance | Proof |
| --- | --- | --- |
| R1 | A page that is not compiled is not published | Publish with `RunAOTCompilation=false`: refused, `WorkerAot (a): CuriousContraptions.web must publish with RunAOTCompilation…` |
| R2 | Every method that is not generic is compiled, in the page and both workers | Check (e) in every publish; `ChecksTests.AMethodWithoutAFunctionIsNamed`, `.AMethodWithAFunctionIsCompiled`, `.TheMethodsOfAnAssemblyAreReadWithTheirTypeAndAssembly`, `.AMissingAotObjectIsACheckEFinding` |
| R3 | What stays interpreted is named and cannot grow unseen | `ChecksTests.CallsThroughNativeFunctionPointersAreCounted`, and the publish log |
| R4 | The compiled page starts, builds, runs, pauses, resets, saves, loads and undoes, and handles a refusal and an exception | Chrome by mouse on the published bundle: pending, except that it starts, loads, runs and resets the three machines below |
| R5 | A change of 2dog's own callback is noticed | `PluginsCallbackTests` |
| R6 | An assembly without a body to remove passes the check for stripped code; one that was not stripped fails | `ChecksTests.AnAssemblyWithoutABodyToRemoveMayBeIdentical`, `.AnAssemblyIdenticalToItsAotInputIsACheckCFinding` |

The native tests run the same C# uncompiled. They do not show that the compiled page works; R1 to R4 do.

**Measured.** Chrome on the development Mac, against the published build of `d1128e49`. Three rounds: main first, compiled first, main first. The machine was shared and its load uneven, 24 to 76 for main and 35 to 61 for the compiled page, so small differences mean nothing. Each window is 8 s, in a Run from 3 s after its start. The middle of three:

| Machine | Page work per frame, Build | Page work per frame, Run | Processor slowed 4x, Build | Processor slowed 4x, Run |
| --- | --- | --- | --- | --- |
| 33 powered parts | 8.6 to 6.4 ms | 9.9 to 6.7 ms | 60 to 60 fps | 52 to 60 fps |
| 131 powered parts | 13.2 to 10.6 ms | 13.4 to 10.6 ms | 31 to 44 fps | 25 to 40 fps |
| 142 standing parts | 14.1 to 11.5 ms | 13.1 to 10.5 ms | 27 to 38 fps | 29 to 44 fps |

- At normal speed both builds draw 60 frames a second. How fast the machine itself runs does not change clearly: the worker was compiled before.
- After Run is pressed with 131 parts, the picture of main stands still for 167 to 367 ms twice in every round; the longest gap of the compiled page is 50 ms. Slowed 4x, gaps of up to 1.5 s remain in both.
- Start from a local server, middle of three: cold 5.6 to 5.4 s, warm 3.8 to 3.4 s.
- Download of the whole game with gzip: 28.2 to 37.8 MB. All of it is the page; the workers keep their size.
- The publish from empty folders took 474 s on this Mac at load 24. On the CI machine, whose job took 16.5 minutes of its 50, the page's compile should add 5 to 8 minutes: an estimate from the times of the workers' compiles there.

**The rest of the chain.** The engine is Godot's release template. The TypeScript is compiled by the pinned `tsc` in the build. Assemblies are built optimised; the page's code is compiled and linked with `-O2`. The publish sets `PlaytestDiagnostics` to false. The element bundle is data that the build generates.

**Out of scope.** Fewer calls into Godot; the gaps after Run on a slow processor and the single long frames; the count on the loading screen, which does not show what travels. They belong to the slice on the page's own work.
