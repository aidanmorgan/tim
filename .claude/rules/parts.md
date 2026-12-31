---
paths:
  - "**/elements/*/*.cs"
  - "**/elements/*/*.tscn"
  - "**/elements/*/*.csproj"
  - "**/elements/*/*.obj"
  - "**/elements/*/icon.svg"
---

# Puzzle parts

**A part is data**
- Declare bodies, joints, ports, sensors, parameters and picture bindings. Put no physics, callback or per-tick code in the package.
- If the part needs something the engine cannot do, stop and report the missing capability. It becomes an engine slice first. Do not imitate it inside the part.
- Reference only `CuriousContraptions.Abstractions` and the domain abstractions the part uses.
- Name both bodies of every joint, and both frames.
- Bind each port, sensor and picture property to a named body, joint or coordinate of this part.

**The scene file holds the shape**
- One unit is one metre and +Y is up. Shapes and positions come from the `.tscn`; do not build a mesh or a table of coordinates in C#.
- What looks solid is solid, with its real shape. Give an art-only solid a collider. A pipe, ring or funnel gets a hollow proxy with a wall thickness, not a ring of boxes.
- Seams, printed marks and other surface decoration are flush (within 0.5 mm) and have no collider. A raised feature that the design calls physical is solid.
- Put `col_*` proxies directly under the scene root or under the moving `Visual…` branch, with no `Collision/` group. No solid is thinner than 1/256 m.
- Put each `Loc_Port_<Id>` directly under the body that owns it, so that a rope or belt follows the part when it moves.

**Looks**
- Compare the outline with the real object, in the angled 3D view ([rule](../../docs/design/visual-and-ux-design.md#real-object)).
- Matte surfaces: metallic 0, roughness 0.48, colours from the [palette](../../docs/design/visual-and-ux-design.md). Gold accents may be metallic.
- A cue with a "not enough" or "blocked" state goes slate, ochre, green; cyan means a drive is working. A cue that is only off or on goes slate to gold.
- Show every signal by shape, position or movement as well as by colour.

**Movement**
- A piece that touches other things moves with its committed body. Do not animate it.
- Everything else moves through a declared binding: its source, the mapping, the curve and the target property. One property has one writer.
- A part with a spring-returned blade closes in every orientation: declare its rest position.

**Words**
- Names of ports and settings are plain words for what they do for the player ("Power in", "Time between pulses"), with the unit. Never show an identifier.

**A new part also needs**
- one line in `CuriousContraptions.slnx` and, if it has parameters, its row in `PackageRuntimeParityTests.Parameters`. Add it to no other list of parts;
- a scenario with the parts it is meant to work with, in the same slice;
- the [registration check](../../docs/delivery-workflow.md#new-package-registration-check). A new test class that walks the whole catalogue joins that check's filter.

**Copy these**
- [PoolPocket](../../elements/PoolPocket): a part that stands still, with a sensor and a two-state cue.
- [Windmill](../../elements/Windmill): a moving part, with a hinge, proxies under the rotor and a port.
- [ElectricalXor](../../elements/ElectricalXor): a logic part.

More: [packages](../../docs/design/element-packages-and-bundles.md), [hollow shapes](../../docs/design/hollow-sdf-geometry.md), [animation](../../docs/design/animation-and-rendering.md).
