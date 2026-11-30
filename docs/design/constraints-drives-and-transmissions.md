# Rigid Constraints, Bounded Drives, Strands & Fracture

Every mechanical joint, spring, piston, motor, clutch, gearbox, rigid shaft link, rope, belt, chain, conveyor surface, compliant membrane, player assembly joint, and load-limited fracture executes through **one unified TGS Soft constraint framework** ([Physics Core](physics-core-and-soa.md#solver-model)) inside shared-memory SoA tables (`ENGINE-SOA-SIMD`, wire records generated from `schemas/workshop_wire.fbs`). No element owns a private constraint loop, velocity setter, or surface motor.

> **Progressive Disclosure Guide:**
> - **Level 1 (§1):** Single-mechanism unification map across all mechanical actuators, linkages, strands, & joints.
> - **Level 2 (§2–§3):** `Prismatic` (`Spring`, `Stops`, `PrismaticDrive`, holds), `Revolute` (`Stops`, `Friction`, velocity/position drives), `Fixed`/`Spherical` joints, & generalized `MechanicalTransmission` / `ConnectionMaterial` links.
> - **Level 3 (§4–§6):** `DrivenSurface`, extended `TensileSpan` (dynamic guides, winding, blade cutting), sparse `CompliantSurface` with friction, player `AssemblyJoint`s, & `ENGINE-FRACTURE`.
> - **Level 4 (§7):** Controls & atomic Reset/Save acceptance.

---

## 1. Unified Mechanical Actuation & Linkage Canon

| Component Need | The One Canonical Capability | Eliminated Alternative |
| :--- | :--- | :--- |
| **Linear slider / spring / piston / gate / shutter** | 8-row `Prismatic` joint (`Spring` — rest outside travel allowed — + `Stops` + `PrismaticDrive` servo + holds) | Separate thruster/teleport helpers |
| **Hinge / rotor / motor / wheel / seesaw / pendulum** | 10-row `Revolute` joint (`Stops` + `Friction` + `RevoluteDrive` torque/position row + holds) | Direct angular-velocity assignment |
| **Rigid weld / spherical ball-socket (`ENGINE-JOINT-KINDS`)** | `Fixed` (6-row lock) & `Spherical` (3-row position lock) constraints on static or dynamic frames | Fake high-stiffness contact hacks |
| **Gearbox / rigid shaft / belt / chain / clutch** | `MechanicalTransmission` ratio ($\pm k$, slip capacity, toothed mesh, or pitch-radius $\omega_{\text{in}} r_{\text{in}}/r_{\text{out}}$) & `Open`/`Engaged` phase | Copying angular velocity externally or using cosmetic rims |
| **Conveyor / moving contact surface** | `DrivenSurface` bound to explicit coordinate (`g * qdot * direction`) | Independent surface-velocity motor |
| **Deformable elastic bed / trampoline** | `CompliantSurface` deflection bed with **sparse** per-pair engagement & tangential friction | Dense $O(\text{surfaces}\times\text{bodies})$ arrays or ad-hoc restitution |
| **Tensile rope / winch / dynamic pulley / cut** | `TensileSpan` ($\lambda \ge 0$) with dynamic guide effective mass, drum winding, solid strand colliders, & blade cutting work | Rigid distance bars or massless non-colliding rope bands |
| **Player-built structural attachments** | `AssemblyJoint` joining typed `mount` ↔ `point` sockets with collision suppression & commanded release | Legacy string `AnchorPointDescriptor` stubs |
| **Irreversible load failure (`ENGINE-FRACTURE`)** | Load-limited joint/attachment/rope/body replacing removed colliders with pre-compiled fragments in the breaking substep | Gas-outlet-only rupture or mid-run heap spawning |

---

<a id="declaration-data"></a>
## 2. `Prismatic`, `Revolute`, `Fixed` & `Spherical` Constraints + Holds

All joints prepare in local joint frames `(FrameA, FrameB)` over parameter-bound or declared scalar configurations (`ENGINE-PARAMETER-BOUND-FRAMES`) and support static or dynamic base/parent bodies:

### Linear `Prismatic` Constraints (`8` Rows)
- Rows `0–1`: `TransverseX`, `TransverseZ` (lateral shear locks).
- Rows `2–4`: `AngularX`, `AngularY`, `AngularZ` (relative quaternion error lock).
- Row `5`: **`Spring`** — declared linear stiffness $k$ (`N/m`), damping $c$ ($\zeta = c / (2\sqrt{k\,m_{\text{eff}}})$), construction compression preload, and independent rest position (rest permitted outside `[Lower, Upper]` travel). Remains compliant in **both Solve and Relax passes**. Collision geometry and rendered moving plate share the committed body pose.
- Rows `6–7`: `LowerStop`, `UpperStop` (unilateral travel bounds `[Lower, Upper]`).
- **Bounded `PrismaticDrive` Servo:** Driven exclusively by bound supplied electrical/signal energy (`powerLimit × dt` grant-scaled, `ENGINE-SUPPLY-DEMAND`):
  $$v_{\text{close}} = \min\!\left(v_{\max}, \sqrt{2\,a\,|d|}, \frac{|d|}{h}\right), \qquad |\lambda_{\text{drive}}| \le \min\!\left(F_{\max}, \frac{P_{\max}}{\max(|v|, \epsilon)}\right) h$$
  Obstructed heads load the drive at the effort/power cap without crushing payloads, committing moving-contact impulse state cleanly.

### Rotary `Revolute` (`10` Rows), `Fixed` & `Spherical` Joints
- **`Revolute`:** Rows `0–2` `LinearX/Y/Z`, Rows `3–4` `AngularX/Y`, Row `5` `Axial` spring/reference, Rows `6–7` `LowerStop`/`UpperStop` (`Limited` vs `Continuous`), Row `8` axial Coulomb `Friction` ($\pm \tau_{\text{friction}}\,h$), and Row `9` **`Drive`** (supporting both **velocity drive** $\omega_{\text{target}}$ and **position drive**, $\pm \tau_{\max}\,h$ gated by supplied energy grant; supply loss immediately removes torque while finite-inertia motion coasts).
- **`Fixed` & `Spherical` (`ENGINE-JOINT-KINDS`):** 6-DOF rigid frame weld (`Fixed`) and 3-DOF ball-and-socket pivot (`Spherical`) solving in the same TGS Soft island pass.
- **Coordinate Holds & Physical-Request Release:** Any `Revolute` or `Prismatic` coordinate may declare a bilateral hold latching smoothly upon condition/rest without requiring travel-0 slop re-arm, released once by a signal physical-request input (`Reset` re-arms).

---

## 3. Transmissions, Clutches & Solid `ConnectionMaterial` Links

- **Generalized Ratio Rows (`MechanicalTransmission`, `ENGINE-MECHANICAL-LINKS`):** Relates any two typed local coordinates (`Revolute` or `Prismatic`, including series chains where net ratio multiplies cleanly) via `Bilateral` or `NonPositiveVelocity` rows preserved identically under whole-part placement rotation.
- **Force-Bounded Slip, Toothed Mesh & Pitch Radius:** Connections carry a declared `ConnectionMaterial` ID (`ENGINE-CONNECTION-MATERIALS`) specifying:
  1. Speed ratio source: declared coordinate ratio (default/belts) or physical pitch-radius ratio $\omega_{\text{out}} = \omega_{\text{in}}\,(r_{\text{in}}/r_{\text{out}})$ from port pitch radii (chains), distinct from cosmetic rim art.
  2. Coupling law: rigid ratio, **force-bounded slip** (capacity from tension, $\mu$, wrap angle; slip debits ledger loss and reports link travel), or **toothed mesh** (reversed sign by tooth count; closed non-unit rings lock cleanly). Compatible engagement classes validate atomically at connection time.
- **Clutch:** Pairs ratio coupling with enum-typed `Open`/`Opening`/`Closing`/`Engaged` state and `close_seconds` (`0.05..2 s`). `Open` decouples shafts while preserving hinges; `Engaged` shares momentum only upon full coil closure; supply loss opens immediately while visual plates separate smoothly.
- **Committed Reaction & Accepted-Work Window:** Retains conjugate accumulated reaction impulse (`N·s` prismatic, `N·m·s` revolute), monotonic compressive retention/work counters, and accepted-work velocity windows across ticks cleanly without backward compatibility shims across all `60/120/240 Hz` cadences.
- **Rigid Link vs Solid Belts/Chains:** Non-solid `Mechanical link` draws twin strands + gold witness marks; player-selectable **`Drive belt`**, **`Drive chain`**, **`Rope`**, and **`Hose`** materials generate solid strand colliders compiled from declared diameter/segment rules into broadphase/narrowphase, while declared **`ThinString`** and **`ThinWire`** remain non-solid drawings (`ENGINE-CONNECTION-MATERIALS`).

---

## 4. `DrivenSurface`, Extended `TensileSpan` & Sparse `CompliantSurface`

- **`DrivenSurface` (`SimDrivenSurface`):** Binds unique local surface ID, package body, collider index, `BoxFaces` enum, explicit coordinate, carrier-local unit tangent, and nonzero build-only `TravelPerRadian` (`m/rad`). Physical added surface velocity is $g\,\dot{q}\,\mathbf{d}$, establishing exact collider/face ownership before friction grouping and summing linear/angular Jacobians reciprocally onto both source bodies so external loads brake or back-drive finite source inertia (`ENGINE-SUPPLY-DEMAND`).
- **`TensileSpan` (`ENGINE-TENSILE-EXTENSIONS`):**
  - Multi-guide rope spans with explicit `RopeGuideId` rim geometry and winding solve strictly under tension ($\lambda \ge 0$), slackening at $\lambda = 0$. Stabilisation softness ($60\text{ Hz}, \zeta = 10$) acts only in Solve (rigid in Relax) so sag never causes phantom travel/work.
  - **Dynamic Guides:** Taut routes apply entry and exit tangent tension impulses directly to moving guide bodies, including every dynamic guide in the constraint row's effective mass.
  - **Drum Winding:** Declared winches bind a span end to a `Revolute` coordinate + drum radius within capacity limits, feeding tension torque reciprocally to the hinge.
  - **Blade Cutting:** Blade pairs (fixed edge + hinged moving edge with capacity $C$ in J) oppose crossing tensile spans or attachment seams (thickness $d$, resistance $R$) via $R/d$ force, severing one-way when $gap \to 0$ and $R \le C$ while deducting absorbed work $R$ from the mechanism (`R > C` holds at $d$; `Reset` restores intact).

<a id="chrome-observable-acceptance-cat-062"></a>
### Sparse `CompliantSurface` Membranes (`ENGINE-CAPABILITY-INSTANCES`, `ENGINE-COMPLIANT-FRICTION`)
Packages declare lists of `CompliantSurface` definitions (local ID, carrier body slot, `ArrivalDepth`, bounds `HalfX`/`HalfZ`, `RestHeight`, `MaxStroke`, `Tension`, `DampingRatio`) admitted by numerical stability conditions. At runtime:
- **Sparse Engagement:** Only dynamic bodies overlapping a surface's spatial query volume allocate active 4-sample engagement entries (zero dense $O(\text{surfaces}\times\text{dynamic})$ reservation).
- **Tangential Membrane Friction & Rolling:** Active samples apply the shared pair Coulomb friction law (energy-removing only) plus sphere rolling resistance.
- **Committed Deflection Drivers:** Each sample's committed deflection exposes a continuous read driving height-field sag bindings without exceeding physical deflection.

---

## 5. Player `AssemblyJoint`s (`ENGINE-ASSEMBLY-JOINTS`) & Load Fracture (`ENGINE-FRACTURE`)

- **`AssemblyJoint` Sockets:** Packages declare typed `mount` (rigid or pin, optional fracture limit) and `point` sockets. Valid connections link one `mount` to one `point` (shared points permitted), suppress collision cleanly between linked partners (and co-mounted partners sharing a point), add zero Run-start impulse, and detach at a step boundary upon one signal `Release` pulse without runtime allocation (`Reset` restores).
- **Load-Limited Irreversible Fracture (`ENGINE-FRACTURE`):**
  - Any joint, attachment, rope tie, or static/dynamic collider set may declare a fracture limit selecting one measure (`axialTension`, `shear`, `bendingMoment`, `resultant`, `contactNormal`, or `contactImpulse` optionally scaled by scalar thermal/store fractions) and a hold duration $\ge 0$ (settling transient excluded).
  - Fragment companions are declared in the package and compiled at `Run` as pre-sized **inactive bodies** contained strictly within the removed collider volume (conserving dynamic mass/COM/inertia and inheriting material/payload/surface state).
  - When exceeded for the full hold, removed colliders deactivate and fragments activate **in the exact breaking substep**, re-solving the contact impulse cleanly to conserve momentum (`IntegrityBroken` publishes once; stays broken until `Reset`).

---

<a id="chrome-observable-acceptance"></a>
## 6. Required Controls & Verification

Verify loaded vs unloaded actuation, obstructions (belt/pusher stall without fake advance), supply exhaustion, rotated multi-shaft/chain/slip transmissions, open/engaged clutches, slack vs taut/dynamic-guide/wound/cut ropes, preloaded vs passive springs (rest outside travel), sparse trampolines with friction, assembly socket attachment/release, load-limited fracture conservation, non-finite/out-of-range admission rejections, and exact Reset + FlatBuffers Save/Load.
