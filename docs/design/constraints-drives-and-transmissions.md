# Rigid Constraints, Bounded Drives, Springs & Transmissions

Every mechanical joint, spring, piston, motor, clutch, gearbox, rigid shaft link, rope, conveyor surface, and compliant membrane executes through **one unified TGS Soft constraint framework** ([Physics Core](physics-core-and-soa.md#solver-model)). No element owns a private constraint loop, velocity setter, or surface motor.

> **Progressive Disclosure Guide:**
> - **Level 1 (§1):** Single-mechanism unification map across all mechanical actuators & linkages.
> - **Level 2 (§2–§3):** Exact 8-row `Prismatic` (`224 B`) and 10-row `Revolute` (`176 B`) ABI contracts, drives, transmissions, and clutches.
> - **Level 3 (§4–§5):** `DrivenSurface`, tension-only `TensileSpan` (`112 B`), and sparse `CompliantSurface` (`64 B` + `32 B` engagement) membranes.
> - **Level 4 (§6):** Controls & atomic Reset/Save acceptance.

---

## 1. Unified Mechanical Actuation & Linkage Canon

| Component Need | The One Canonical Capability | Eliminated Alternative |
| :--- | :--- | :--- |
| **Linear slider / spring / piston / gate / shutter** | 8-row `Prismatic` joint (`Spring` + `Stops` + `PrismaticDrive` servo) | Separate thruster/teleport helpers |
| **Hinge / rotor / motor / wheel / seesaw / pendulum** | 10-row `Revolute` joint (`Stops` + `Friction` + `RevoluteDrive` torque row) | Direct angular-velocity assignment |
| **Gearbox / rigid shaft / clutch coupling** | `MechanicalTransmission` ratio row ($\pm k$) & `Open`/`Engaged` state on two local coordinates (`Revolute` or `Prismatic`) | Copying angular velocity externally |
| **Conveyor / moving contact surface** | `DrivenSurface` bound to explicit `Revolute` coordinate (`g * qdot * direction`) | Independent surface-velocity motor |
| **Deformable elastic bed / trampoline** | `CompliantSurface` deflection bed with per-body engagement | Overriding sphere restitution ad hoc |
| **Tensile rope / pulley span** | Bilateral tension-only `TensileSpan` with per-guide sheave winding | Rigid distance bars that push in compression |

---

<a id="declaration-data"></a>
## 2. Linear `Prismatic` Constraints, Springs & Bounded Drives

### 8-Row Jacobian Layout (`PrismaticRowCount = 8`, `PrismaticBytes = 224 B`)
Prepared in local joint frames `(FrameA, FrameB)` avoiding world-coordinate cancellation (`PhysicsGpuAbi.Constraints.cs`):
- Rows `0–1`: `TransverseX`, `TransverseZ` (lateral shear locks).
- Rows `2–4`: `AngularX`, `AngularY`, `AngularZ` (relative quaternion error lock).
- Row `5`: **`Spring`** — declared linear stiffness $k$ (`N/m`), linear damping coefficient $c$ ($\zeta = c / (2\sqrt{k\,m_{\text{eff}}})$), and construction preload/compression storing exact construction elastic potential. Remains compliant in **both Solve and Relax passes**. Collision geometry and rendered moving plate share the exact committed body pose.
- Rows `6–7`: `LowerStop`, `UpperStop` (unilateral travel bounds `[Lower, Upper]`).
- **Motor & Retention Lanes (`+128..+203`):** `20 B` `PrismaticDrive` (`Target`, `MaxSpeed`, `StoppingAcceleration`, `MaxEffort`, `MaxPower`), `MovingContact` flag (`+148`), selection/inactive/positive/negative lanes, hold coordinate, work counters, and zero tail padding (`+204..+223`).

### Single Bounded `PrismaticDrive` Servo (`20 B`)
Every linear actuator (`Linear Pusher`, `Powered Gate`, `Beam Shutter`) uses one immutable declaration enabled strictly by a bound `Electrical` or `Signal` supply route:
$$v_{\text{close}} = \min\!\left(v_{\max}, \sqrt{2\,a\,|d|}, \frac{|d|}{h}\right), \qquad |\lambda_{\text{drive}}| \le \min\!\left(F_{\max}, \frac{P_{\max}}{\max(|v|, \epsilon)}\right) h$$
Obstructed heads load the drive at the effort/power limit without crushing payloads or advancing visually past committed poses. Each committed tick writes `PrismaticMovingContactOffset` (`+148`: positive normal contact impulse from a non-base body).

---

## 3. Rotary `Revolute` Hinges, Transmissions, Clutches & Drives

### 10-Row Jacobian Layout (`RevoluteRows.Count = 10`, `RevoluteBytes = 176 B`)
- Rows `0–2`: `LinearX/Y/Z`; Rows `3–4`: `AngularX/Y`.
- Row `5`: `Axial` spring/reference; Rows `6–7`: `LowerStop` & `UpperStop` (upper impulse limit `float.MaxValue` for `Limited`, `0` for `Continuous`).
- Row `8`: **`Friction`** — axial Coulomb friction bounded each substep by $\pm \tau_{\text{friction}}\,h$.
- Row `9`: **`Drive`** — supplied velocity drive targeting committed `TargetSpeed` (`+104`, $\omega_{\text{target}}$) with substep impulse clamped to $\pm(\text{supplied} ? \tau_{\max}\,h : 0)$. Supply loss removes new drive effort immediately while preserving finite-inertia coasting.

### Rotary Transmissions, Clutches & Shaft Couplings
- **Reverse Gearbox & Generalized Transmission (`MechanicalTransmission`):** Each ratio/engagement row relates any two typed local coordinates (`Revolute` or `Prismatic`) via `Bilateral` or `NonPositiveVelocity` rows preserved identically under whole-part placement rotation.
- **Clutch:** Pairs `+1` ratio coupling with enum-typed `Open`/`Opening`/`Closing`/`Engaged` state (`TransmissionEngagementPhase`) and real `close_seconds` (`0.05..2 s`). `Open` decouples shafts while preserving both hinges; `Engaged` shares momentum only at full coil closure; supply loss opens immediately while plates separate smoothly.
- **Rigid Shaft Connection vs Solid Belt/Chain:** Explicitly bound revolute coordinates carry the authored signed relation under whole-part rotation, optionally declaring rim frames for non-solid twin-strand witnesses (`Mechanical link`; their radii/route never infer a physical ratio). Solid `Drive belt` (`EL-200`) and `Drive chain` (`EL-201`) belong to `ENGINE-CONNECTION-MATERIALS`.
- **Committed Transmission Reaction (`208 B` ABI Record):** Retains accumulated `f32` reaction multiplier (`+52`, conjugate to driven coordinate: `N·s` prismatic, `N·m·s` revolute), driving/driven/constraint kinds (`56/60/64`), zero padding (`68`), compressive retention block (`72..119`), signed interface work (`120`), positive transfer (`124`), compression (`128`), and the open accepted-work window (`132..207`: window impulse, driven A/B linear+angular velocities, contact translational/angular impulses). Admission rejects nonfinite/disengaged/wrong-sign reactions and verifies monotonic winding transfer and elastic energy invariants cleanly at every 480 Hz substep across all `60/120/240 Hz` cadences.

---

## 4. `DrivenSurface` & `TensileSpan`

- **`DrivenSurface` (`SimDrivenSurface`):** Binds a unique local surface ID, package body, collider index, `BoxFaces` enum, explicit `Revolute` coordinate, carrier-local unit tangent, and nonzero build-only `TravelPerRadian` (`m/rad`). Physical added velocity is $g\,\dot{q}\,\mathbf{d}$ (computing $\dot{q}$ from both source bodies and the joint's actual frame), establishing exact collider/face ownership before friction grouping and summing linear/angular Jacobians reciprocally so loads brake or back-drive finite source inertia without any copied-speed actuator or second solver.
- **`TensileSpan` (`112 B`):** Multi-guide rope spans with explicit `RopeGuideId` rim geometry and wrap/winding order solve strictly under tension ($\lambda \ge 0$ in `TensileConstraintSolver`), slackening cleanly at $\lambda = 0$ and supporting `CutSpan` / `RopeIntegrity` state (`Intact` vs severed). Stabilisation softness ($60\text{ Hz}, \zeta = 10$) acts only in Solve and runs rigidly in Relax so elastic compliance never creates phantom travel or work on driven coordinates.

---

<a id="chrome-observable-acceptance-cat-062"></a>
## 5. `CompliantSurface` Membranes

`CompliantSurface` (`64 B` declaration: carrier body slot, `ArrivalDepth`, `HalfX`, `HalfZ`, `RestHeight`, `MaxStroke`, `Tension`, `DampingRatio`, plus committed `BedDeflection` at `+40`) models elastic trampolines and cushions over 4-sample diagonal states (`CompliantEngagement` `32 B`: 4 `CompliantSampleState` words + 4 `f32` offsets; `ENGINE-CAPABILITY-INSTANCES` transitions storage from `CompliantSurfaces × Dynamic` to sparse active pairs and `ENGINE-COMPLIANT-FRICTION` adds tangential membrane friction). Deflection stores and releases energy strictly within the thermodynamic envelope with zero free energy.

---

<a id="chrome-observable-acceptance"></a>
## 6. Required Controls & Verification

- Verify loaded vs unloaded actuation, obstructions (belt/pusher stall without advancing visually past physical bounds), supply loss, rotated multi-shaft transmissions, open/engaged clutches, slack vs taut/cut ropes, preloaded vs passive springs, non-finite/out-of-range admission rejections, and exact Reset + FlatBuffers Save/Load.
