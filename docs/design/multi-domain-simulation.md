# Unified Multi-Domain Simulation & Finite Conservation

Every non-mechanical physical domain shares **one canonical kernel, one state schema, and one Cross-Domain Exchange conservation protocol** executed in the [combined tick order](../planning/elements/EL-176-red-laser-emitter.md#combined-tick-order) alongside [Physics Core](physics-core-and-soa.md#solver-model). Zero domain shortcuts, free-energy pumps, or per-element equations are permitted. *(Open domain engine stories are tracked in [Architecture & Isolation](architecture-and-isolation.md#current-status).)*

> **Progressive Disclosure Guide:**
> - **Level 1 (§1):** Cross-Domain Exchange protocol, `FiniteEnergyBalance` `f32` bulk/remainder settlement, `dt`-scaled grants (`ENGINE-SUPPLY-DEMAND`), & `ContactWork`.
> - **Level 2 (§2–§4):** `Electrical` (reachability + MNA), `FieldForce` (scene gravity + spatial force/acceleration fields), and conserved `Fluid`/`Gas`/`Airflow`/`Liquid`/`Granular`.
> - **Level 3 (§5–§8):** `Optical` spectral rays, `Acoustic` wave propagation (`ENGINE-ACOUSTIC`), `Thermal`/Phase/Burn/Blast (`ENGINE-THERMAL`, `ENGINE-IGNITION-BLAST`), Grouped Ionizing `Radiation`, and `SurfaceState` treatments.

Linked authorities: [Element Packages & Bundles](element-packages-and-bundles.md), [Physics Core](physics-core-and-soa.md), [Sensors, Controllers & Event Ring](sensors-controllers-and-events.md).

---

<a id="reservoir-declaration-and-behaviour"></a>
## 1. Finite Stores & Cross-Domain Conservation (`ENGINE-SUPPLY-DEMAND`)

All consumable stores—`ElectricalSource`, `EnergyStore`, `ContactWork`, `GasStore`, `LiquidReservoir`, `GranularStore`, `ThermalStore`, fuel stores, and `RadiationSource`—instantiate **one** bounded-reservoir conservation protocol:
1. **Conservative `FiniteEnergyBalance` Settlement:** Fixed capacity and initial balance validate atomically at compile. Finite stores and tick phase allowances use **one source-owned nonnegative `f32` bulk/remainder pair** without per-consumer copies. Charging, discrete releases, contact work (`StorePayment`), electrical source allocation (`SourcePayment`), and continuous work settle exact accepted per-commit joules (sub-ULP spend accumulates cleanly in remainder without creating free energy; `Reset` restores initial balances and clears remainders; rejected trials roll back snapshots).
2. **Cross-Domain Exchange Record (One Shared Currency):**
   $$\text{Exchange} = (\text{sourceStoreId},\; \text{sinkStoreId},\; \text{quantityUnit},\; \text{proposedSignedAmount},\; \text{conjugateWorkOrEnthalpy},\; \text{speciesId},\; \text{interval},\; \text{declarationId})$$
3. **`dt`-Scaled Proportional Debiting & Work Limits (`ENGINE-SUPPLY-DEMAND`):**
   - Each tick's available supply grant is `powerLimit × dt` where `dt = 1/F` at the configured commit rate (`2 J` at `60 Hz`, `1 J` at `120 Hz`, `0.5 J` at `240 Hz` for `120 W` — replacing fixed `1/120 s` grants).
   - Discrete chamber releases claim full-charge admission first; phase credits follow (`ElectricalSupply.Reserve`); drives (`maxEffort × |targetSpeed|`), fields, optical/acoustic emitters, and continuous loads share remaining budgets via fixed SIMD proportional allocation with zero same-substep unused-grant redistribution.
   - A consumer whose work request exceeds its grant scales its torque/force down in that tick so committed positive work equals granted energy (empty sources open downstream routes next solve). Consumers with no work target (or reporting zero capacity to accept energy, such as full thermal stores) request and debit zero unless declaring an explicit `StandingDraw` rate.
   - **Shaft-to-Supply Conversion:** A generator source converts absorbed shaft work on a declared coordinate at most $\eta \times \text{absorbedWork}$ into electrical supply.

### Single Latched Work Capability (`ContactWork`)
Bumpers, launched cannons, and latched wound springs instantiate **one** `ContactWork` + finite store record (`TargetSpeed`, `AdmissionSpeed`, `Cooldown`, `TargetSelector`/`TargetMask`, `EnergyStore` ref, occurrence counters): wind-up work credits the store up to capacity, release debits work strictly once upon valid latch/impact admission (`FiniteWorkReleased` / `Impact`), and unlatched or empty stores emit zero impulse.

---

## 2. Electrical Supply & MNA Subsystem

- **One Execution Path (`CompiledSupplyGraph`):** Compiled solely by `WorkshopSupplyCompiler` from `PowerOut` / `PowerIn` port edges. Evaluates reachability from enabled non-empty `ElectricalSource` nodes (or unlimited declared sources) through closed relay contacts and N-input electrical logic gates (`And`, `Or`, `Nor`, `Nand`, `Xor`) to drive/consumer slots, joining **Modified Nodal Analysis (MNA)** for multi-branch resistive/capacitive impedance networks.
- **No Signal Free Energy:** Activation logic gates control relay conductivity only—electrical loads always debit upstream `ElectricalSource` ledgers (`SourcePayment`).

---

## 3. Unified Field Forces & Ambient Gravity (`ENGINE-FIELD-FORCE`)

- **One Scene & Spatial Field Law:** Scene gravity is a validated `f32` acceleration in $[1.0, 16.0]\text{ m/s}^2$ along `-Y` paired with declared atmosphere `(pressure, relativeFactor)`. Spatial `FieldForce` regions (bounded box or cylinder attached to a frame body) declare a `TargetMask` selector, quantity (`Force` in N or `Acceleration` in `m/s²`), closed direction enum (`ConstantVector` or `TowardPoint` evaluated at body COM), optional falloff enum, optional occupancy capacity cap, and payment mode (`None`, `StandingDraw`, or `PaidWork` debited proportionally with equal/opposite reaction on dynamic source bodies).
- **Combined Field & Buoyancy Scaling:** Multiple fields overlapping a body's COM sum cleanly via spatial region queries (waking sleepers). A body's `effectiveGravity` is scene gravity plus summed `Acceleration` fields; all declared buoyant lifts (including temperature-bound heated lifts, `ENGINE-THERMAL`) scale identically by $|\text{effectiveGravity}| / |\text{declaredGravity}|$ opposing `effectiveGravity`, governed by **one combined magnitude bound** (`|gravity + ambient load| <= 16 m/s²`, retiring separate per-load caps).

---

<a id="airflow-transfer"></a>
<a id="rotary-capture"></a>
<a id="sealed-gas"></a>
## 4. Conserved Fluid, Gas, Airflow & Granular Subsystem

Every fan, bellows, compressor, reservoir, hose, valve, nozzle, balloon, pump, wind chime/whistle probe, granular hopper, and windmill composes **one conserved transport pipeline**:

| Record | State Variables (`f32`) | Shared Governing Law |
| :--- | :--- | :--- |
| **`Airflow` Source (`ENGINE-REACTION-THRUST`)** | Flow speed $u$, force $F$, power $P$, balance $E$, cone bounds, `FlowSense` (`Diverging` / `Converging`), ambient reaction toggle, exact same-instance collider exclusions, enabled flag | For $u > 0$, substep force allowance $= \min(F, P/u, E/(u\,\Delta t))\text{ N}$. Supports `SelfContained` store (`14,400 J`), direct electrical demand, or ideal nonreversing coupled `Revolute` shaft coordinate. Unloaded `Diverging` nozzles apply off-centre **ambient reaction impulse** $(\text{grantedLimit} - \text{receiverImpulse})\cdot\text{pressureScale}\cdot\text{clamp}((u + \mathbf{v}_{\text{origin}}\cdot\hat{\mathbf{a}})/u, 0, 1)$ at the nozzle origin; `Converging` sources draw toward the origin with occluded segments. Bodies declare pressure-scaled ambient angular drag ($1/\text{s}$). |
| **`Airflow` Receiver** | Batched segment-cast occluded 4-sample weights $w \in [0, 1]$, sample velocity $v$ relative to nozzle frame along flow axis | Conductance $c = (F/u)\,w\,\text{pressureScale}$; branch demand $= c\,\max(u - v, 0)$, jointly allocated; paired opposite force + complete offset moment react onto nozzle. |
| **Rotary Capture** | Hinge speed $\omega$, inertia $I$, dynamic pitch $p$, damping $b$, response $g$ (`rad/s/N`), cut-in $0.05\text{ N}$, cap $\Omega_{\max} \le 12\text{ rad/s}$ | Below cut-in $|\sum R_0|$, active capture is zero ($b = p_{\max}/g$ passive). Above cut-in, $\Omega = \operatorname{clamp}(g R_0, -\Omega_{\max}, +\Omega_{\max})$, selecting the first positive root boundary of $H(p) = \operatorname{sign}(\Omega) R(p, \Omega) \le p_{\max}$ with $b = p R(p, \Omega)/\Omega \ge 0$ in island-frozen candidate replay. |
| **`SealedGas` Store & `GasNetwork` (`ENGINE-GAS-NETWORK`)** | Mass $m$, volume $V$, internal energy $U$, $R, C_v$, species IDs, multi-port hoses/valves/tees, `Standard` or explicit `Vacuum` boundary | $P = P_{\text{amb}} + P_{\text{gauge}}$, adiabatic $\Delta U = U_1((V_1/V_2)^{R/C_v} - 1)$. Open/network ports share inventory cleanly ($q = \text{conductance}\cdot\max(P_{\text{source}} - P_{\text{sink}}, 0)$) with momentum/enthalpy advection; canonical empty state is $m=V=U=0$; `IntegrityObserver` latches rupture on accepted substeps. |
| **`Chamber` & `Nozzle`** | Piston-coupled volume $V(x)$; throat area & regime (`NoFlow`/`Subsonic`/`Choked`) | Adiabatic piston effort; converging nozzle emits mass/enthalpy/thrust (`Bellows` $u = -\text{sliderSpeed} \times 15$, $4\text{ N}\cdot\text{s/m}$ refill damping). |
| **`Liquid` Inventory & Ports (`ENGINE-LIQUID`)** | Conserved volume/head, pipe conductance, valve state, free surface, spill conservation, heat advection | Shared gas–liquid pressure coupling (after gas step), submerged Archimedes buoyancy + fluid drag, and slosh-consistent COM/inertia updates without free energy. |
| **`Granular` Inventory & Piles (`ENGINE-GRANULAR`)** | Conserved grain-size fractions across stores and repose-limited free piles | Apertures pass proportional mixed fractions when BVH-occluded `clearWidth >= passageRatio × grainDiameter` (rate independent of fill height); inventory/pile mass loads structural supports and contact-load sensors cleanly. |

*(Clamps: total body linear acceleration $\le 64\text{ m/s}^2$, angular $\le 1024\text{ rad/s}^2$; combined static/ambient gravity field $\le 16\text{ m/s}^2$; proportional scaling on clamp.)*

---

## 5. Optical Ray Propagation (`ENGINE-OPTICAL`)

- **Single Discrete Spectral Ray Solver (Post-Substep):** Runs once per tick after the final mechanical substep against final tick-$n$ collider poses, liquid levels, tick electrical grant ratios ($\text{radiant} \times \text{granted}/\text{demanded}$), and tick-start signal levels. Committed receiver levels take effect on tick $n + 1$.
- **Three Channels & Near-Field Law:** Linear RGB power `(R, G, B)` in watts (`W`). Diverging beams ($\theta > 0$) use radiant intensity $I = P / (2\pi(1 - \cos\theta))$, giving irradiance $E = I\cdot\max(0, -\hat{\mathbf{d}}\cdot\mathbf{n}) / d^2$ for $d > 1\text{ m}$ and flat $E = I / 1\text{ m}^2$ (facing front) inside $1\text{ m}$.
- **Batched Spatial Segment Cast & Surface Responses:** Uses the batched Quad-BVH ordered crossing cast (hollow bores pass unobstructed; crossing chords consume zero beam range). Each face declares one channelwise response: `Absorb`, `Reflect` ($\rho$, $\mathbf{d}' = \mathbf{d} - 2(\mathbf{d}\cdot\mathbf{n})\mathbf{n}$), `Transmit` ($\tau$, optional diverging spread), `Split` ($\rho + \tau \le 1$), or `Relay` (ports with $\sum \tau\cdot\text{mask} \le 1$). Bounded to max depth **16** interactions, **128** segments per emitter, terminating below **0.001 W** total power or **1e-4 m** range.

---

## 6. Acoustic Wave Propagation (Story 14.0 `ENGINE-ACOUSTIC`)

- **Tick-Start Evaluation (One-Tick Latency Matching Optics):** Serves coalesced trigger/paid/contact/airflow-probe requests from tick $n - 1$ against tick-$n - 1$ committed poses.
  - Occurrences carry origin, axis, pattern (`Cone` with half-angle or `Omnidirectional`), tone band, strength $\in (0, 1]$, and lifetime (`Pulse` or single `Sustained` start/stop), decaying by declared falloff law at finite wave speed (`0` past range; own colliders never self-occlude).
  - Segment casts query collider transmission factors ($\in [0, 1]$, default `0` opaque); typed `Audio` duct routes delay by `length/speed` with loss $\le 1$ and lineage loop bounds; redirecting surfaces spawn attenuated child occurrences.
  - Band-masked receivers commit **the strongest admissible in-band arrival** every tick (**never summed**) or accumulate via declared gain/decay time constant; paid emitters require store capacity/continuous-work grant.
- **One-Way Event Publication:** Publishes immutable emission payloads `(origin, direction, strength, tone)` to the SPMC `EventRing` for non-blocking consumption by Animation (`Wavefront` cues) and Audio; muted browser audio never alters physics.

---

## 7. Thermal, Phase, Burn & Blast (`ENGINE-THERMAL`, `ENGINE-IGNITION-BLAST`)

- **Post-Optical Thermal Solve:** Applies residual electrical, friction, drive, and absorbed optical/radiation energy onto finite enthalpy thermal nodes, then solves Fourier conduction, surface convection, radiative exchange, and mass-advected enthalpy transport—with **zero temperature-setter shortcuts**. Parameter-bound buoyant lifts read prior-tick committed temperature via clamped monotonic bindings (`ENGINE-PARAMETER-BOUND-FRAMES`).
- **Oxidizer-Gated Burn & Occluded Blast:** Fuel stores combust above ignition temperature when oxidizer is present (scene atmosphere absent in `Vacuum`, or finite enclosure gas), crediting thermal nodes and radiant optical power while binding body mass and uniform collider scale at tick boundaries. Occluded radial blasts query segment casts to dynamic COMs inside range, conserving net momentum with energy-budget clamping $\sum J^2/(2m) \le E_{\text{charge}}$ and firing once per release (`Reset` restores).
- **Phase & Temperature Fracture:** Phase transitions (melting/freezing/boiling/condensation) and thermal weakening execute atomically at tick boundaries without re-merging separated fragments on cooling; `Reset` restores authored topology and stores.

---

## 8. Grouped Ionizing Radiation (`ENGINE-RADIATION`) & Surface Treatments (`ENGINE-SURFACE-STATE`)

- **Five Radiation Groups:** Models `Photon`, `Alpha`, `BetaMinus`, `FastNeutron`, and `SlowNeutron` emitted from finite decaying source populations alongside the post-substep optical pass, sharing the $1\text{ m}$ near-field law and batched crossing casts. Applies material chord attenuation ($\tau\,e^{-\mu\,\text{chord}}$), hydrogenous moderation (`FastNeutron → SlowNeutron`), absorption capture, and cross-product Lorentz magnetic deflection (`Alpha` vs `BetaMinus` deflect oppositely) into rate meters and integrating dosimeters.
- **Surface Treatments (`ENGINE-SURFACE-STATE`):** Declared treatment applicators with `TargetMask` selectors, cumulative contact dwell (`ENGINE-CONTACT-OBSERVATIONS`), and whole-number finite stores mutate a dynamic body's runtime contact-material value or surface tag overlay at step boundaries (resolved in canonical body order when store balance is tight; lasts cleanly until `Reset` without persisting into saves).
