---
paths:
  - "**/CuriousContraptions*/wwwroot/*.ts"
  - "**/tools/**/*.ts"
---

# TypeScript

**What belongs here**
- Use TypeScript only for what C# cannot do: browser and worker glue, the page's start, test harnesses and tools. Game rules, physics and decisions stay in C#.
- A worker script starts the runtime and passes calls on. If you are about to compute a game value in one, put it in C#.

**Crossing between C# and TypeScript**
- Use the enums and accessors generated from `schemas/workshop_wire.fbs`. For another C# enum, mark it with `MirroredToTypeScriptAttribute` and use the generated mirror. Do not copy a value or a name by hand.
- Add no new byte offset outside the ring and wire modules. The old ones in the simulation's `worker.ts` are no pattern to follow.
- Send changes as wire commands. Add no loose `postMessage` flag or extra payload field.
- Ticks travel only through the tick ring. Do not post a committed read as a message.
- Reach shared memory only through the ring classes, which read and write whole 32-bit words atomically. Make no view of your own on that memory.

**Failures and waiting**
- Give no start, run or session a time limit. A slow step is explained to the player; only a real failure ends it.
- Decide by the kind of a failure, not by the words of its message.
- A refused allocation is reported as `Capacity`, not as slowness.
- Once the Animation worker is ready, its failure ends that worker alone. The game goes on.

**Shape of the code**
- A closed set is an enum, in tools too, never a list of texts.
- Put code in functions. Do not branch at the top level of a module: the complexity checks do not see it there.
- `workshop-start.ts` is placed inside the page itself and may contain no backslash.

**After a change**
- C# tests read the text of these files or of the `.js` compiled from them, so even a new name can fail one. Before the hand-back, run each test class in the files that this lists: `rg -l '\.[jt]s\b' -g '*.cs' CuriousContraptions.tests tools/CodeGate.Tests tools/E2eRunner.Tests`.
- If such a guard fails only because of the spelling, give it the new spelling and keep it as strict as it was.

**Copy these**
- [tick-ring.ts](../../CuriousContraptions.web/wwwroot/tick-ring.ts): the layout in one place, one writer class, one reader class, narrow interfaces.
- [workshop-observation.ts](../../CuriousContraptions.web/wwwroot/workshop-observation.ts): generated enums on both sides.
- [tick-ring.test.ts](../../tools/runtime/tick-ring.test.ts): a harness over the built module.

More: [workers and lifecycle](../../docs/design/worker-transport-and-lifecycle.md), [one-way table](../../docs/design/README.md#one-way-per-concept-rule-architectural-canon).
