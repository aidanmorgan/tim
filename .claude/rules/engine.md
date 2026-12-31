---
paths:
  - "**/CuriousContraptions.Simulation/**/*.cs"
  - "**/CuriousContraptions.Core/**/*.cs"
  - "**/CuriousContraptions.Animation*/**/*.cs"
  - "**/CuriousContraptions.Abstractions*/**/*.cs"
  - "**/CuriousContraptions.Bundle/**/*.cs"
  - "**/engine/**/*.cs"
  - "**/tools/BundleElements/*.cs"
  - "**/schemas/*.fbs"
---

# Engine code

**Laws and data**
- Write a general law that takes its numbers from declared data. When one scene behaves wrongly, fix the law or the part's data, and make the scene a test. Add no branch for one interaction.
- A product's size, target or recipe in shared code is a part assumption too, even under a general name.
- Name the exact body, joint, port or store through its declared local handle. Do not take the first match or infer a hinge from a body's position in a list.
- A missing physical process is a new general capability. Do not imitate it with a special case, and build nothing that no part needs yet.

**One way for each thing**
- Before adding a mechanism, find its row in the [one-way table](../../docs/design/README.md#one-way-per-concept-rule-architectural-canon) and use that mechanism.
- Bodies move only through joint, drive and contact rows, field accelerations and impulses. Do not set a velocity or a position to get an effect.
- When you replace a path, delete the old one in the same change.

**Layers and data flow**
- Find the layer you are in ([L0 to L8](../../docs/design/architecture-and-isolation.md#engine-layer-model)). Read and write only the tables named for it, and call no other layer.
- Data goes from physics to animation to the picture, never back. Physics keeps its fixed tick at any drawing rate, waits for neither, and does not fail because of them.
- Change state with a typed command through `WorkshopCommandRouter`. What happens once goes on the event ring. What lasts (a level, a latch, a timer) is read as state.
- A value the player tunes during a Run uses `ParameterRunEdit.RunControl`, not a new command for one part.

**Numbers and storage**
- Game values are `float`. Time is an integer tick count with a small `float` phase. Use `double` only in an adapter to something outside the game that needs it.
- A leftover solver error is clamped or carried on. It never stops the tick.
- Add no fixed limit on bodies, rows or events. Reserve a common starting size and grow it by a factor when it is three quarters full.
- Add no allocation and no copy of the whole world to the path that runs every tick.
- Key lasting state (sleep, warm start, handles) by declaration, not by array slot.

**Boundaries**
- Declare a new record that crosses a worker or goes into a save in `schemas/workshop_wire.fbs`. Add no new hand-written offset or mirror.
- Keep closed sets as enums and identities as typed IDs. Turn text into them only where a file, a message or the page comes in, and refuse an unknown value there.
- Check the whole input before installing any of it. Refuse what is wrong with a typed reason and leave the present world unchanged. Do not fill in a default.
- Slowness is never an error: no time limit may end a run, a start or a session.
- Reset installs the authored machine into a fresh engine. Do not write code that clears old state by hand.

**Copy these**
- [AirflowStep.cs](../../CuriousContraptions.Simulation/Rows/AirflowStep.cs): a law as small static functions, with units and the design section in the comments.
- [RowSourceIntake.cs](../../CuriousContraptions.Simulation/Rows/RowSourceIntake.cs): typed steps and an order that does not depend on slots.
- [ServoCommands.cs](../../CuriousContraptions.Simulation/Rows/ServoCommands.cs): a new drive built on the shared joint rows.

More: [physics core](../../docs/design/physics-core-and-soa.md), [workers and lifecycle](../../docs/design/worker-transport-and-lifecycle.md), [element-free design](../../_bmad/custom/element-free-engine-design.md).
