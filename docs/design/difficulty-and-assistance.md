# Difficulty Profiles & Bounded Assistance

Difficulty uses enum-typed **Forgiving**, **Balanced**, and **Precise** profiles declared per puzzle/instance and resolved once at Compile-at-Run inside the single generic WASM Threads + SIMD128 `f32` solver ([Physics Core](physics-core-and-soa.md#compilation-model)). One solver, one multi-condition goal evaluator (`WorkshopGoalEvaluator`), and one physical timeline (`60/120/240 Hz` commits over `480 Hz` substeps; default `120 Hz`) govern all profiles; changing difficulty requires **Reset**.

> **Progressive Disclosure Guide:**
> - **Level 1 (§1):** Single-solver profile invariants.
> - **Level 2 (§2):** Bounded Run-start quintic placement blending (`blend_seconds`) and spatial `ForceRegion` / `PlanarGuide` receiver guides.
> - **Level 3 (§3):** Acceptance & out-of-window controls.

---

## 1. Profile Invariants

- **Data-Driven Parameters Only:** Profiles scale declared secondary tolerances and optional `ForceRegion` / `PlanarGuide` parameters (`Forgiving` widens admissible placement windows/receiver guides; `Balanced` uses standard margins; `Precise` disables placement correction and artificial guidance). Profiles never switch solvers, alter gravity/fixed ticks, inject free energy, or fake goal predicates.
- **One-Way Ownership:** Assistance updates execute strictly on the Simulation worker during Run initialization/substep forces; UI hints, animations, or rendering never teleport parts or nudge colliders directly.

---

## 2. Placement Blending & Receiver Guidance

- **Author-Declared One-Shot Blend (Not a Manual Nudge Tool):** Movable static parts may declare target slots, `position_window`, `rotation_window`, `max_position_correction`, `max_rotation_correction`, and `blend_seconds` ($\ge 0.1\text{ s}$; `0` on `Precise`) in canonical `f32`. Dynamic and fixed parts never receive placement blends.
- **Single Quintic Transition (`6t⁵ − 15t⁴ + 10t³`):** Matched 1-to-1 against unoccupied same-kind target slots from the player's initial placement at `Run`; artwork and collider poses move together cleanly without accumulation across ticks or `Reset`. Out-of-window or missing-curve placements remain untouched.
- **Spatial Receiver Guides (`PlanarGuide` / `ForceRegion`):** Bounded `guide_acceleration` (`<= 12 m/s²` inside the `<= 16 m/s²` combined field and `<= 64 m/s²` body bounds) acts strictly as a spatial acceleration force during capture approach, while `capture_margin`, `capture_speed`, `capture_dwell`, and surface friction keep exact SI declarations.

---

## 3. Verification Controls

Test every profile against: smooth bounded quintic blending, untouched out-of-window controls, strict zero correction under `Precise`, alternative valid solutions, multi-condition goal satisfaction, bit-exact `Reset`, and deterministic version-free `Save`/`Load` (`schemas/workshop_wire.fbs`).
