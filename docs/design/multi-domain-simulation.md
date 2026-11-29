# Unified Multi-Domain Simulation & Finite Conservation

Every non-mechanical physical domain shares **one canonical kernel, one state schema, and one Cross-Domain Exchange conservation protocol** across the [combined tick order](../planning/elements/EL-176-red-laser-emitter.md#combined-tick-order) of [Physics Core](physics-core-and-soa.md#solver-model). Zero domain shortcuts, free-energy pumps, or per-element equations are permitted.

> **Progressive Disclosure Guide:**
> - **Level 1 (§1):** Cross-Domain Exchange Record, conservative `f32` bulk/remainder pairs (`StorePayment`/`SourcePayment`), & `ContactWork`.
> - **Level 2 (§2–§3):** `Electrical` (supply routes/MNA + finite sources + switches) and `Fluid & Gas` (`SealedGas` 12.1b, `Chamber`, `Nozzle`, parallel `Airflow` 12.2 / `RotaryCapture` 12.3).
> - **Level 3 (§4–§7):** `Optical` spectral rays, `Acoustic` wave propagation, `Thermal` enthalpy/phase/atomic fracture, and `Radiative` grouped transport.

Linked authorities: [Element Packages & Bundles](element-packages-and-bundles.md), [Physics Core](physics-core-and-soa.md), [Sensors, Controllers & Event Ring](sensors-controllers-and-events.md).

---

<a id="reservoir-declaration-and-behaviour"></a>
## 1. Finite Stores & Cross-Domain Conservation

All consumable stores—`ElectricalSource`, `ContactWork`, `SealedGas`, `LiquidReservoir`, `ThermalStore`, and `RadiationSource`—instantiate one bounded-reservoir conservation protocol:
1. **Finite Declarations & `f32` Bulk/Remainder Settlement:** Fixed capacity and initial balance are validated atomically at compile. Finite work stores, electrical balances, and phase entitlements use **one source-owned nonnegative `f32` bulk/remainder pair** without per-consumer copies. Charging, discrete releases, contact work (`StorePayment`), electrical source allocation (`SourcePayment`), and continuous work settle exact accepted per-commit joules (sub-ULP spend retained without rounding free energy; Reset restores initial balances and clears remainder; rejected trials restore snapshots).
2. **Cross-Domain Exchange Record (One Shared Currency):**
   $$\text{Exchange} = (\text{sourceStoreId},\; \text{sinkStoreId},\; \text{quantityUnit},\; \text{proposedSignedAmount},\; \text{conjugateWorkOrEnthalpy},\; \text{speciesId},\; \text{interval},\; \text{declarationId})$$
3. **Joint Proportional Debiting:** Due discrete chamber releases retain full-charge admission first; phase credits follow (`ElectricalSupply.Reserve`); continuous consumers share remaining budgets by requested joules ($u \times \text{impulse}$) via fixed proportional reservation (`ProportionalAllocation.Grant`) with no same-substep unused-grant redistribution.

### Single Latched Work Capability (`ContactWork`, `64 B`)
Bumpers, launched cannons, and latched wound springs instantiate **one** `ContactWork` + finite store record (`TargetSpeed`, `AdmissionSpeed`, `Cooldown`, `TargetSelector`, `Preload`, `AvailableWork`, `SuppliedThisTick`): wind-up work credits the store up to preload/capacity, release debits work strictly once upon valid latch/impact admission, and unlatched or empty stores emit zero impulse.

---

## 2. Electrical Supply & MNA Subsystem

- **One Execution Path (`CompiledSupplyGraph`):** Compiled solely by `WorkshopSupplyCompiler` from `PowerOut` / `PowerIn` port edges. Evaluates reachability from enabled non-empty `ElectricalSource` nodes through closed relay switches and electrical gates (`Both`/AND, `Or`, `Nor`, `Nand`, `Xor`) to drive/consumer slots (sampling controls + committed energy + scheduled contact state before physics, then candidate energy for oscillator advancement; Modified Nodal Analysis (MNA) joins when required by its consuming story).
- **No Signal Free Energy:** Activation gates control relay conductivity only—electrical consumers still debit the upstream `ElectricalSource` ledger (`SourcePayment`; drive debiting closes under `ENGINE-SUPPLY-DEMAND`).

---

<a id="airflow-transfer"></a>
<a id="rotary-capture"></a>
<a id="sealed-gas"></a>
## 3. Conserved Fluid, Gas & Airflow Subsystem

Every fan, bellows, compressor, reservoir, hose, valve, nozzle, balloon, pump, and windmill composes **one fluid/gas conservation pipeline** combining these shared records (with Story 12.1b/12.2/12.3 current capabilities and `ENGINE-GAS-NETWORK` / `ENGINE-LIQUID` targets noted in [Architecture & Isolation](architecture-and-isolation.md#current-status)):

| Record | State Variables (`f32`) | Shared Governing Law |
| :--- | :--- | :--- |
| **`Airflow` Source** | Flow speed $u$, force $F$, power $P$, balance $E$, cone bounds, exact same-instance collider exclusions (hub), enabled flag | For $u > 0$, substep force allowance $= \min(F, P/u, E/(u\,\Delta t))\text{ N}$ ($u=0$ emits nothing). Supports selectable `SelfContained` store (`14,400 J`), direct electrical demand, or ideal nonreversing coupled shaft coordinate (`Shaft`). |
| **`Airflow` Receiver** | 4-sample wall-occluded exposure weight $w \in [0, 1]$, sample velocity $v$ relative to moving nozzle frame along flow axis | Conductance $c = (F/u)\,w\,\text{pressureScale}$; branch demand $= c\,\max(u - v, 0)$, capped and jointly allocated; paired opposite force + complete offset moment react onto nozzle. |
| **Rotary Capture (12.3)** | Hinge speed $\omega$, inertia $I$, dynamic pitch $p$, damping $b$, response $g$ (`rad/s/N`), cut-in $0.05\text{ N}$, cap $\Omega_{\max} \le 12\text{ rad/s}$ | From frozen candidate state: below cut-in $|\sum R_0|$, active capture is zero ($b = p_{\max}/g$ passive). Above cut-in, $\Omega = \operatorname{clamp}(g R_0, -\Omega_{\max}, +\Omega_{\max})$, selecting the first positive boundary of $H(p) = \operatorname{sign}(\Omega) R(p, \Omega)$ up to $p_{\max}$ with $b = p R(p, \Omega)/\Omega \ge 0$. External backdrive may exceed $\Omega$; calm air coasts passively. |
| **`SealedGas` Store (12.1b)** | Mass $m$, volume $V$, internal energy $U$, $R, C_v$, `Standard` or explicit `Vacuum` construction boundary | $P = P_{\text{amb}} + P_{\text{gauge}}$, adiabatic $\Delta U = U_1((V_1/V_2)^{R/C_v} - 1)$. Open outlet discharges $q = \text{conductance}\cdot\max(P_{\text{source}} - P_{\text{boundary}}, 0)$ isobarically with momentum/KE; canonical empty state is $m=V=U=0$; non-pierced contact integrity can latch and open the store on subsequent accepted substeps. |
| **`Chamber` & `Nozzle`** | Piston-coupled volume $V(x)$; throat area & regime (`NoFlow`/`Subsonic`/`Choked`) | Adiabatic piston effort; converging nozzle emits mass/enthalpy/thrust (`Bellows` slider drives nozzle $u = -\text{sliderSpeed}\times 15$ with $4\text{ N}\cdot\text{s/m}$ refill damping). |
| **`Liquid` & `Gas` Ports** | Hydrostatic head, pipe conductance, valve state, transported species/mass | Target `ENGINE-GAS-NETWORK` & `ENGINE-LIQUID`: shared species/mass/enthalpy/buoyancy without copying stores or gaining free energy. |

*(Clamps: shared body accelerations $\le 64\text{ m/s}^2$, angular $\le 1024\text{ rad/s}^2$; directly authored constant acceleration fields $\le 16\text{ m/s}^2$, while force-rated airflow transfers carry no separate $16\text{ m/s}^2$ cap; all impulses/reactions/work scale together cleanly on clamp.)*

---

## 4. Optical Ray Propagation (Target: `ENGINE-OPTICAL`)

- **Single Discrete Spectral Ray Solver:** Evaluated at `Run` and updated cleanly in its `combined tick order` slot (readings act from the next tick or frozen staged order).
- **Channel Budget & Geometry:** Emits collimated rays (`Laser`) or cones (`Flashlight`) carrying finite linear-RGB spectral power `(R, G, B)`. Evaluates ray-collider intersections (hollow bores pass unobstructed), specular mirror law ($\theta_r = \theta_i$), prism dispersion/lenses, `50/50` splitters, combiners (co-directed segment summation), and RGB bandpass absorption without granting infinite energy.

---

## 5. Acoustic Wave Propagation (Target: Story 14.0 `ENGINE-ACOUSTIC`)

- Traces discrete directional cones ($35^\circ$) and closed duct/resonator paths with bounded attenuation, propagation speed, and wall occlusion—never generating unattenuated feedback loops.
- Publishes one-shot acoustic occurrences (`Wavefront` descriptor inputs: `origin`, `direction`, `strength`, `tone`) to the `EventRing` for parallel Audio / Animation presentation; muted browser audio never alters physics.

---

## 6. Thermal, Phase & Material Topology (Target: `ENGINE-THERMAL`)

- Exchanges heat cleanly across finite enthalpy stores via Fourier conduction, surface convection, radiative absorption, and combustion reactions gated by oxidizer mass, ignition temperature, and extinction thresholds—**zero temperature-setter shortcuts**.
- Temperature-dependent strength and fracture/cutting/melting execute atomic topology transactions at tick boundaries, keeping separated fragments unmerged on re-cooling; `Reset` restores exact initial topology and stores.

---

## 7. Grouped Ionizing Radiation

- Models five discrete groups (`Photon`, `Alpha`, `BetaMinus`, `FastNeutron`, `SlowNeutron`) emitted from finite decaying source populations.
- Applies material path stopping/attenuation intervals, hydrogenous moderation (`FastNeutron → SlowNeutron`), absorption capture, and cross-product Lorentz magnetic deflection (`Alpha` vs `BetaMinus` deflect oppositely; neutral groups travel straight) into rate meters and integrating cargo dosimeters.
