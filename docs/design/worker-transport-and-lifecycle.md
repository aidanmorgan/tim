# Worker Execution, Wire Protocol, Clocks & Lifecycle

This document unifies **execution ownership, version-free wire framing, demand-grown transport pools, host lifecycle & transaction atomicity, `WorkshopTickLoop` bounded scheduling, and the single master session clock (`clock-master.js` / `PhysicalTime`)** across parallel Web Workers.

> **Progressive Disclosure Guide:**
> - **Level 1 (§1):** Parallel execution ownership (`Browser`, `Simulation`, `clock-master.js`, `Animation`).
> - **Level 2 (§2–§3):** Version-free FlatBuffers wire admission (`schemas/workshop_wire.fbs`), `WorkshopCommandRouter`, and demand-grown reliable-read ledgers.
> - **Level 3 (§4):** Host lifecycle state machine (`Building`/`Running`/`Paused`/`Completed`/`Faulted`), Schedule Commit rules, and `M01`–`M28` atomic transactions.
> - **Level 4 (§5–§7):** Single master clock derivation, `PhysicalTime` / exact `nq/p` rational pulses, `WorkshopPoseRing`, and exact binary clock/schedule/motion wire tables.

Linked authorities: [Architecture & Isolation](architecture-and-isolation.md), [Physics Core](physics-core-and-soa.md), [Animation Engine](animation-and-rendering.md).

---

<a id="ownership-and-assemblies"></a>
## 1. Parallel Context Ownership & Single-Writer Rules

- **Main Thread (`CuriousContraptions` / `CuriousContraptions.web`):** Construction edits, bundle loading (`PartRegistry`), compilation, `WorkshopCommandRouter`, `WorkshopSaveCodec`, display interpolation, and GPU submission.
- **Simulation Worker (`CuriousContraptions.Simulation`, 480 Hz substeps at 60/120/240 Hz commits):** Commands, discrete controllers, physics core, `WorkshopRead`, and SPMC `EventRing` / `WorkshopPoseRing` publication.
- **Clock Master Context (`clock-master.ts` / `clock-master.js`):** Spawned and owned by Simulation; answers `ClockProbe` exchanges on the session `SharedArrayBuffer` clock ring without stalling solver ticks.
- **Animation Worker (`CuriousContraptions.Animation.Worker`, 60 Hz):** Cosmetic bindings reading `WorkshopRead` and `EventRing`.

Zero Godot instances or heap objects cross worker boundaries; every mutable field/buffer has **strictly one writer**.

---

<a id="wire-and-admission"></a>
## 2. Wire Protocol & Boundary Admission

- **Scalar & Text Rules:** Little-endian integers (`U8`/`U16`/`U32`/`U64`, `I64`), `0`/`1` booleans, explicit enums, finite `f32` payloads (`BigInt`/`DataView` in JS). Diagnostic `U64` is 16 lowercase hex digits; sessions are 32 hex digits; `I64` decimals omit `+`/leading zeroes/`-0`; UTF-8 strings are NUL-free $\le 4096\text{ B}$.
- **Single Zero-Version Schema (`schemas/workshop_wire.fbs`):** Size-prefixed FlatBuffers envelopes carry one `WireRootIdentifier` (`CWCM` Command, `CWRM` Response, `CCWO` ObservationBatch, `CCWS` SavedConstruction marked `(authoring)`). Codecs (`WorkshopWireFlatBuffers`, `WorkshopAuthoringFlatBuffers`) enforce the FlatBuffers verifier, exact widths, zero reserved padding, defined enums, and valid identities **before** mutating state—with **zero format versions**.
- **Ordered Egress & Admission:** A command's terminal result reserves its egress position when formed, becoming visible behind earlier queued physical Reads waiting for drainage (`readAcknowledged` / `WorkshopReliableReadLedger` track `24 B` read identities; a `Faulted` / authority writer follows earlier Reads while phase-only refusals may precede them). Browser ingress pins the installed schedule/scene under the active epoch before cursor/history preparation.
- **Request Ordering `(generation, sequence, target, requiredRevision, dependencySequence, exactTick, payload)`:**
  - Duplicate pending/terminal IDs preserve original outcomes; conflicting duplicates, gaps, stale generations, or exhaustion reject explicitly.
  - `ExactTick` requires $\text{committedTick} < T \le \text{committedTick} + 1200$ without rescheduling or blocking due controls.
  - `DependencySequence` waits on lower same-generation `Applied` results, yielding `DependencyFailed` on failure/cancellation.
  - **In-Run Control Tuning (One Mechanism):** All live parameter edits route through `ConfigureRunControl(owner, id, typedValue)` matching `RunControlRow` bounds (`RunControlLane`).

---

<a id="reliable-storage-and-leases"></a>
## 3. Demand-Grown Storage, Acknowledgments & Backpressure

- **Demand-Grown Capacity:** Transport world buffers (`DefaultWorldCapacity = 16 KiB` initial), request queues, reliable reads, event slots (`32`), pose slots (`16`), and animation batches start at defaults and grow geometrically at 75% watermarks with category isolation (control and data pools never borrow across categories).
- **Reliable Read Ledger (`WorkshopReliableReadLedger`):** Tracks bounded `readIdentity` (`24 B`) receipts. Recipients return exact `readAcknowledged` completions only after C# admission finishes processing the complete identity and event cursors; Simulation detects stalls internally (`> 500 ms` reliable stall faults cleanly) without extra wire flags. Reliable result/event capacity reserves **before** tick commit.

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

- **Single Master Clock (`clock-master.ts` / `clock-master.js`):** Initialized once from Simulation's monotonic native clock; runs continuously across `Building`/`Paused`/`Completed` without resetting on `Run`/`Reset`.
- **`PhysicalTime` & Whole-Substep Motion (`80 B`):** `u64` 480 Hz ordinal + `f32` phase in $[-2048, 2048)$. Fractional queries evaluate linear COM displacement and world quaternion increments from committed integrated velocities (`PhysicsMotionRead`: `16 B` header + `8 × 80 B` pieces per dynamic body: `owner U64` +0, start/end ordinals +8/12, COM cell +16, rem +28, start rot +40, vel +56, ang vel +68), owning the exact interval endpoint without backward extrapolation.
- **Startup, Periodic Derivation & Late Renewal:** Simulation performs bounded `Atomics.wait` (`<= 2 ms` per wait) for `16` narrow startup exchanges (`500` attempts max within `5 s`) and every `100 ms` derivation check (`<= 0.1 ms` slews at `50 ppm`). `Browser` and `Animation` wait asynchronously (`Atomics.waitAsync`, `ReplyWaitMilliseconds = 250`) across 8-probe mappings (`500 ms` expiry, `[w2-b3-2q, w1-b0+2q]` + `500 ppm`). Unpolled event-loop pauses enter `Renewing`, permitting late renewal within `2,000,000 ns` mapped width (`CCGPU_CLOCK_RENEWED_LATE`) or recalibrating on `StallPastMappedWidth` / `MappingLifetime` (`CCGPU_CLOCK_RECALIBRATED`, `CCGPU_CLOCK_REPLY_REJECTED`).
- **Exact Rational Pulses (`nq/p`) & `WorkshopTickLoop`:** Pulse $n$ fires at due ordinal $\lfloor ep/(10^9 q)\rfloor$ without cumulative rounding drift. Simulation runs at most **4 whole ticks per turn** and yields via `MessageChannel` (never timer clamps); `> 100 ms` debt halts with `Capacity`; reliable stall `> 500 ms` faults cleanly; hidden tabs auto-`Pause`. Active defaults: **120 Hz** Simulation (`4 × 480 Hz` substeps, 30 s Workshop run limit = `3600` commits), **60 Hz** Animation, and **60 Hz** Presentation (`60/120/240 Hz` sim and `30/60/90/120 Hz` anim configurable in `Building` via `ConfigureCadence`).

---

<a id="history-capacity-and-unchanged-ceilings"></a>
## 6. Lock-Free `SharedArrayBuffer` Pose Ring & Display Sampling

### Multi-Buffered Pose Ring (`WorkshopPoseRing` & `pose-ring.ts`)
Atomic seqlock slots (`SlotCount = 3` baseline, derived multi-buffer depth under `ENGINE-WIRE-ABI` / `ENGINE-WASM-THREADS`) × (`16 B` header `Sequence I64` +0, `TimestampNanoseconds I64` +8 + `dynamicCapacity × 64 B PoseRingBody`: `px/py/pz/pad`, `qx/qy/qz/qw`, `vx/vy/vz`, `flags U32` at `+44`, `GpuBodyId U64` at `+48`):
1. **Writer (Simulation):** `Atomics.store` odd sequence `2k+1` → write `f32` vectors (`px = (cell.X + local.X)/16f`, quaternion, velocity, `GpuBodyId`) → `Atomics.store` even sequence `2k+2`.
2. **Reader (Renderer):** `PoseReader` / `WorkshopPoseHistory` (7-sample interpolation ring) samples bracketing committed slots at `DelayNanoseconds = 16,666,667` (`StaleNanoseconds = 50,000,000`), interpolating linearly in position and via shortest-arc Slerp with zero allocation; missing brackets hold the prior coherent frame without extrapolation (`ENGINE-WIRE-ABI` wires `PoseReader` directly to GPU instanced transforms).

---

## 7. Binary Clock & Schedule Wire Layouts (Version-Free)

- **Settings (`WorkshopCadenceWire`, `32 B`):** `SimulationCadence U32` (0), `PhysicalStepProfile U32` (4: `Canonical480Hz=1`), `AnimationCadence U32` (8), `PresentationCadence U32` (12), `resolvedNum U32` (16), `resolvedDen U32` (20), zero pad (24–31). Bounds: `num <= 240,000`, `den <= 10,000`, `30 <= p/q <= 240`.
- **Session Clock Ring (`1024 B`):** `32 B` header + three `256 B` slots (`Browser`, `Animation`, `Simulation`). `PeerBytes = 64 B` (`NativeClockProfile = 2`), `ProbeBytes = 80 B`, `ReplyBytes = 104 B`, `ReceiptBytes = 24 B`, Derivation `ExchangeBytes = 32 B`, `CorrectionBytes = 16 B`, `WorkshopClockMapping.BookkeepingBytes = 280 B`.
- **Schedule Control (`WorkshopSchedule`, `64 B` header + payload):** `ScheduleBytes = 144 B`; `PrepareFieldBytes = 80 B+` complete endpoint; `ResultBytes = 16 B` (`Prepared`/`Applied`/`Presented`); `AbortBytes = 8 B`. `WorkshopTraceRecord`: `HeaderBytes = 48 B`, `CaptureBytes = 32 B`. Physical history reserves `7 * sampleWidth + 1024` bytes.
