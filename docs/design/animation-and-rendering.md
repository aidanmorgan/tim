# Data-Driven 60 Hz Animation Engine & Instanced GPU Rendering

Visual presentation executes strictly downstream of simulation through **one coherent 3-channel model feeding WebGL 2 / universal WebGPU GPU instanced draw batches (`ENGINE-INSTANCED-RENDERING` target)**, enforcing **one writer per visual property**. Nothing in animation or rendering writes back into physical state or introduces per-element update scripts.

> **Progressive Disclosure Guide:**
> - **Level 1 (§1):** Strictly partitioned 3-channel display architecture + GPU instanced batch submission.
> - **Level 2 (§2–§3):** Package `PresentationBinding` declarations (`PresentationProperty`, `PresentationDriver`, `PresentationValueMapping`, `PresentationCurve`, `PresentationOverlap`) & `AnimationBatch` evaluators.
> - **Level 3 (§4–§5):** Acoustic `Wavefront` present-once lifecycle & GPU instancing / sole-writer mutual exclusion.
> - **Level 4 (§6–§7):** Event-ring one-shot cues, UI bindings (`WorkshopUiBinding`), and the exact **104-byte `WorkshopAnimationWire` ABI**.

Linked authorities: [Architecture & Isolation](architecture-and-isolation.md), [Worker Transport & Lifecycle](worker-transport-and-lifecycle.md), [Visual & UX Design](visual-and-ux-design.md).

---

## 1. Three Disjoint Presentation Channels → GPU Instanced Pipeline

To guarantee zero ambiguity and zero competing code paths, every rendered visual element obtains its state from **exactly one** of these mutually exclusive channels:

| Channel | Data Source & Cadence | What It Owns | Canonical Mechanism |
| :--- | :--- | :--- | :--- |
| **1. Real-Time Dynamic Spatial Motion** | `SharedArrayBuffer` `WorkshopPoseRing` (`PoseReader` direct feed `ENGINE-WIRE-ABI`; `WorkshopPoseHistory` read bridge) | World transform & velocity of moving rigid bodies, plus articulated wire/belt/rope/hose endpoints (`SocketWorld`) | Display-clock linear position + shortest-arc quaternion Slerp interpolation |
| **2. Committed State Visual Properties** | `WorkshopRead` snapshot (`PhysicsPresentationRead`) | Direct stateless properties read from physics (`LocalRotationAngle` / `LocalTranslation` for committed coordinates, static indicator states, treadmill/deflection offsets) | `WorkshopVisualBinding` direct property application at display tick |
| **3. Time-Evolving Cosmetic Animation** | Parallel **60 Hz** `AnimationWorker` (`AnimationBatch` + `WorkshopDeclaredPresentation` + `EventRing` cursor) | Stateful `Clip`, `ExponentialFollow`, `Impulses`, and `Oscillation` evaluators; `UniformScale`/`ScaleX`/`ScaleY`/`ScaleZ`; one-shot cues; `Hint`/`Goal` UI fades (`WorkshopUiBinding`) | `WorkshopAnimationWire` (`104 B`) → sole visual writer |

All three channels feed the main-thread **Rendering Graph**, rendering via **WebGL 2** / target **WebGPU GPU instanced draw batches** (`gl.drawElementsInstanced` / `renderPass.drawIndexed`) grouped by `(MeshID, PipelineID)` (`ENGINE-INSTANCED-RENDERING`). No compute shaders, hardware half-precision shader extensions, synchronous GPU readbacks (`mapAsync`), or browser CPU physics loops exist; autonomous UI tracks continue on master clock during `Pause` while world cosmetics follow committed world time.

---

## 2. Package `PresentationBinding` Model & Sole-Writer Guarantees

Every element declares presentation behavior purely in package metadata (`CuriousContraptions.Abstractions/ElementPresentation.cs`) with **zero C# scene code or procedural node scripts**:

### 2.1 Target Properties (`PresentationProperty` → `AnimationProperty`)
- **Scene Target Properties (`PresentationProperty`):** `LocalX`, `LocalY`, `LocalZ`, `LocalRotationZ`, `UniformScale`, `ScaleX`, `ScaleY`, `ScaleZ`, `AlbedoRed`, `AlbedoGreen`, `AlbedoBlue`, `EmissionRed`, `EmissionGreen`, `EmissionBlue`, `Visible`.
- **Worker Evaluator Channels (`AnimationProperty` `1–8`):** `LocalRotationAngle = 1`, `LocalTranslation = 2`, `Opacity = 3`, `UniformScale = 4`, `ColourBlend = 5`, `ColourRed = 6`, `ColourGreen = 7`, `ColourBlue = 8`. Per-axis `ScaleX`/`ScaleY`/`ScaleZ` declarations evaluate on the worker as scalar `AnimationProperty.UniformScale` and apply exclusively to the declared axis inside `WorkshopVisualBinding`.
- **Sole Writer Invariant:** `(TargetNode, PresentationProperty)` permits **at most one writer** per scene; conflicting writers reject at compilation/registration (`AnimationBatch.RegisterSlot`). `RestoreBaseline` restores exact pre-Run transforms/colours/visibility on `Reset`/`Remove`.

### 2.2 Drivers, Value Mappings, Curves & Overlap Rules
- **`PresentationDriver`:** `Event` (cued from `EventRing`), `CommittedActivation`, `CommittedCount`, `CommittedOscillatorPhase`, `CommittedTimerProgress`, `CommittedTimerPhase`, `CommittedSupply`, `CommittedCharge`, `CommittedActuatorDrive`, `CommittedContactLoadPhase`, `CommittedActuatorState`, `CommittedTimerRemaining`, `CommittedTimerActive`, `CommittedElectricalSocket`, `CommittedWheelAngle`, `CommittedSurfaceDeflection`, `CommittedTransmissionClosure`, `CommittedTransmissionPhase`, `CommittedRevoluteAngle`, `CommittedPrismaticPhase`, `CommittedRetentionReleased`, `CommittedStoredFraction`, `CommittedFiniteWorkState`, `CommittedGasRadius`, `CommittedFlowSpeed`.
- **Composable Value Mapping (`PresentationValueMapping`):** Bindings select an exact `(logical owner, SignalNodeId)` or driven coordinate and apply one explicit map: `Identity = 1`, `SineCyclesToUnit = 2` (dimensionless phase/progress to `[0, 1]`), `StateValues = 3` (`PresentationStateValues` / `PresentationFourStateValues`: e.g. `ActuatorObservationState` `Unpowered`/`Powered`/`Blocked`), or `ClampToEndpoints = 4`.
- **`PresentationCurve` & `PresentationOverlap`:** `Linear`, `SmoothStep`, `SineSquaredPulse`, `ExponentialFollow`, `LinearDecay`, `CubicSmoothStep`, `SmoothRiseFall`, `IntegratedRate`; overlaps combine via `Replace`, `SaturatingSum`, `Maximum`, or `HyperbolicTangentSum`.

---

## 3. Parallel 60 Hz `AnimationBatch` Evaluators

Inside `CuriousContraptions.Animation.Worker`, `AnimationBatch` (`engine/presentation/AnimationBatch.cs`) manages four stateless-to-physics evaluator kinds across demand-grown contiguous `Slot` arrays (`Capacity` starting at `12`/`16`, doubling at the `75%` watermark with zero steady-state allocations):

1. **`Clip`:** Finite duration timed curve (`From → To`) normalized to $[0, 1]$ across `PhysicalTime`.
2. **`ExponentialFollow`:** Target-tracking exponential smooth (`AnchorValue → TargetValue` scaled by `exp(-rate * dt)`), used for indicator lamps, meters, and lens glows.
3. **`Impulses`:** Superposed transient pulse bank (`SineSquaredPulse` / decay) supporting `Replace`, `SaturatingSum`, `Maximum`, and `HyperbolicTangentSum` without snapping active displacement/scale on rapid repeat impacts (e.g., bumper rings, cannon recoil).
4. **`Oscillation`:** Continuous `OscillationCoefficient`-bounded phase-coherent motion driven by physical phase/speed observations (`LocalRotationAngle` / `LocalTranslation` only).

---

## 4. GPU Instanced Batch Submission & Acoustic `Wavefront` Target

- **Universal Instanced Rendering (`ENGINE-INSTANCED-RENDERING`):** Main thread packs committed body transforms (`WorkshopPoseRing`) and evaluated visual deltas (`WorkshopAnimationWire` / `WorkshopVisualBinding`) into per-`(MeshID, PipelineID)` instance attribute buffers, issuing batched instanced draw calls (`gl.drawElementsInstanced` in WebGL 2, `renderPass.drawIndexed` in WebGPU) grouped by static vs transparent materials with immutable shared GPU assets.
- **Acoustic `Wavefront` Presentation (`ENGINE-ACOUSTIC` target):** Renders transient expanding acoustic rings from immutable `EventRing` acoustic occurrence payloads `(origin, direction, strength, tone)` using a GPU-instanced translucent ring group bounded by minimum/maximum range (`8 m` fade at `12 m/s`), synchronized so stalled/hidden views never swallow newly emitted acoustic pulses invisibly.

---

## 5. Generation & Slot Incarnation Atomicity

Every animation registration carries monotonically increasing generation/slot identities (`AnimationGeneration`) and versioned `IAnimationHandle` handles. Stale-generation samples, reversed pulses, mismatched `masterGeneration` or `cadenceRevision`, and out-of-schedule `AppliedAt` timestamps (`AppliedAt < InstalledAt` or `> masterNow`) reject cleanly in `BrowserWorkshopClient` without mutating scene transforms.

---

<a id="one-shot-cues-and-ui-bindings"></a>
## 6. One-Shot Event-Ring Cues & UI Bindings

- **Package Event Cues (`PresentationDriver.Event`):** Name capability-scoped `SimulationEventKind` records and optional `PresentationEventMagnitude` (`Any` or `Positive` paid impulse only). At the start of each Animation `Service` turn, `event-ring-cursor.js` passes new records directly to `WorkshopDeclaredPresentation.AcceptEvents`, launching cues from `EventTime` (`AnimationBatch`). `Run`/`Reset` restore rest states cleanly; `Pause`/`Resume`/`Step`/cadence changes preserve active cursors.
- **Target Identity Ranges:** `1` = `Hint` (`WorkshopUiBinding`), internal sequential targets = package bindings (`WorkshopDeclaredPresentation.Targets`), `2⁶⁴ - 1` = `Goal` (`WorkshopGoalWake`).
- **UI Bindings (`WorkshopUiBinding`):** Sole opacity writer driving `Hint` / `Goal` fades via coalesced `IWorkshopClient` controls and printing `CCGOAL_SOLVED <epoch>` once on goal solve.

---

## 7. Animation Binary ABI (`WorkshopAnimationWire`, 104 Bytes)

Defined in `engine/gpu/WorkshopHint.cs` (**zero version fields**, little-endian **104 bytes** for both `ControlBytes` and `OutputBytes`):

| Bytes | `ControlBytes` (Browser → Animation) | `OutputBytes` (Animation → Browser) |
| :--- | :--- | :--- |
| `0–31` | `Session` (`0`, `16 B`), `MasterGeneration` (`16`, `U64`), `CadenceRevision` (`24`, `U64`) | identical |
| `32–47` | `Sequence` (`32`, `U64`), `Generation` (`40`, `U64`) | `Generation` (`32`, `U64`), `Pulse` (`40`, `U64`) |
| `48–55` | `Kind` (`48`, `AnimationControlKind U32`), `Visible` (`52`, `0`/`1 U32`) | `AppliedAt` (`48`, `I64` ns) |
| `56–63` | `Target` (`56`, `U64`) | `Value` (`56`, `f32`), `Kind` (`60`, `AnimationOutputKind U32`) |
| `64–79` | `World` (`64`, `U64`), `From` (`72`, `f32`), `To` (`76`, `f32`) | `Target` (`64`, `U64`), `World` (`72`, `U64`) |
| `80–95` | `Curve` (`80`, `U32`), `EventOrdinal` (`84`, `U32`), `EventPhase` (`88`, `f32`), `pad=0` (`92`, `U32`) | `EventOrdinal` (`80`, `U32`), `EventPhase` (`84`, `f32`), `pad=0` (`88`, `U64`) |
| `96–103` | `Duration` (`96`, `f32`), `Property` (`100`, `AnimationProperty U16`), `pad=0` (`102`, `U16`) | `Property` (`96`, `AnimationProperty U16`), `pad=0` (`98`, `U16` + `100`, `U32`) |

Readers reject nonzero padding, invalid identities/enums, `Duration` $\notin (0, 30]$, `Visible > 1`, or invalid `PhysicalPhase` / `EventPhase` atomically. All animation evaluation executes in `engine/presentation/Animation*.cs` (`AnimationBatch`, `AnimationEvaluation`, `AnimationValues`, `AnimationImpulseDefinition`, `AnimationOscillationDefinition`) and `WorkshopDeclaredPresentation` with zero element-specific code.
