---
paths:
  - "**/CuriousContraptions.tests/**/*.cs"
  - "**/tools/*.Tests/**/*.cs"
  - "**/tools/**/*.test.ts"
  - "**/tools/runtime/*.ts"
  - "**/tools/e2e/*.ts"
---

# Tests

**Before you write one**
- Say which fault in the game or in a defined interface the test would catch. If you cannot, do not write it.
- Look for a test that already builds the scene and extend it. One acceptance row is one test, with its control and its limits as cases or assertions inside it.
- Name the test as a sentence that says what happens.

**What to run and what to look at**
- Run the real simulation, compiler and codecs. Replace only what is outside the game: the clock, the browser, the file system.
- Build scenes with the existing builders: `PlacedParts`, `LawScene`, `FixtureRun`, `WorkshopIntegrationHarness`. A helper must not repeat production steps such as assembling rows.
- A static value that needs Godot or the bundle is a property or `Lazy`. A static field is filled too early and fails its whole class.
- Assert what a player or a caller can see: committed reads, events, typed refusals, status text. Do not assert private fields, row counts, indices, table order or that a method was called.
- Use a test-only interface only when no Run can produce the condition, and say in the test which condition that is.

**What to expect**
- Prefer a relation, a direction or a comparison with a control: "the powered one turns, the unpowered one does not". Use an exact number only when the number is the contract.
- Work the expected value out from the design, from physics or from the declared data, and write it as a literal with its source. Do not copy it from output, and do not use a production constant or repeat a production formula.
- Choose the tolerance before you run the test. The failure note says: the fault, the value it would give, the right value. The tolerance is at most half of that gap.
- Keep exact what is exact by contract: IDs, enum values, authored state after Reset, admission limits, a deliberate zero.
- A refusal asserts the typed reason and that nothing changed.
- A control differs from the main case in one cause only.

**Time**
- Run until the condition you are waiting for, with a generous limit in game seconds. Assert an exact tick only when the feature is a timer.
- Never wait by the wall clock. The test engine draws each frame as 1/60 s, in almost no real time, so await a worker or a file and do not count frames for it.

**When a test fails**
- Before a second numeric repair, say what the player would see go wrong; if nothing, correct the test.
- Delete a test only when its behaviour is gone or another test covers it, and record which.

**Not now**
- Do not extend the browser suites in `tools/e2e/`. Its `playtest*` files are used: maintain them.
- Build and run no mutants.
- Do not test what documents say.

**Copy these**
- [WindmillIntegrationTests.cs](../../CuriousContraptions.tests/WindmillIntegrationTests.cs): powered and unpowered in one scene, then Pause, Step, Reset and load.
- [RevoluteDriveTests.cs](../../CuriousContraptions.tests/RevoluteDriveTests.cs): failure notes that give the fault's value.
- [LaunchLessonSolveTests.cs](../../CuriousContraptions.tests/LaunchLessonSolveTests.cs): a lesson solved through the player's own placement.

More: [testing guidance](../../docs/testing-guidance.md), [running tests](../../docs/delivery-workflow.md#test-round).
