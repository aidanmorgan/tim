# Worker Execution, Wire Protocol, Clocks & Lifecycle

This document unifies **execution ownership, version-free wire framing, demand-grown lease pools, host lifecycle & transaction atomicity, `WorkshopTickLoop` bounded scheduling, and the single master session clock (`clock-master.js` / `PhysicalTime`)** across parallel Web Workers.

> **Progressive Disclosure Guide:**
> - **Level 1 (§1):** Parallel execution ownership (`Browser`, `Simulation`, `clock-master.js`, `Animation`).
> - **Level 2 (§2–§3):** Version-free binary wire admission, `WorkshopCommandRouter`, and demand-grown lease/credit storage.
> - **Level 3 (§4):** Host lifecycle state machine (`Building`/`Running`/`Paused`/`Completed`/`Faulted`), Schedule Commit rules, and `M01`–`M28` atomic transactions.
> - **Level 4 (§5–§7):** Single master clock derivation, `PhysicalTime` / exact `nq/p` rational pulses, `WorkshopPoseRing`, and binary clock/schedule/motion wire tables.

Linked authorities: [Architecture & Isolation](architecture-and-isolation.md), [Physics Core](physics-core-and-soa.md), [Animation Engine](animation-and-rendering.md).

---

<a id="ownership-and-assemblies"></a>
## 1. Parallel Context Ownership & Single-Writer Rules

- **Main Thread:** Construction edits, bundle loading (`PartRegistry`), compilation, `WorkshopCommandRouter`, display interpolation, and GPU submission.
- **Simulation Worker (`CuriousContraptions.Simulation`, 480 Hz substeps at 60/120/240 Hz commits):** Commands, discrete controllers, physics core, `WorkshopRead`, and SPMC `EventRing` / `WorkshopPoseRing` publication.
- **Clock Master Context (`clock-master.js`):** Spawned and owned by Simulation; answers `ClockProbe` exchanges on the session `SharedArrayBuffer` clock ring without stalling solver ticks.
- **Animation Worker (`CuriousContraptions.Animation.Worker`, 60 Hz):** Cosmetic bindings reading `WorkshopRead` and `EventRing`.

Zero Godot instances or heap objects cross worker boundaries; every mutable field/buffer has **strictly one writer**.

---

<a id="wire-and-admission"></a>
## 2. Wire Protocol & Boundary Admission

- **Scalar & Text Rules:** Little-endian integers (`U8`/`U16`/`U32`/`U64`, `I64`), `0`/`1` booleans, explicit enums, finite `f32` payloads (`BigInt`/`DataView` in JS). Diagnostic `U64` is 16 lowercase hex digits; sessions are 32 hex digits; `I64` decimals omit `+`/leading zeroes/`-0`; UTF-8 strings are NUL-free $\le 4096\text{ B}$.
- **Zero-Version Structural Validation:** Every envelope identifies kind, length, roles, leg, session, generation, sequence, commit tick/revision, topology revision, and `BufferId`. Codecs validate checked widths, FlatBuffers verifiers (`schemas/workshop_wire.fbs`, `workshop_authoring.fbs`), zero reserved padding, defined enums, and valid identities **before** state mutation—with **zero version fields**.
- **Ordered Egress & Admission:** A command's terminal result reserves its egress position when formed, becoming visible behind earlier queued physical Reads waiting for drainage (a `Faulted` / authority writer follows earlier Reads; phase-only refusals may precede them). Browser ingress pins the installed schedule/scene under the active lease before cursor/history preparation; valid retired reads complete only their own lease without altering installed state.
- **Request Ordering `(generation, sequence, target, requiredRevision, dependencySequence, exactTick, payload)`:**
  - Duplicate pending/terminal IDs preserve original outcomes; conflicting duplicates, gaps, stale generations, or exhaustion reject explicitly.
  - `ExactTick` requires $\text{committedTick} < T \le \text{committedTick} + 1200$ without rescheduling or blocking due controls.
  - `DependencySequence` waits on lower same-generation `Applied` results, yielding `DependencyFailed` on failure/cancellation.
  - **In-Run Control Tuning (One Mechanism):** All live parameter edits route through `ConfigureRunControl(owner, id, typedValue)` matching `RunControlRow` bounds (`RunControlLane`).

---

<a id="reliable-storage-and-leases"></a>
## 3. Demand-Grown Storage, Leases & Credits

- **Demand-Grown Capacity:** Transport lease pools, requests, results, queries, occurrences, and animation batches start at defaults and grow geometrically at 75% watermarks with category isolation (data and control pools never borrow across categories).
- **Lease Ledger & Credit Return:** Tracks `(edge, session, nonreused BufferId, sequence, bytes, category, phase)`. Recipients return exact `Credit` allocations (zero padding, no reverse-edge credit). Pending returns process ahead of new sends; reliable result/event capacity reserves **before** tick commit. Arrival/byte retrieval never frees a lease early—C# admission of the complete identity/cursor releases capacity.

---

<a id="lifecycle-and-atomicity"></a>
## 4. Host Lifecycle State Machine & Atomicity

Host modes: `Building`, `Running`, `Paused`, `Completed`, `Faulted` (Session: `Starting`, `Ready`, `Recovering`, `Renewing`, `Disposed`, `Unsupported`; Transitions: `Idle`, `Preparing`, `Committing`, `AwaitingRecipients`). Startup begins at generation `1`, revision `0`, tick `0`.

| Command | Building | Running | Paused | Completed | Faulted |
| :--- | :--- | :--- | :--- | :--- | :--- |
| `ReplaceConstruction` | Apply | Rebuild candidate | Rebuild candidate | Rebuild candidate | Recovery only |
| `Create`/`Replace`/`Remove`/`Connect`/`Disconnect` | Apply | Reject | Reject | Reject | Reject |
| `Binary`/`Scalar`/`ConfigureRunControl`/`Pulse` | Reject | Apply at tick | Queue Step/Resume | Reject | Reject |
| `Run` | → Running | Reject | Reject | Reject | Reject |
| `Pause` / `Resume` | Reject | `Pause` → Paused | `Resume` → Running | Reject | Reject |
| `Step` (one tick) | Reject | Reject | → Paused/Completed | Reject | Reject |
| `Reset` | → Building | → Building | → Building | → Building | Recovery only |
| `Save` | Apply | Reject | Reject | Reject | Reject |
| `Cancel` | Apply | Apply | Apply | Apply | Safe coord only |

### Schedule Commit & `M01`–`M28` Atomic Transactions
- **Schedule Commit Sovereignty:** Matching `Commit` is the sole writer of installed topology and construction. Command-owned `Prepare` carries an `Acknowledgement` seed (nonzero command sequence, zero publication); autonomous `Completed` carries `AutonomousEndpoint` (`0`/`0`), followed after `Applied` + `Presented` by the worker's distinct-publication Completed `Read`. `Step` prepares either `Paused` or `Completed` preserving the `Step Presented` barrier.
- **Rollback Families (`M01`–`M28`):** Precommit failure rolls back all enrolled families (`Authoring M01–M07`, `Simulation M08–M17`, `Transport M18–M21`, `Presentation M22–M28`) cleanly; postcommit recipient failures surface `Indeterminate` recovery rather than corrupting committed physics.

---

<a id="clocks-histories-and-performance"></a>
## 5. Master Clock, `PhysicalTime` & Rational Scheduling

- **Single Master Clock (`clock-master.js`):** Initialized once from Simulation's monotonic native clock; runs continuously across `Building`/`Paused`/`Completed` without resetting on `Run`/`Reset`.
- **`PhysicalTime` & Whole-Substep Motion (`80 B`):** `u64` 480 Hz ordinal + `f32` phase in $[-2048, 2048)$. Fractional queries evaluate linear COM displacement and world quaternion increments from committed integrated velocities (`80 B` substep record: `owner U64` +0, start/end ordinals +8/12, COM cell +16, rem +28, start rot +40, vel +56, ang vel +68), with committed pose history owning the final endpoint and never extrapolating later relaxed velocities backward.
- **Startup, Periodic Derivation & Late Renewal:** Simulation performs bounded `Atomics.wait` (`<= 2 ms` per wait) for `16` narrow startup exchanges (500 attempts max within `5 s`) and every `100 ms` derivation check (`<= 0.1 ms` slews at `50 ppm`). `Browser` and `Animation` wait asynchronously (`Atomics.waitAsync`) across 8-probe mappings (`250 ms` refresh, `500 ms` expiry, `[w2-b3-2q, w1-b0+2q]` + `500 ppm`). Unpolled event-loop pauses enter `Renewing`, permitting late renewal within `2,000,000 ns` mapped width (emitting one `CCGPU_CLOCK_RENEWED_LATE`) or recalibrating on `StallPastMappedWidth` / `MappingLifetime` (`CCGPU_CLOCK_RECALIBRATED`, `CCGPU_CLOCK_REPLY_REJECTED`).
- **Exact Rational Pulses (`nq/p`) & `WorkshopTickLoop`:** Pulse $n$ fires at due ordinal $\lfloor ep/(10^9 q)\rfloor$ without cumulative rounding drift. Simulation runs at most **4 whole ticks per turn** and yields via `MessageChannel` (never timer clamps); `> 100 ms` debt halts with `Capacity`; reliable stall `> 500 ms` faults cleanly; hidden tabs auto-`Pause`. Active defaults: **120 Hz** Simulation (`4 × 480 Hz` substeps, 30 s Workshop run limit = `3600` commits), **60 Hz** Animation, and **60 Hz** Presentation (`60/120/240 Hz` sim and `30/60/90/120 Hz` anim configurable in `Building` via `ConfigureCadence`).

---

<a id="history-capacity-and-unchanged-ceilings"></a>
## 6. Lock-Free `SharedArrayBuffer` Pose & Clock Rings

### Multi-Buffered Pose Ring (`WorkshopPoseRing`)
Atomic seqlock slots × (`16 B` sequence/timestamp header + `dynamicCapacity × 64 B PoseRingBody`: `px/py/pz`, `qx/qy/qz/qw`, `vx/vy/vz`, `flags`, `GpuBodyId` at `+48`):
1. **Writer (Simulation):** `Atomics.store` odd sequence `2k+1` → write `f32` vectors → `Atomics.store` even sequence `2k+2`.
2. **Reader (Renderer, `ENGINE-WIRE-ABI` / `ENGINE-WASM-THREADS` target):** Samples bracketing committed slots at `16,666,667 ns` display delay (retrying on odd/changed sequences with zero allocation), interpolating linearly in position and via shortest-arc Slerp; missing brackets hold the prior coherent frame without extrapolation.

---

## 7. Binary Clock & Schedule Wire Layouts (Version-Free)

- **Settings (`32 B`):** `SimulationCadence U32` (0), `PhysicalStepProfile U32` (4: `Canonical480Hz=1`), `AnimationCadence U32` (8), `PresentationCadence U32` (12), `resolvedNum U32` (16), `resolvedDen U32` (20), zero pad (24–31). Bounds: `num <= 240,000`, `den <= 10,000`, `30 <= p/q <= 240`.
- **Session Clock Ring (`1024 B`):** `32 B` header + three `256 B` slots (`Browser`, `Animation`, `Simulation`). Probe = `80 B`, Reply = `104 B`, Derivation Exchange = `32 B`, Correction = `16 B`, ClockDiagnostic = `152 B` (`128`-entry ring = `19,456 B`), PresentationDiagnostic = `364 B`.
- **Schedule Control (`64 B` header + payload):** `Commit` payload = `144 B`; `Prepare` = `80 B+` complete endpoint; `Prepared`/`Applied`/`Presented` = `16 B`; `Abort` = `8 B`. Physical history reserves `7 * sampleWidth + 1024` bytes.
