# Sensors, Discrete Controllers & Event Disruptor

All physical sensing, discrete control logic, and nonreplaceable event delivery share **one pipeline**: indexed arbitrary-pair contact observations (`ENGINE-CONTACT-OBSERVATIONS`), in-tick shape-based frame-relative spatial sensors (`ENGINE-SENSOR-VOLUMES`), independent composable signal owners (`SignalNodeId` / `ENGINE-SIGNAL-NODES`), topological `ActivationNetwork` DAG evaluation, committed-state reads (`WorkshopRead`), and the lock-free single-producer/multi-consumer shared-memory `EventRing`. Level states never duplicate onto the Event Ring, and main-thread render loops never diff frames to infer occurrences.

> **Progressive Disclosure Guide:**
> - **Level 1 (§1):** Unified Sensor & Trigger model (`TargetMask` / `TargetSelector`, continuous state vs one-shot occurrence) and independent signal owners.
> - **Level 2 (§2):** Composable `SignalNodeId`s, cause discriminators, N-input logic/threshold/edge/count/rearming-timer/latch rules (`ENGINE-SIGNAL-NODES`).
> - **Level 3 (§3):** Arbitrary-pair indexed contact observers & in-tick shape-based frame-relative spatial sensors.
> - **Level 4 (§4):** Schema-defined SPMC `EventRing`, `PassageSequence` deduplication, cursor isolation & `M01`–`M28` rollback integrity.

Linked authorities: [Architecture & Isolation](architecture-and-isolation.md#2-communication-rings-commands-and-queries), [Physics Core](physics-core-and-soa.md#solver-model), [Animation Engine](animation-and-rendering.md#one-shot-cues-and-ui-bindings).

---

## 1. Unified Sensor, Trigger & Independent Owner Architecture

Every observable follows one strict functional split:
- **Level states** (memory latches, active/inactive supply contacts, timer phases, threshold outputs, optical/acoustic/thermal/fluid levels, residence phases, contact-load phases) live in committed world state and are read via **`WorkshopRead`**.
- **One-shot occurrences** (`Impact`, `Passage`, `ThresholdReached`, `MemoryChanged`, `ContactLoad`, `Captured`, `ElectricalPowered`, `TriggerActivated`, `FiniteWorkReleased`, `IntegrityBroken`, `CoordinateTravelReached`, begin/end touch, acoustic emissions) publish once at physical commit onto **`EventRing`** with capability-named `SimulationEventKind` discriminants (never element-named event kinds).

**Independent Signal Owners & Zero-Footprint Entities:** Signal memory (`Memory`), pulse counting (`PulseCount`), and oscillators declare physical and electrical capabilities separately—never requiring fabricated rigid bodies, colliders, or switched contacts. Zero-physical-footprint logical owners retain their authored transform and presentation while routing activation/supply through installed logical identities. An oscillator may select its exact declared `PowerIn` port or a supply node of its own package, restarting a full interval after effective supply returns.

All spatial sensors and contact triggers filter dynamic candidates identically through declared **`TargetMask` / `TargetSelector`** policies (`AllDynamic`, `NamedBody`, and declared mask layers) in both Free Workshop and puzzles.

---

## 2. Composable Signal Nodes (`SignalNodeId`), Causes & Discrete DAG (`ENGINE-SIGNAL-NODES`)

A package declares capability-named local `SignalNodeId` values (`PulseCount`, `Memory`, `Level`, `Threshold`, `Edge`, `Timer`), primitive node data, internal edges, and public-port bindings resolved atomically to `(logical owner, local node)` pairs (never inferred from array position or first matching kind):

- **Internal & Public Topology (`WorkshopActivationCompiler`):**
  - Pulse inputs admit fan-in; level inputs admit one active driver.
  - A pulse-driven indicator accepts several pulse sources and keeps the first delivered pulse; a level-driven indicator has exactly one source.
  - **Self-Edge & Cycle Rule:** Instantaneous nonmonotone feedback (`Xor`, `Nor`, `Nand`) at any cycle length (including a 1-node self-edge) rejects atomically as `NonmonotoneFeedback` at bundle validation, edit, save load, and Run compile. Monotone self-edges (`And`, `Or`, or a contact self-feeding its `PowerIn`) admit cleanly and settle deterministically from unpowered each tick without powering themselves; cycles broken by a positive-interval oscillator or positive-duration timer admit cleanly.
- **Typed Cause Discriminator:** Activation causes carry either a **Physical** origin (admitted physical source/body/collider) or a **Node** origin (originating oscillator node + logical owner, zero collider/speed, preserved across pulse-count/timer propagation); inconsistent fields reject atomically.
- <a id="threshold-node"></a>**Threshold Node:** Evaluates any declared committed scalar observation across all domains (contact load, coordinate angle/travel, gas pressure/mass rate, liquid depth/flow/volume, acoustic band level, optical irradiance, accumulator, store fraction, consumer grant, temperature, phase fraction) with declared on/off levels or release ratio, optional assert/release hold times in seconds, converted to committed ticks rounding up, and re-arm levels; asserts `Level` / supply contacts and may emit crossing `Pulse`s in-tick. Admission refuses, with a typed reason, a threshold over a contact load whose release hold is below $0.1\text{ s}$, so a resting body that hops, airborne for less than the [Launch](physics-core-and-soa.md#game-grade-envelope) row's $0.1\text{ s}$, never releases it.
- **Edge Node:** Samples electrical inputs or local supply contacts (`Rising`, `Falling`, or `Both`) beside oscillators, emitting at most one repeatable `Pulse` per transition against committed prior state (never at Run start).
- **Timers (`OneShot` Delay & `Rearming` Hold/Interval):**
  - **One-shot `Delay` (`Ready → Counting → Finished`):** Triggers once (`0.1–12 s`, `MathF.Ceiling(seconds * cadence)`), ignoring retriggers until `Reset`.
  - **Rearming & Zero-Duration Timers (`ENGINE-SIGNAL-NODES`):** `Hold` / `Rearming` timers emit elapsed `Activation` cleanly when declared, clear busy-restart attempts while counting, and support zero duration (`0 s`, firing on the first strictly later tick boundary so chains never loop instantaneously within one routing pass).
  - **Periodic Oscillator:** Preserves phase, crossed deadlines, and Pause/Reset semantics independent of render FPS; supply loss cancels coincident deadlines without backlog while restored supply starts a full interval.
- **Saturating Count (`PulseCount`):** Target bounds reside in package declarations (`WholeNumber` in `[1, 2³²)`). Increments saturate (`count = min(count + 1, target)`), emitting `ThresholdReached` once, supporting a `Reset` pulse terminal (resolving boundary count+reset atomically with Reset winning to `0` / `Clear`), and closing downstream electrical contacts without injecting free power.
- **N-Input Boolean & Set/Reset `Memory`:** N-input boolean nodes (`LogicGateOperation`) combine two or more levels atomically (`ENGINE-CAPABILITY-INSTANCES`). `Memory` (`Set`/`Reset`) settles tick-`t` inputs at tick `t + 1` with **`Reset` dominating simultaneous `Set`** regardless of edge order.
- **Contacts (`SignalStateContactControl`):** Supply contacts bind cleanly to `Memory`, timer, threshold (`Asserted`), boolean/level outputs, passive/driven coordinate windows, `Blocked` drive state, or `Choice`-parameter fixed states (`CommittedContactClosed`), plus `ActivatedAfter`/`SuppliedAfter` goal selectors (`(owner, SignalNodeId)`).

---

## 3. Indexed Arbitrary-Pair Contacts & In-Tick Frame-Relative Sensors

### Arbitrary-Pair Contact Observations (`ENGINE-CONTACT-OBSERVATIONS`)
Contact triggers, `ContactWork`, `ContactLoadSensor`, begin/end-touch observers, and `IntegrityObserver` execute uniformly on **any body pair**, meaning the owner may be static or dynamic and the target is dynamic (coordinator ruling, 20 December 2026), via **compiled collider/body index lookups** directly in the tick—eliminating static-side ownership restrictions and $O(\text{rows}\times\text{contacts})$ scans. A target selector admits dynamic bodies only (§1), and two static bodies never form a contact pair, so a static–static thermal link resolves at Run through the spatial query interface (`ENGINE-THERMAL`), not through a contact row:
- **`ContactTrigger` & Repeating Hits:** Approach-speed thresholds, `TargetMask` filters, and minimum cooldown intervals publish `Impact` / `TriggerActivated` once per qualifying arrival. A repeating hit is a `ContactWork` with no store and a `TargetSpeed` of 0: it adds no release row and publishes a Passive `Impact` per qualifying arrival outside its cooldown ([Multi-Domain §1](multi-domain-simulation.md#single-latched-work-capability-contactwork)).
- **`ContactLoadSensor`:** Accumulates direct supporting contact mass inside declared frame-relative region/normal filters, counting each contacting dynamic body once across compound colliders without inferring stacked loads.
- <a id="integrity-measure"></a>**`IntegrityObserver`:** Independent of gas stores (one or more per static/dynamic body), measures the pair's normal impulse as its [fracture-window](constraints-drives-and-transmissions.md#fracture-window) sum, scaled by collider stress concentration ($\ge 1$), against impulse + approach thresholds, publishing one-way `IntegrityBroken` events, of which it is the only publisher, and a typed signal output, one pulse per new occurrence (coordinator ruling, 20 December 2026; a level, where needed, is the committed Broken phase) (re-strikes publish cleanly; persisting contacts do not). It drives effects only through typed signals: a gas outlet or a blast acts on a rupture only through its own declared signal input connected to that output, read by the tick stage at the next tick; no engine path binds an observer directly to an effect. A fracture limit reads the same contact observation as its own declared measure in L8 ([Constraints §5](constraints-drives-and-transmissions.md#load-fracture)), never the observer's signal.
- **Begin / End Touch & `CoordinateTravel`:** Emits transition occurrences for thermal link formation/surface treatments (`ENGINE-THERMAL`, `ENGINE-SURFACE-STATE`) and first acceptance of target coordinate travel (`CoordinateTravelReached`).

### In-Tick Shape-Based Frame-Relative Spatial Sensors (`ENGINE-SENSOR-VOLUMES`)
Packages declare lists of named sensors and guides anchored to any static or dynamic frame body (`ENGINE-CAPABILITY-INSTANCES`), evaluated **inside the physics tick** using velocities and approach directions **measured relative to the sensor frame's velocity at the sample point** (never world-absolute speeds or host post-tick helpers):
- **Residence Capture Sensor:** Evaluates occupancy via the batched Quad-BVH region query under closed `ShapeOverlap` or `CentreInVolume` modes across every substep endpoint (`ResidenceRead` exposes phase `Outside`/`Dwelling`/`Qualified` + last qualification tick). <a id="capture-admission"></a>Admission refuses, with a typed reason, a capture margin below $1/64\text{ m}$ and a capture speed limit below $1.125\text{ m/s}$: the margin exceeds the Launch rise ($12.3\text{ mm}$) and Creep ($10\text{ mm}$) bounds, and the speed limit lies above the largest unpaid speed the envelope lets a resting body take, Launch's $\sqrt{2 \times 16\text{ m/s}^2 \times (1/64)\text{ m}} = 0.707\text{ m/s}$ at the $16\text{ m/s}^2$ gravity maximum ([Physics Core §7](physics-core-and-soa.md#game-grade-envelope)), so no hop the envelope allows lifts a body resting in the volume over its limit (failure: a ball at rest in a basket that never qualifies, or loses its qualification, because a solver hop reset its dwell).
  - **Capture Target Selection:** A named target selects an exact body ID or `interaction_target`, the puzzle's declared interaction body; unsupported names reject with the typed unknown-target refusal. A Captured goal stays installed; it registers a wake and can be satisfied only when its exact selected capture sensor is installed, that sensor's frame body is the goal's target and the goal's body is an admitted target of that sensor. Goal wake then admits non-signal records whose source is that frame body.
- **Aperture Passage Sensor:** Tests swept sub-tick aperture crossings against owned collider planes with optional frame-relative minimum crossing speed; positive monotonic `PassageSequence` orders distinct body crossings while committed cursors reject stale, gapped, or reversed replays (`Reset` clears).
- **Orientation Tilt Sensor:** Evaluates $|\langle\mathbf{q}, \mathbf{q}_0\rangle| \le \cos(\theta/2)$ on base or explicit child bodies at every substep endpoint against reference pose $\mathbf{q}_0$.
- **Domain Threshold Gauges:** Fluid pressure/flow/level, temperature, optical irradiance, acoustic intensity, and radiation rate/dose sensors use identical continuous threshold/hysteresis admission.

---

## 4. Schema-Defined SPMC Event Disruptor & Rollback Semantics

- **Schema Layout & Zero-Copy Shared Access (`ENGINE-WIRE-ABI`, `ENGINE-WASM-THREADS`):** Header (`Capacity`, `SlotBytes`, `Epoch`, `WriteSequence`) and `SimulationEventRecord` slots are defined as fixed FlatBuffers `struct`s in `schemas/workshop_wire.fbs` and stored in shared WASM linear memory written in place by C#. All reads/writes use whole-word atomic seqlocks (`EventRingMemory`).
- **Geometric Growth & Consumer Isolation:** Starts at `32` slots (`EventRingBuffer.DefaultCapacity`), doubling cleanly ahead of joint world/event commit at the `75%` prospective-demand watermark (`0.5 s` retention horizon + pending batch). Each consumer (`AnimationWorker`, `Audio`, `UI`) advances its own cursor and counts lapped gaps independently without ever blocking or stalling physics (`ENGINE-ONE-WAY-INSTALL`).
- **Epoch & Rollback Integrity:** Storage reserves complete before commit (`PreparePhysicalCommit`). Failed precommits restore every enrolled mutation family (`M01`–`M28`) and publish zero spurious occurrences; `Reset`/`Load` advance epoch and reset cursors cleanly.
