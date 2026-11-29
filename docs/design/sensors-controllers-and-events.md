# Sensors, Discrete Controllers & Event Disruptor

All physical sensing, discrete control logic, and nonreplaceable event delivery share **one pipeline**: WASM substep-endpoint predicates (`TargetSelector`), independent composable signal owners (`SignalNodeId`), topological `ActivationNetwork` DAG evaluation, reusable C# tick-boundary controllers, committed-state reads (`WorkshopRead`), and the lock-free single-producer/multi-consumer `SharedArrayBuffer` `EventRing`. Level states never duplicate onto the Event Ring, and main-thread render loops never diff frames to infer occurrences.

> **Progressive Disclosure Guide:**
> - **Level 1 (§1):** Unified Sensor & Trigger model (`TargetSelector`, continuous state vs one-shot occurrence) and independent signal owners.
> - **Level 2 (§2):** Composable `SignalNodeId`s, cause discriminators, & reusable tick-boundary timers/logic (`Delay`, `HoldTimer`, `Clock`, `Counter`, `Latch`, `OpticalLogic`).
> - **Level 3 (§3):** Continuous spatial sensors (`Residence`, `AperturePassage`, `OrientationTilt`, `ContactLoad`, `IntegrityObserver`, `CoordinateTravel`).
> - **Level 4 (§4):** SPMC `EventRing` (`64 B` header & `SimulationEventKind` `1–11` record layout), `PassageSequence` deduplication, cursor isolation & rollback integrity.

Linked authorities: [Architecture & Isolation](architecture-and-isolation.md#2-communication-rings-commands-and-queries), [Physics Core](physics-core-and-soa.md#solver-model), [Animation Engine](animation-and-rendering.md#one-shot-cues-and-ui-bindings).

---

## 1. Unified Sensor, Trigger & Independent Owner Architecture

Every observable follows one strict functional split:
- **Level states** (`Latch` memory, active/inactive switches, timer phases, optical thresholds, residence phase, contact-load phase) live in committed world state and are read via **`WorkshopRead`**.
- **One-shot occurrences** (`Impact = 1`, `Passage = 2`, `ThresholdReached = 3`, `MemoryChanged = 4`, `ContactLoad = 5`, `Captured = 6`, `ElectricalPowered = 7`, `TriggerActivated = 8`, `FiniteWorkReleased = 9`, `IntegrityBroken = 10`, `CoordinateTravelReached = 11`) publish once at physical commit onto **`EventRing`** with capability-named `SimulationEventKind` discriminants (never element-named event kinds).

**Independent Signal Owners & Zero-Footprint Entities:** Signal memory, pulse counting, and oscillators declare physical and electrical capabilities separately—never requiring fabricated rigid bodies, colliders, or switched contacts. Zero-physical-footprint logical owners retain their authored transform and presentation while routing activation/supply through installed logical identities. An oscillator selects its exact declared `PowerIn` port and restarts a full interval after effective supply returns (unconnected ports stay unpowered even if siblings are supplied).

All spatial sensors and contact triggers filter dynamic candidates identically through explicit **`TargetSelector`** policies (`AllDynamic`, `AllPayloads`, `NamedBody`) in both Free Workshop and puzzles.

---

## 2. Composable Signal Nodes (`SignalNodeId`), Causes & Discrete DAG

A package declares typed local `SignalNodeId` values, primitive node data, internal edges, and public-port bindings resolved atomically to `(logical owner, local node)` pairs (never inferred from array position or first matching kind):
- **Internal & Public Topology (`WorkshopActivationCompiler`):** Pulse inputs admit fan-in; level inputs admit a `Pulse` source but at most one active driver; instantaneous cycles reject atomically unless broken by a positive-duration timer (finite delayed feedback requires an explicit seed).
- **Typed Cause Discriminator:** Activation causes carry either a **Physical** origin (admitted physical source/body/collider) or a **Node** origin (originating oscillator node + logical owner, zero collider/speed, preserved across counter/timer propagation); inconsistent fields reject atomically.
- **Delay (one-shot):** `Ready → Counting → Finished`; triggers once, ignoring retriggers until `Reset`. Duration (`0.1–12 s`, default `1 s`) rounds via `MathF.Ceiling(seconds * cadence)` in canonical `f32`. Emits before physics upon completion.
- **Hold Timer:** Rearms cleanly before networks on completion without emitting an elapsed activation; busy triggers never restart active deadlines.
- **Periodic Clock:** Preserves phase, crossed deadlines, and Pause/Reset semantics independent of render FPS. Supply loss cancels coincident deadlines without backlog; restored supply starts a full interval retaining counter history.
- **Counter:** Target bounds reside in package declarations (`WholeNumber` in `[1, 2³²)`). Increments saturate (`uint.MaxValue` cap), emitting `ThresholdReached` once and closing downstream electrical conductivity without injecting free power; `Reset` restores `0`.
- **Set/Reset Latch:** Tick-`t` inputs settle at tick `t + 1`. **`Reset` dominates simultaneous `Set`** regardless of edge order. State snapshots preserve adjacent-tick buckets cleanly across rollbacks.
- **Optical Logic & Threshold Nodes:** Independently hysteretic scalar threshold nodes (`strength >= threshold` on, `< ratio * threshold` off) feed logic gates and supply relays at tick boundaries; occlusion or supply loss never fabricates false positives.
- **Ordered-Events Goals (`ActivatedAfter`):** Declare exact source and target local selectors beside typed owners (refusing missing selectors or identical source/target pairs).

---

## 3. Continuous Spatial Sensors & Threshold Gauges

*(Target in-tick/shape-based sensing under `ENGINE-SENSOR-VOLUMES` and arbitrary-pair contact triggers under `ENGINE-CONTACT-OBSERVATIONS` are tracked in [Architecture & Isolation](architecture-and-isolation.md#current-status).)*

- **Residence Capture Sensor (`ResidenceSensor`, `96 B`):** Declares open local carrier bounds, `speedLimit`, integer tick dwell, and `TargetSelector`. Latches `Captured` (`CaptureLatchPhase.Latched`) once upon unbroken continuous dwell (`ResidenceRead`); excessive speed, brief pass-throughs, or disabled sensing reset dwell cleanly.
- **Aperture Passage Sensor (`AperturePassage`):** Tests owned collider aperture planes across substeps, preserving arming/rearming and emitting every distinct body passage separately from activation latches. Per-sensor positive monotonic `PassageSequence` orders contiguous occurrences; committed cursors deduplicate identical replays while refusing gapped, stale, reversed, or future sequences atomically (`Reset` clears sequence/cursor).
- **Orientation Tilt Sensor (`OrientationSensor`, `64 B`):** Supports base or explicit child bodies; stores construction reference orientation (`+16`) and half-angle cosine threshold; tests $|\langle\mathbf{q}, \mathbf{q}_0\rangle| \le \cos(\theta/2)$ at **every substep endpoint**, latching sticky trigger state.
- **Contact-Load Sensor (`ContactLoadSensor`, `64 B`):** Accumulates direct supporting contact mass on declared static-frame region/normal filters per `TargetSelector` (`ContactLoadPhase`), counting each contacting dynamic body once across compound colliders without inferring stacked loads.
- **Integrity & Travel Observers (`IntegrityObserver 64 B`, `CoordinateTravel 32 B`):** Emit `IntegrityBroken` upon non-pierced rupture threshold exceedance and `CoordinateTravelReached` upon first acceptance of target revolute travel radians.
- **Domain Threshold Gauges:** Fluid pressure/flow/level, temperature, optical irradiance, acoustic intensity, and radiation rate/dose sensors use the same continuous threshold/hysteresis admission model.

---

## 4. Event Disruptor (`EventRingBuffer`) & Rollback Semantics

- **Binary Layout (`64 B` Header + `64 B` `SimulationEventRecord` Slots):**
  - **Header (`64 B`):** `Capacity U32` (+0), `SlotBytes U32` (+4 = `64`), `Epoch U64` (+8), `WriteSequence U64` (+16, written after slots), zero pad `24..63`.
  - **Slot (`64 B`):** `Sequence U64` (+0, seqlock tail write), `Tick U64` (+8), `Kind U32` (+16), `Domain U32` (+20), `Source U64` (+24), `Other U64` (+32), `Ordinal U32` (+40), `Phase f32` (+44), `Magnitude f32` (+48), `Count U32` (+52), `Level U32` (+56), `Reserved=0` (+60).
- **Geometric Growth & Consumer Isolation:** Starts at `32` slots (`EventRingBuffer.DefaultCapacity`), doubling cleanly before joint world/event commit at the 75% prospective-demand watermark (`0.5 s` retention horizon + pending batch). Each consumer (`AnimationWorker`, `Audio`, `UI`) maintains its own cursor without blocking simulation.
- **Epoch & Rollback Integrity:** Storage reserves complete before commit (`PreparePhysicalCommit`). Failed ticks/precommits restore every enrolled mutation family (`M01`–`M28`) and publish zero spurious occurrences; `Reset`/`Load` advance epoch and reset cursors cleanly.
