# Working documentation

Start with [TODO](../TODO.md) for the current outcome, blocker and next acceptance check, then [AGENTS](../AGENTS.md) for how to work. The [design documentation index](design/README.md) organizes every core system, game, physics, animation, rendering, and visual concept into one authoritative document per concept, paired with the current programme below. Every other current document is navigation, element behaviour, content or research that defers to them. Archives are provenance, never missing requirements or another execution queue.

## Design authorities

| Authority | What it fixes |
| --- | --- |
| [System Architecture & Isolation](design/architecture-and-isolation.md) | Tri-Graph parallel workers, Balanced Coupling (`coupling.dev`), `elements/<Name>/` package isolation, lock-free rings, and forward-only canon |
| [Physics Core & SoA Execution](design/physics-core-and-soa.md) | Canonical IEEE-754 f32 game values, dedicated WASM SIMD128 physics solver, ABI/SoA layouts, generic capability inventory, and the game-grade envelope |
| [Worker Transport & Lifecycle](design/worker-transport-and-lifecycle.md) | Ownership of the physics worker, clock master, animation worker and main-thread renderer; wire framing, lifecycle, clocks and rational scheduling |
| [Delivery workflow](delivery-workflow.md) | Standing requirements REQ-01–14, playable-first precedence, paired independent review, stage gates and the release checklist |
| [Current programme](planning/invest/vertical-delivery.md#current-programme--repairs-the-engine-programme-every-element-then-browsers) | The one order of work: repairs, the engine programme, every element in teaching order, then browsers |

## Supporting design & planning documents

| Need | Document |
| --- | --- |
| Complete Design Index & One-Way-Per-Concept Canon | [Design Index](design/README.md) |
| Game loop, build/run commands and repository entry | [README](../README.md) |
| Approved palette, form, lighting, motion and mechanism presentation | [Visual & UX Design](design/visual-and-ux-design.md) |
| Physics → animation → renderer data flow: `AnimationBatch`, `WorkshopAnimationWire`, GPU instanced batches | [Animation & Rendering](design/animation-and-rendering.md) |
| Controllers, sensors and presentation events (Delay, Hold timer, Clock, Counter, Latch, Basket, detectors) | [Sensors, Controllers & Events](design/sensors-controllers-and-events.md) |
| Release performance checklist and measurement protocol (P0-034) | [Performance & Qualification](design/performance-and-qualification.md) |
| Forgiving/Balanced/Precise profiles and bounded author assistance | [Difficulty & Assistance](design/difficulty-and-assistance.md) |
| Generic contact/constraint geometry | [Hollow SDF Geometry](design/hollow-sdf-geometry.md), [Constraints, Drives & Transmissions](design/constraints-drives-and-transmissions.md) |
| How the general engines compile and execute each element package | [Element Packages](design/element-packages-and-bundles.md), [Scene Graph & Compilation](design/scene-graph-and-compilation.md), [Source Composition Map](planning/general-engine-element-map.md), [Capability Requirements](general-physics-capability-audit.md) |
| Every stable requirement, named element/mode and teaching outcome | [Requirements](planning/requirements.md) |
| One bounded executable scope and genuine prerequisites | [INVEST index](planning/invest-index.md), [Named Elements](planning/invest/named-elements.md), [Roadmap](planning/invest/vertical-delivery.md) |

## Element models

Named element models state what a part does for the player as declaration data over the generic capability families: [springboard, drives, transmissions, ropes, and compliant membranes](design/constraints-drives-and-transmissions.md), and [electrical stores, airflow, rotary capture, sealed gas, optics, acoustics, thermal, and radiation](design/multi-domain-simulation.md). Unresolved model decisions stay with their named owner before dependent implementation. No second physics path, old format or prototype is a supported alternative.

## Research

The [TIM research dossier](research.md) preserves reference observations and fidelity questions. [Component](component-research.md), [thermal](thermal-component-research.md), [radiation](radiation-component-research.md) and [gap research](physics-puzzle-gap-audit.md) retain candidate descriptions and source limitations. Adopted behaviour lives in current named requirements; research priority labels and example campaign slots are proposals, not execution order. Difficulty is Forgiving/Balanced/Precise and the target is 150 progressively taught levels plus unlimited free play.

## Tools and records

Tool READMEs document their actual commands and limitations: [Coverage](../tools/Coverage/README.md), [Ownership](../tools/Ownership/README.md), [WireContract](../tools/WireContract/README.md), [LifecycleContract](../tools/LifecycleContract/README.md), [TraceAllocations](../tools/TraceAllocations/README.md), [Anvil](../tools/anvil/README.md). Historical captures and frozen fixtures never qualify the current WASM SIMD runtime.

[Coverage records](coverage/README.md) track source/consumer membership and proof state. Each slice keeps its exact failures, commands, identities and independent review in its own record under `docs/verification/`; TODO keeps only the working brief.

## Historical material

Historical verification captures, reference inputs, logs and measured artifacts retain their original scope and identities as evidence. They are not part of the current design reading path and are never supported current input. Git history is the archive of deleted documents and code; the working tree is not.
