---
title: 'The page is always compiled (PAGE-COMPILED)'
type: 'performance'
created: '2026-12-25'
status: 'done'
baseline_revision: 'd1128e49'
context:
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/docs/design/architecture-and-isolation.md'
  - '{project-root}/docs/design/performance-and-qualification.md'
---

# The page is always compiled

**Aim.** The owner, 25 December 2026: "Just always compile, everything compiled." Both workers were compiled ahead of time already. The page's C# ran in Mono's interpreter. Now it is compiled the same way, with the two exceptions named below, and a build whose page is not compiled cannot be published. There is no switch and no partial or profile-guided way. The download grows; that is reported and does not decide.

**Changes.**

1. *Settings.* The web host is published with `RunAOTCompilation`, `WasmEnableSIMD` and `WasmStripILAfterAOT`. Its mode is `LLVMOnlyInterp`, for the first exception below.
2. *Our own start callback.* A compiled page stopped before its first frame. Godot asks for its C# plugins through a native callback, and 2dog's callback is so short that the compiler merges its body into the wrapper around it. The merged wrapper reads the method it belongs to before Mono has set that up. `PluginsCallback` registers a callback of our own that is never merged. A test fails when 2dog protects its own callback, so ours can then be deleted. Where the page stopped is measured; the merging is read from Mono's source.
3. *Guard.* `WorkerAot.targets` made its checks on the workers only. It now makes them on the page too: compiled at all, linked in, stripped, compiled for SIMD, and the native module that is shipped is the one that was linked. A new check (e) reads the names in the compiled objects and fails for each method that is not generic and has no compiled code.

**What is not compiled, and why.** Mono keeps its interpreter in the page and in both workers. It still runs two kinds of code:

1. *Calls through native function pointers.* Mono compiles no wrapper for such a call: the wrapper holds an address that is known only while the program runs. Godot's C# calls the engine through 191 kinds of such calls, 2dog through 7 while it starts. They cost about 1 ms a frame with 142 parts, the called code included. The publish log names them (`WORKER_AOT_NOT_COMPILED`), and such a call in any other assembly fails the publish.
2. *Generic instances that the compiler did not find in the code.* Mono's own log, over a start, a load of 142 parts, a Run and a Reset, names 4,267 methods without compiled code in the page; 4,219 are generic instances, over our own enums and structs or of the libraries. 4,167 of the 4,267 are met during the start (JSON metadata, `List`, `FrozenDictionary`, LINQ), about 100 later, such as `Dictionary<GpuBodyId, Node3D>.TryGetValue`. The workers have such instances too: a profile of the Simulation worker showed the interpreter under the library's search in sorted lists. No check covers them; the publish log says so (`WORKER_AOT_NOT_CHECKED`). Compiling them is the next slice.

Check (e) does not read the .NET core library, because Mono names its functions by another rule; that it is not left to the interpreter is check (c). It compares names, so a method without code stays unseen when the name of a compiled one begins with its own: `On` beside `On_Body`, or `T.Run` beside a nested type `T/Run`.

| Row | Acceptance | Proof |
| --- | --- | --- |
| R1 | A page that is not compiled is not published | Publish with `RunAOTCompilation=false`: refused, `WorkerAot (a): CuriousContraptions.web must publish with RunAOTCompilation…` |
| R2 | Every method that is not generic is compiled, in the page and both workers | Check (e) in every publish; `ChecksTests.AMethodWithoutAFunctionIsNamed`, `.AMethodWithAFunctionIsCompiled`, `.AnOverloadWithoutItsOwnFunctionIsNamed`, `.TheMethodsOfAnAssemblyAreReadWithTheirTypeAndAssembly`, `.AMissingAotObjectIsACheckEFinding` |
| R3 | The calls through native function pointers are named, and none appears in another assembly unseen | `ChecksTests.CallsThroughNativeFunctionPointersAreCounted`, and the publish log |
| R4 | The compiled page starts, builds, runs, pauses, resets, saves, loads and undoes, and handles a refusal and an exception | Chrome by mouse on the published bundle, below |
| R5 | A change of 2dog's own callback, or of the initializer that it hands over, is noticed | Architecture guard `PluginsCallbackTests`: it reads 2dog's assembly, because the callback can be seen in no other way without a published page |
| R6 | An assembly without a body to remove passes the check for stripped code; one that was not stripped fails | `ChecksTests.AnAssemblyWithoutABodyToRemoveMayBeIdentical`, `.AnAssemblyIdenticalToItsAotInputIsACheckCFinding` |

The native tests run the same C# uncompiled. They do not show that the compiled page works; R1 to R4 do.

**Played (R4).** On the compiled bundle, by mouse and keyboard, without a console problem:

- Parts placed and wired, Save, Undo, Load; the saved picture comes back.
- Run, Pause (the picture stands still), five Steps, Resume, Reset, twice, on the machine of 34 parts; after each Reset the picture equals the one before Run.
- A rope cut during a Run is whole again after Reset. The lesson "First principles" is solved in two Runs.
- Refusal: a part that would reach over the bench's edge is rejected with its reason, and the game goes on. Exception: two damaged saves are thrown out by the reader and caught; the game says why and keeps the machine.

Some older play scripts stopped early or did not solve the lesson: they aim by where parts used to land and by the view a lesson used to open in. `desktop`, `ropeAndEdit`, `edits` and the lesson scripts end the same way on the bundle of `d1128e49`, so the scripts are at fault and not the compiled page. The list above comes from the scripts that were repaired.

**Measured.** Chrome on the development Mac, against the published build of `d1128e49`. Three rounds: main first, compiled first, main first. The machine was shared and its load uneven, 24 to 76 for main and 35 to 61 for the compiled page, so small differences mean nothing. A fourth round was broken off after its first machine and is not counted. Each window is 8 s, in a Run from 3 s after its start. The middle of three:

| Machine | Page work per frame, Build | Page work per frame, Run | Processor slowed 4x, Build | Processor slowed 4x, Run |
| --- | --- | --- | --- | --- |
| 33 powered parts | 8.6 to 6.4 ms | 9.9 to 6.7 ms | 60 to 60 fps | 52 to 60 fps |
| 131 powered parts | 13.2 to 10.6 ms | 13.4 to 10.6 ms | 31 to 44 fps | 25 to 40 fps |
| 142 standing parts | 14.1 to 11.5 ms | 13.1 to 10.5 ms | 27 to 38 fps | 29 to 44 fps |

- At normal speed both builds draw 60 frames a second. How fast the machine itself runs does not change clearly: the worker was compiled before.
- After Run is pressed with 131 parts, the picture of main stands still for 167 to 367 ms twice in every round; the longest gap of the compiled page is 50 ms. Three Runs in a row, measured twice in turn: main stands still for 100 to 250 ms twice in every Run, also in the second and third; the compiled page has one gap of 50 ms in the six Runs.
- Slowed 4x, the gaps after Run remain and are not better in the compiled page. In three Runs in a row the longest were 650, 583 and 617 ms for main and 1,533, 1,367 and 167 ms compiled. Most of that time goes into the parts list, which the page throws away and builds again before and after the Run command and then at each step until the machine runs (`Workshop.RefreshPalette`); that is work of the page, not of the interpreter, and the first point of the next page slice.
- Memory with 142 parts, before and after ten Runs and Resets, one session each: main (`d1128e49`) script 18.9 to 19.6 MB, buffers 27.2 to 27.2 MB, largest page process 1,146 to 920 MB; compiled script 30.5 to 31.5 MB, buffers 8.5 to 8.3 MB, largest page process 1,347 to 1,037 MB. Neither grows from Run to Run.
- Start from a local server, middle of three: cold 5.6 to 5.4 s, warm 3.8 to 3.4 s.
- Download of the whole game with gzip: 28.2 to 37.8 MB. All of it is the page; the workers keep their size.
- The publish from empty folders took 474 s on this Mac at load 24. On the CI machine, whose job took 16.5 minutes of its 50, the page's compile should add 5 to 8 minutes: an estimate from the times of the workers' compiles there.
- The CI machine has the memory for it: run 51797151309 built and deployed `2715d877`. Its publish step took 14 minutes 25 seconds and the whole build job 22 minutes 13 seconds of its 50. The log gives no figure for memory; here one compile step of the page peaked at 4.9 GB.

**The rest of the chain.** The engine is Godot's release template. The TypeScript is compiled by the pinned `tsc` in the build. Assemblies are built optimised; the page's code is compiled and linked with `-O2`. The publish sets `PlaytestDiagnostics` to false. The element bundle is data that the build generates.

**Out of scope.** Fewer calls into Godot; the gaps after Run on a slow processor and the single long frames; the count on the loading screen, which does not show what travels. They belong to the slice on the page's own work.
