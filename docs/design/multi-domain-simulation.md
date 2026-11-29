# Unified Multi-Domain Simulation & Finite Conservation

Every non-mechanical physical domain shares **one canonical kernel, one state schema, and one Cross-Domain Exchange conservation protocol** executed in the [combined tick order](../planning/elements/EL-176-red-laser-emitter.md#combined-tick-order) alongside [Physics Core](physics-core-and-soa.md#solver-model). Zero domain shortcuts, free-energy pumps, or per-element equations are permitted. *(Open domain engine stories are tracked in [Architecture & Isolation](architecture-and-isolation.md#current-status).)*

> **Progressive Disclosure Guide:**
> - **Level 1 (§1):** Cross-Domain Exchange protocol, `FiniteEnergyBalance` `f32` bulk/remainder pairs (`StorePayment`/`SourcePayment`), & `ContactWork`.
> - **Level 2 (§2–§3):** `Electrical` (supply routes/MNA + finite stores + switches) and `Fluid & Gas` (`SealedGas`, `ChamberRegion`, `Nozzle`, parallel `Airflow` / `RotaryCapture`, `Liquid`).
> - **Level 3 (§4–§7):** `Optical` spectral rays, `Acoustic` wave propagation, `Thermal` enthalpy/phase/reactions, and Grouped Ionizing Radiation.

Linked authorities: [Element Packages & Bundles](element-packages-and-bundles.md), [Physics Core](physics-core-and-soa.md), [Sensors, Controllers & Event Ring](sensors-controllers-and-events.md).

---

<a id="reservoir-declaration-and-behaviour"></a>
## 1. Finite Stores & Cross-Domain Conservation

All consumable stores—`ElectricalSource`, `EnergyStore`, `ContactWork`, `GasStore`, `LiquidReservoir`, `ThermalStore`, and `RadiationSource`—instantiate one bounded-reservoir conservation protocol:
1. **Finite Declarations & `FiniteEnergyBalance` Settlement:** Fixed capacity and initial balance validate atomically at compile. Finite work stores (`EnergyStoreBytes = 80 B`), electrical balances (`ElectricalSourceBytes = 64 B`), and phase allowances use **one source-owned nonnegative `f32` bulk/remainder pair** without per-consumer copies. Charging, discrete releases, contact work (`StorePayment`), electrical source allocation (`SourcePayment`), and continuous work settle exact accepted per-commit joules (sub-ULP spend accumulates cleanly in remainder without creating free energy; Reset restores initial balances and clears remainders; rejected trials roll back snapshots).
2. **Cross-Domain Exchange Record (One Shared Currency):**
   $$\text{Exchange} = (\text{sourceStoreId},\; \text{sinkStoreId},\; \text{quantityUnit},\; \text{proposedSignedAmount},\; \text{conjugateWorkOrEnthalpy},\; \text{speciesId},\; \text{interval},\; \text{declarationId})$$
3. **Joint Proportional Debiting (`ProportionalAllocation.Grant`):** Due discrete chamber releases retain full-charge admission first; phase credits follow (`ElectricalSupply.Reserve`); continuous consumers share remaining budgets by requested joules ($u \times \text{impulse}$) via fixed SIMD proportional allocation with zero same-substep unused-grant redistribution.

### Single Latched Work Capability (`ContactWork`, `64 B`)
Bumpers, launched cannons, and latched wound springs instantiate **one** `ContactWork` + finite store record (`TargetSpeed`, `AdmissionSpeed`, `Cooldown`, `TargetSelector`, `EnergyStore` slot, `OccurrenceCount`): wind-up work credits the store up to capacity, release debits work strictly once upon valid latch/impact admission (`FiniteWorkReleased` / `Impact`), and unlatched or empty stores emit zero impulse.

---

## 2. Electrical Supply & MNA Subsystem

- **One Execution Path (`CompiledSupplyGraph`):** Compiled solely by `WorkshopSupplyCompiler` from `PowerOut` / `PowerIn` port edges. Evaluates reachability from enabled non-empty `ElectricalSource` nodes through closed relay switches and electrical logic gates (`Both`/AND, `Or`, `Nor`, `Nand`, `Xor`) to drive/consumer slots (sampling controls + committed energy + scheduled contact state before substeps, reserving `power_limit × dt` phase grants across substeps, and joining Modified Nodal Analysis when multi-branch impedance networks require it).
- **No Signal Free Energy:** Activation gates control relay conductivity only—electrical consumers still debit the upstream `ElectricalSource` ledger (`SourcePayment`).

---

<a id="airflow-transfer"></a>
<a id="rotary-capture"></a>
<a id="sealed-gas"></a>
## 3. Conserved Fluid, Gas & Airflow Subsystem

Every fan, bellows, compressor, reservoir, hose, valve, nozzle, balloon, pump, and windmill composes **one fluid/gas conservation pipeline** combining these shared records:

| Record | State Variables (`f32`) | Shared Governing Law |
| :--- | :--- | :--- |
| **`Airflow` Source (`144 B`)** | Flow speed $u$, force $F$, power $P$, balance $E$, cone bounds, exact same-instance collider exclusions (`AirflowExclusion`), enabled flag | For $u > 0$, substep force allowance $= \min(F, P/u, E/(u\,\Delta t))\text{ N}$ ($u=0$ emits nothing). Supports selectable `SelfContained` store (`14,400 J`), direct electrical demand, or ideal nonreversing coupled `Revolute` shaft coordinate. |
| **`Airflow` Receiver (`32 B`)** | Segment-cast wall-occluded sample exposure weight $w \in [0, 1]$ (`AirflowSample`), sample velocity $v$ relative to moving nozzle frame along flow axis | Conductance $c = (F/u)\,w\,\text{pressureScale}$; branch demand $= c\,\max(u - v, 0)$, capped and jointly allocated; paired opposite force + complete offset moment react onto nozzle. |
| **Rotary Capture (`64 B`)** | Hinge speed $\omega$, inertia $I$, dynamic pitch $p$, damping $b$, response $g$ (`rad/s/N`), cut-in $0.05\text{ N}$, cap $\Omega_{\max} \le 12\text{ rad/s}$ | From frozen candidate state: below cut-in $|\sum R_0|$, active capture is zero ($b = p_{\max}/g$ passive). Above cut-in, $\Omega = \operatorname{clamp}(g R_0, -\Omega_{\max}, +\Omega_{\max})$, selecting the first positive boundary of $H(p) = \operatorname{sign}(\Omega) R(p, \Omega)$ up to $p_{\max}$ with $b = p R(p, \Omega)/\Omega \ge 0$. External backdrive may exceed $\Omega$; calm air coasts passively. |
| **`SealedGas` Store (`128 B`)** | Mass $m$, volume $V$, internal energy $U$, $R, C_v$, `Standard` or `Vacuum` construction boundary | $P = P_{\text{amb}} + P_{\text{gauge}}$, adiabatic $\Delta U = U_1((V_1/V_2)^{R/C_v} - 1)$. Open outlet discharges $q = \text{conductance}\cdot\max(P_{\text{source}} - P_{\text{boundary}}, 0)$ isobarically with momentum/KE; canonical empty state is $m=V=U=0$; `IntegrityObserver` latches non-pierced rupture on accepted substeps. |
| **`Chamber` & `Nozzle` (`128 B`)** | Piston-coupled volume $V(x)$; throat area & regime (`NoFlow`/`Subsonic`/`Choked`) | Adiabatic piston effort; converging nozzle emits mass/enthalpy/thrust (`u = -sliderSpeed × 15` with refill damping). |
| **`Liquid` & `Gas` Ports** | Hydrostatic head, pipe conductance, valve state, transported species/mass, heat advection | Shared gas–liquid pressure coupling (`Liquid` step debits upstream gas store cleanly after each gas step) and submerged Archimedes buoyancy without copying stores or gaining free energy. |

*(Clamps: total linear acceleration $\le 64\text{ m/s}^2$, angular $\le 1024\text{ rad/s}^2$; directly authored constant acceleration fields $\le 16\text{ m/s}^2$; all impulses/reactions/work scale proportionally upon clamp.)*

---

## 4. Optical Ray Propagation

- **Single Discrete Spectral Ray Solver (Post-Substep):** Runs once per tick after the final mechanical substep against final tick-$n$ collider poses, liquid levels, tick electrical grant ratios ($\text{radiant} \times \text{granted}/\text{demanded}$), and tick-start signal levels. Committed receiver levels take effect on tick $n + 1$.
- **Three Channels & Near-Field Law:** Linear RGB power `(R, G, B)` in watts (`W`). Diverging beams ($\theta > 0$) use radiant intensity $I = P / (2\pi(1 - \cos\theta))$, giving irradiance $E = I\cdot\max(0, -\hat{\mathbf{d}}\cdot\mathbf{n}) / d^2$ for $d > 1\text{ m}$ and flat $E = I / 1\text{ m}^2$ (facing front) inside $1\text{ m}$.
- **Spatial Segment Cast & Surface Responses:** Queries the shared BVH ordered crossing cast (hollow bores pass unobstructed; crossing chords consume zero beam range). Each face declares one channelwise response: `Absorb` (books power once onto collider record), `Reflect` ($\rho$, $\mathbf{d}' = \mathbf{d} - 2(\mathbf{d}\cdot\mathbf{n})\mathbf{n}$), `Transmit` ($\tau$, optional diverging spread), `Split` ($\rho + \tau \le 1$), or `Relay` (ports across connected parts with declared $\sum \tau\cdot\text{mask} \le 1$). Bounded to max depth **16** interactions, **128** segments per emitter (breadth-first on cap), terminating below **0.001 W** total power or **1e-4 m** remaining range. Diverging receiver shares conserve power proportionally ($\le$ segment power).

---

## 5. Acoustic Wave Propagation

- **Tick-Start Evaluation:** Serves committed emissions and impacts from tick $n - 1$ against tick-$n - 1$ committed poses along discrete directional cones ($35^\circ$) and duct/resonator paths via the shared segment cast with bounded attenuation, propagation speed (`12 m/s` wavefront carrier), and wall occlusion—never generating unattenuated feedback loops.
- **One-Way Event Publication:** Publishes immutable emission payloads `(origin, direction, strength, tone)` to the SPMC `EventRing` for non-blocking consumption by Animation and Audio; muted browser audio never alters physics.

---

## 6. Thermal, Phase & Material Topology

- **Post-Optical Thermal Solve:** Applies residual electrical, friction, drive, and absorbed optical/radiation energy onto surface thermal nodes, then solves Fourier conduction, surface convection, radiative exchange, and mass-advected enthalpy transport across finite stores—with zero temperature-setter shortcuts.
- **Reactions & Topology Transitions:** Oxidizer-gated combustion, ignition/extinction thresholds, temperature-dependent strength, and phase changes (melting/freezing/boiling/condensation) execute atomically at tick boundaries without re-merging fractured fragments on re-cooling; `Reset` restores exact initial topology and stores.

---

## 7. Grouped Ionizing Radiation

- Models five discrete groups (`Photon`, `Alpha`, `BetaMinus`, `FastNeutron`, `SlowNeutron`) emitted from finite decaying source populations alongside the optical post-substep pass, sharing the near-field $1\text{ m}$ rule and ordered crossing cast.
- Applies material chord attenuation ($\tau\,e^{-\mu\,\text{chord}}$), hydrogenous moderation (`FastNeutron → SlowNeutron`), absorption capture, and cross-product Lorentz magnetic deflection (`Alpha` vs `BetaMinus` deflect oppositely; neutral groups travel straight) into rate meters and integrating cargo dosimeters.
