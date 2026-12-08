# Dated investigation record (9 December 2026); not a prerequisite of any current document

# Engine-fitness coverage audit (9 December 2026)

Independent audit of whether the published engine design supports the whole designed catalogue. Requested by the owner on 9 December 2026.

- **Tree audited:** origin/main `ad2a50e3`, clean.
- **Read:** `docs/design/` (all 14 documents), the engine-first stories in `_bmad-output/planning-artifacts/epics.md` (lines 4422–5660), `docs/planning/invest/named-elements.md`, every spec under `docs/planning/elements/`, the readiness engine-stories index, and the requirement rows cited below.
- **Not read:** `.tools/` and the run logs.

## Verdict

**Fit with gaps.**

The architecture can express almost the whole catalogue as declaration data on one solver path. Out of 302 named identities:

- 291 are supported now, supported through a named engine story, or waiting on an owner-gated input that has an owner and an escalation route.
- 11 identities, plus 1 CAT spec, meet a genuine gap. There are three gaps (G1–G3), and each needs only a narrow design addition.

There is also a larger, cross-cutting problem: drift between `docs/design` and the story and convention texts that actually govern. The owner has ruled that `docs/design` is the design authority. That ruling turns each stale design statement into a risk that someone builds a second mechanism or the wrong one. See §5.

## 1. Counting universe and method

**Universe.** The headline counts cover the **302 named identities**:

| Identities | Count |
|---|---|
| EL | 242 |
| TH | 37 |
| RAD | 19 |
| GAP-04, GAP-06, GAP-07, GAP-09 | 4 |
| **Total** | **302** |

This matches `vertical-delivery.md:7` and `named-elements.md` ("302 actual named identities").

- **The 72 CAT specs** overlap these identities. They are reported in a separate overlap table and are not added to the 302.
- **17 index-only rows are excluded:**
  - 10 are umbrella scope indexes that forward to EL identities.
  - 7 are GAP product features (GAP-10 to 15 and GAP-17): editor, persistence, transport and UI. They carry no engine behaviour.

**Method.**

1. Each spec's own engine-capability probe table is the primary evidence. I counted every row whose status cell matches `missing` or `narrower`, with or without emphasis: **1,206 rows** (the 23 November index counted 1,192).
   - 13 rows are not counted against the engine:
     - S7 coverage admission and companion-package rows (tooling, not engine fitness);
     - the accepted CAT-023 "has fallen" limitation;
     - EL-059's "not needed" analogue read;
     - the three acceptance-table false positives the index names (CAT-018:159, CAT-042:186, EL-155:117).
   - **1,193 rows remain.**
2. I cross-checked every *Unblocks* line of the engine stories, with ranges expanded.
3. Classification rule. The worst applicable class wins, in the order c > d > b > a:
   - **(a)** No counted row, and no engine story beyond the re-platforming programme stories names the identity. Its capabilities exist in delivered code today; the engine programme only re-hosts them. Those programme stories are SPATIAL-QUERIES, ISLANDS-SLEEP, ONE-WAY-INSTALL, CAPABILITY-INSTANCES, WIRE-ABI, WASM-THREADS, INSTANCED-RENDERING, TICK-ALLOCATION and SOA-SIMD.
   - **(b)** Every counted row is owned by a named story whose text states the law or capability. Rows owned by Story 15.0 or CAT-023c count here (see §5.4).
   - **(c)** A required behaviour has no law in the design, or `docs/design` contradicts the element's spec. Contradiction counts because `docs/design` is the authority.
   - **(d)** A required row waits on one of these owner-gated inputs, each with an owner and an escalation route:
     - the ENGINE-FRACTURE prototype gate;
     - ROW-KERNEL planning inputs (7)–(20);
     - the JOINT-KINDS LL0 inputs;
     - the PP3 / OO8 / PP2 inputs of GAS-NETWORK, SIGNAL-NODES and LIQUID.
4. Overlay of the gate and input lists. A fracture consumer is (d) only when a prototype question names it among its dependent rows. EL-170 depends on no question, so it is (b) under ENGINE-FRACTURE.

The scripts that produced the counts were throwaway scratchpad programs and are not committed. Every number below was recomputed from the files at `ad2a50e3`.

## 2. Counts

| Class | Named identities (302) | CAT specs (72, overlap) |
|---|---|---|
| (a) supported now | **29** | 11 |
| (b) supported by the design through a named engine story | **232** | 57 |
| (c) gap | **11** | 1 |
| (d) open by owner-gated input | **30** | 3 |

Delivered packages: 45 (`elements/`). They cover 44 CAT specs and 21 named identities. Most delivered parts are (b) because they still carry residual rows owned by domain stories, for example the liquid buoyancy rows of the Ball and the Bowling ball.

## 3. Per-family table

Families are grouped by the dominant owning capability, not by the catalogue's "Type" label. Counts are for named identities; CAT specs are in brackets.

| Family | a | b | c | d | Total | Unusual members and how the design expresses them |
|---|---|---|---|---|---|---|
| Rigid passive and cargo | 28 [5] | 15 [13] | 0 | 0 | 43 [18] | EL-111 centrifugal governor: ordinary joints on a driven rotor. EL-164 alternating diverter: passage sensor, then a supplied blade. EL-081 message display: saturating count, then presentation only. EL-193 / CAT-023: offset centre-of-mass residual owned by CAT-023c (§5.4). CAT-015, CAT-048, CAT-054, EL-190: placement assistance in Story 15.0 (§5.4). |
| Jointed, driven and transmitted | 0 | 25 [5] | 0 | 9 [1] | 34 [6] | EL-218 crank: a rod pinned by two dynamic-support hinges, with no coupling law (JOINT-KINDS, coordinator decision 29). EL-054: transmissions in series (MECHANICAL-LINKS). EL-215 and CAT-065: `CompliantSurface` rows. EL-223: a ContactWork-free passive scoop. |
| Rope, cable and cutting | 0 | 12 [1] | 0 | 4 | 16 [1] | EL-066 and EL-078: one cutting-work law for spans and attachment seams (TENSILE-EXTENSIONS). EL-207: a dynamic guide with entry and exit tangents. EL-063: drum winding. |
| Fracture and failure | 0 | 0 | 0 | 10 | 10 | All wait on the fracture prototype gate. EL-084 and EL-088: fragments of a static or dynamic parent (q4, q5, q8). EL-159 to EL-161 and EL-186: parameter-valued limits (q6). GAP-09: fragment count against capture (q4). |
| Characters (driven dynamic base) | 0 | 4 | 0 | 0 | 4 | EL-082, EL-083, EL-087: light on an eye, read by a receiver, then a threshold, a contact and a drive. There is no agent or planner (coordinator decision 16). EL-086: a bumper stop, then an edge, a memory and two drives. |
| Field force, thrust and environment | 0 | 12 [2] | 0 | 0 | 12 [2] | EL-089 gravity pad: needs an upward summed field (FIELD-FORCE, magnitude bound only). EL-092, EL-104, EL-105: ambient jet reaction and angular drag (REACTION-THRUST). EL-060 and EL-227: a selector-filtered `TowardPoint` field. EL-124 and EL-125: the scene record. |
| Combustion and blast (non-thermal parts) | 0 | 2 | 0 | 0 | 2 | EL-093: an occluded radial impulse to dynamic centres of mass. By decision, a blast never breaks fragile parts directly (EL-093:152). |
| Gas, pneumatic and airflow | 0 [1] | 9 [1] | 2 [1] | 0 [1] | 11 [4] | EL-230 and EL-231: chambers on one prismatic coordinate. EL-042: converging nozzle regimes. CAT-003, EL-208 and EL-090 are in G3. CAT-070 Windmill: rotary-capture root branch, ROW-KERNEL input (11). |
| Liquid | 0 | 45 | 0 | 1 | 46 | EL-240 waterwheel and EL-229 hydraulic piston: capture-region and bound-store rows (ENGINE-LIQUID "Bodies"). EL-024 siphon and EL-035 wick: crested fitting with a prime. EL-034 and EL-171: porous stores. EL-052: tone selected by fill. EL-017: seat read point (OO8/PP2). |
| Thermal, phase and combustion | 0 | 30 | 2 | 5 | 37 | TH-06: a Relay whose inlet is a receiver aperture. TH-22 and TH-23: expansion binding to a position-drive rest, with the committed load published. TH-12 and TH-30: a converter refused above the Carnot fraction. TH-17 to TH-20: boil and condense rows, plus the expander efficiency cap. TH-01 and TH-02 are in G2. |
| Electrical supply | 1 | 9 [6] | 0 | 0 | 10 [6] | EL-233 generator: shaft-paid supply. EL-211: credited store. EL-196: store-paid drives (ROW-KERNEL and SUPPLY-DEMAND). |
| Signal, control and goals | 0 [4] | 8 [3] | 0 | 0 | 8 [7] | EL-122: ordered events. EL-123: protected end state (ENGINE-GOALS). EL-181 and EL-182: an edge over an electrical input (SIGNAL-NODES). |
| Optical | 0 [1] | 28 [22] | 0 | 0 [1] | 28 [24] | EL-173 lens and EL-174 prism: refraction declared as its result (spread or relay), never solved. EL-175 fibre: Relay across an Optical connection. EL-154: credit into a store. CAT-059: ROW-KERNEL input (15). |
| Acoustic | 0 | 11 [4] | 0 | 0 | 11 [4] | EL-049 resonator and EL-052 bottle: band and tone tables driven by committed scalars. EL-045 whistle: an observation-only airflow probe. EL-048 duct: a typed Audio route. |
| Radiation | 0 | 18 | 7 | 1 | 26 | G1 covers EL-128, RAD-02, RAD-03, RAD-04, RAD-12, RAD-14, RAD-15. RAD-13: decaying inventory. RAD-17: moderation via relay or attenuation. RAD-20: decay heat as a thermal inventory source. RAD-21: retention released on a dose threshold (LL0). |
| Granular and surface treatment | 0 | 4 | 0 | 0 | 4 | GAP-06 and GAP-07: grain is an inventory with fractions, not bodies (owner decision 14). EL-118 and EL-119: treatment regions. |
| **Total** | **29 [11]** | **232 [57]** | **11 [1]** | **30 [3]** | **302 [72]** | |

### Members by class

**(a)**

| Group | Members |
|---|---|
| Named identities | EL-053, 058, 059, 064, 065, 071, 072, 077, 091, 096, 098, 102, 107, 111, 116, 156, 157, 163, 164, 189, 195, 197, 202, 203, 206, 216, 238, 239, 242 |
| CAT specs | CAT-017, 022, 028, 033, 034, 035, 037, 053, 057, 064, 067 |

**(c)**

| Gap | Members |
|---|---|
| G1 | EL-128, RAD-02, RAD-03, RAD-04, RAD-12, RAD-14, RAD-15 |
| G2 | TH-01, TH-02 |
| G3 | EL-090, EL-208, CAT-003 |

**(d)**, with the gate or input each one waits on:

| Gate or input | Members |
|---|---|
| Fracture prototype gate, with the question that names the element | EL-073 (q5, q8); EL-084 (q4, q5, q8); EL-088 (q4, q5, q8); EL-101 (q8, plus PP3); EL-106 (q8); EL-159, EL-160, EL-161 (q6); EL-186 (q6); GAP-09 (q4, q8, plus PP3 FO-6); TH-03 (q1, q4, q6); TH-16 (q6) |
| ROW-KERNEL input (11) | CAT-070 |
| ROW-KERNEL input (14) | EL-068 |
| ROW-KERNEL input (15) | CAT-059 |
| ROW-KERNEL input (16) | TH-30 |
| ROW-KERNEL input (17) | EL-217, EL-220, EL-221, EL-222, EL-241 |
| ROW-KERNEL input (19) | EL-068, EL-199 |
| JOINT-KINDS LL0 (HH1/HH2, JJ2/JJ3, KK1/KK2, EF/BH/VG items) | CAT-071, EL-057, EL-224, EL-225, EL-226, EL-228, EL-235, RAD-21, TH-33 |
| LIQUID OO8/PP2 | EL-017 (W14), TH-15 (G2) |

The G3 elements also wait on the fracture gate's q8 and on PP3.

### Same-package pairs in different classes

| Pair | Why the classes differ |
|---|---|
| CAT-028 (a), EL-209 (b) | EL-209 adds the Electrical and Shaft supply modes, which SUPPLY-DEMAND owns. |
| CAT-067 (a), EL-204 (b) | EL-204 carries the solid-strand closure re-check, owned by CONNECTION-MATERIALS. |
| CAT-064 / EL-189 (a), against CAT-001 / EL-187 and CAT-014 / EL-188 (b) | The Ball and the Bowling ball carry liquid-buoyancy and atmosphere rows (LIQUID, FIELD-FORCE). The Tennis ball has none. |

## 4. Gap list

### G1: radiation channels and charged-particle steering. `docs/design` contradicts the radiation conventions

**Design side.**

- `docs/design/multi-domain-simulation.md:97` declares "Five Radiation Groups: Photon, Alpha, BetaMinus, FastNeutron, SlowNeutron".
- The same line applies "cross-product Lorentz magnetic deflection", a solved law.

**Other side.**

- ENGINE-RADIATION has seven channels, with three photon bands:
  - `epics.md:5414`: "seven more channels";
  - `epics.md:5419`: "PhotonSoft, PhotonMedium, PhotonHard, Alpha, BetaMinus, NeutronFast, NeutronSlow".
- `RAD-08-radiation-rate-meter.md:188` says the same and adds: "'Gamma' and 'X-ray' name sources, not channels: penetration depends on the band".
- On deflection, `RAD-08:211` says "A curved path is declared as its result, never solved".
- `RAD-14-magnetic-deflector.md:105` says "These results are declared; no arc is traced at Run".

**Dependent rows.**

| Spec | Row or line | What depends on the difference |
|---|---|---|
| RAD-02 | A7 (`:122`), `band` Choice (`:34`) | photon band |
| EL-128 | D4 (`:86`), "penetration follows the band" (`:70`) | photon band |
| RAD-12 | T6 (`:118`) | photon band |
| RAD-14 | outlet values (`:105`) | declared steering |
| RAD-15 | K8 (`:124`) | declared steering |
| RAD-03, RAD-04 | deflector layout values (RAD-03:91–92) | declared steering |

**Why it matters.** The design is the stated authority. Under the five-group text, a Soft, Medium or Hard X-ray emitter and a band-dependent shield lesson cannot be expressed: one Photon coefficient per material cannot make Hard pass a slab that stops Soft. Separately, an implementer would build a Lorentz trajectory solver, which is a second ray mechanism beside the one optical solve. The conventions deliberately avoid it.

**Minimal fix.** Rewrite `multi-domain-simulation.md` §8 to the ENGINE-RADIATION contract:

- the seven channels, a closed set on the one optical solve;
- per-channel attenuation rows;
- moderation and steering as declared Relay or attenuation results, never a solved trajectory.

This is a documentation change plus the sweep the owner requires. No story change.

### G2: oxidiser in a finite enclosure. A cross-domain coupling the gas store cannot carry

**What the design promises.**

- `multi-domain-simulation.md:90`: fuel burns "when oxidizer is present (scene atmosphere absent in `Vacuum`, or finite enclosure gas)".
- ENGINE-IGNITION-BLAST (`epics.md:5493`): "the oxidiser read from the scene atmosphere (absent in Vacuum) or an enclosure's finite gas store".

**What the gas store can hold.** The ENGINE-GAS-NETWORK store record (`epics.md:4930`, *Mixtures*) holds "one carrier gas and one vapour component (air and water vapour)".

- It has no oxidiser species and no oxygen fraction.
- No row debits oxidiser for a burn, and no row adds combustion products.

**What the elements and requirements need.**

- `TH-01-candle.md:203` (F3): "draws its oxygen from that enclosure's finite gas store … and goes out below an oxygen fraction of 0.15". TH-02 follows it (`TH-02-fire-bowl.md:136`, `:145`).
- TX-14 (`requirements.md:4068`): "Generic gas transport limits reactant delivery … Change a physical ventilation aperture … quantify reaction/product/energy changes". Campaign levels 61, 62, 86 and 149.
- IX-28 (`requirements.md:3935`) and IX-30 (`:3937`) also require reactant depletion and products.

**Why it matters.** Ventilation-limited burning is a taught mechanic in four campaign levels. With the current record, a sealed and a vented candle behave identically.

The element rows defer enclosure cases "until an enclosure part exists", and no enclosure identity is in the catalogue. So two things are missing: the law, and the part that would exercise it.

**Minimal fix.** In ENGINE-GAS-NETWORK, generalise the store mixture from "carrier + one vapour" to a declared closed set of species, at least oxidiser, inert carrier, vapour and product. Then in ENGINE-IGNITION-BLAST, add one burn-stoichiometry row: oxidiser debited per kilogram of fuel, products credited, and an extinction fraction. Both stay under the existing Dalton's-law sums. The coordinator must also decide which catalogue part provides the "physical ventilation aperture". Any vented `GasStore` package with a valve would do.

### G3: lift scaled by remaining gas. A delivered law with no target design

**What is delivered.**

- `CAT-003-balloon.md:40`: "lift `buoyancy` and `drag`, scaled by the atmosphere's relative pressure and by the remaining gas fraction". Marked present at `:70` (`IAmbientLoadElement`).
- `EL-208-balloon.md:99`: "Lift is proportional to the remaining gas fraction, so an empty store gives zero lift".
- `EL-090-steerable-blimp.md:189` (A10): "ruptures once, the store empties, the craft falls".

**What the design says.**

- No `docs/design` text states this law. `grep` for gas fraction or ambient load in `docs/design` finds nothing.
- ENGINE-THERMAL (`epics.md:5036`) says "Buoyancy in air is one law: a body declares its ambient lift, a declared acceleration". It binds lift only to temperature, through the committed-state binding.
- That binding's closed set holds only A(1 − T_ref/T), plus the falling family that fracture adds (`element-packages-and-bundles.md:73`). It has no form A × store fraction. The story text (`epics.md:5293`, ENGINE-PARAMETER-BOUND-FRAMES "Committed-state binding") names no other member, and its acceptance tests only a temperature-style non-linear binding.
- ENGINE-GAS-NETWORK deletes "the sphere-only gas coupling" and replaces the store that the delivered scaling reads (Deletes line, `epics.md` ENGINE-GAS-NETWORK).

**Why it matters.** "Pop the balloon to drop the load" is a core puzzle outcome. Once GAS-NETWORK lands, the delivered behaviour has no target law. Keeping it would need a second, hard-wired binding path beside the committed-state binding, which the one-mechanism rule forbids.

**Minimal fix.**

1. Add `A × fraction` (a linear form over a committed store fraction, clamped) to the committed-state binding's closed set. ENGINE-GAS-NETWORK should own this, because it already re-qualifies CAT-003.
2. State in `multi-domain-simulation.md` §3 that a declared ambient lift may be bound to its store's committed fraction and to the atmosphere's relative factor.

## 5. Architecture assessment

### 5.1 Clarity, layering, one solver path, element-free, one-way flow: largely met

**Layering.** The engine is layered cleanly:

- L0–L8 plus the step scheduler S (`architecture-and-isolation.md:111–140`);
- named tables as the only interface between layers;
- acyclic seams, with every path back to a lower layer crossing a committed boundary;
- no trial, replay or bisection anywhere.

**One solver.** There is one `Row` table and one kernel contract for every joint, drive, strand, compliant bed, actuator, cut and capture.

**Domains.** Each domain sits in one slot of one tick order (`physics-core-and-soa.md` §4).

**Element-free.** The design is element-free in substance. The hard cases are resolved as data:

- characters reduced to joints on a dynamic base, driven by light;
- lenses, prism, fibre and charged-particle steering as declared results;
- the blast–fragile boundary as a decision;
- the waterwheel and hydraulic piston as general liquid rows.

**One-way flow.** Physics feeds animation, and both feed the renderer and audio. Nothing flows back (`architecture-and-isolation.md:150–155`).

### 5.2 The main threat: `docs/design` lags the governing story and convention texts

Combined with the owner's rule that `docs/design` wins over specs and contracts, each item below invites a wrong or second mechanism. None blocks an element except G1.

| # | `docs/design` states | Governing text states | Risk |
|---|---|---|---|
| D1 | five radiation groups and solved Lorentz deflection (`multi-domain-simulation.md:97`) | seven channels; steering declared, never solved (`epics.md:5414`, `:5419`; RAD-08:188, :211) | G1 |
| D2 | fixed optical limits: depth 16, 128 segments, 0.001 W, 1e-4 m (`multi-domain-simulation.md:73`) | declared per-emitter segment and interaction limits (`epics.md:5391`); invariant 10, no fixed capacities (`architecture-and-isolation.md:101`) | an engine constant where package data is required |
| D3 | MNA is part of the one canonical supply mechanism (`README.md:64`; `multi-domain-simulation.md:36`) the acceptance of the earlier Epic 9A documentation story (`epics.md:2842–2845`, historical) required the docs to say "no Modified Nodal Analysis exists … a named later capability, delivered only when an element first needs it"; no current engine story owns MNA; every spec's electrical ratings are "read by nothing" (e.g. `EL-086:55`) | an orphan capability that no element needs (over-engineering), stated as canon |
| D4 | thermal step solves "radiative exchange" (`multi-domain-simulation.md:89`) | thermal convention T3: no node-to-node radiation; radiant heat is light (`TH-09-insulating-panel.md:127`); ENGINE-THERMAL has one link law | a second heat-transfer law |
| D5 | gas paths follow `q = conductance·max(ΔP, 0)` (`multi-domain-simulation.md:60`) | the cracking relief "passes the one throat law's flow (choked or subsonic)" (`epics.md:4933`) | two flow laws for one path kind |
| D6 | liquid slosh updates centre of mass and inertia through `MassDelta` (`multi-domain-simulation.md:62`); phase change goes through `ShapeDelta`/`MassDelta` (`:91`) | "no added inertia (a new mass-source kind)" (`epics.md:4972`); boiling moves mass into a gas store's vapour component (`epics.md:5029`) | ambiguity over the one mass-change channel (seam 5) |

**Recommendation.** Before ENGINE-GAS-NETWORK starts, run one documentation slice that rewrites `multi-domain-simulation.md` §2, §4, §5, §7 and §8 to the story contracts. Under the owner's sweep rule, that slice must also remove the stale text.

### 5.3 Cross-domain couplings the catalogue or requirements need that no layer owns

1. **Oxidiser and product species between burn and gas stores (G2).** Needed by TX-14, IX-28 and IX-30.
2. **Gas-store fraction to declared ambient lift (G3).**
3. **Sublimation and vapour deposition (IX-26 and IX-27, `requirements.md:3933–3934`; decisions S552 and S553).** There is no law in `docs/design` §7, no ENGINE-THERMAL phase row (melt, freeze, boil, condense and evaporate only) and no element. These are outside the named catalogue, so they are not counted. The process rows (campaign level 88) should either be retired or gain a phase row in ENGINE-THERMAL.

Every other coupling checked in this audit has one owner. Each pair below links to its owning text:

| Coupling | Owner |
|---|---|
| Liquid to thermal enthalpy | THERMAL T2, inside the liquid step |
| Optical or radiation absorption to heat or supply | one absorbed record per collider; THERMAL credited store |
| Radiation to light (RAD-12) | credited store paying an optical emitter |
| Gas to liquid | LIQUID gas edge |
| Gas flow to sound | an airflow probe or an observation emitter |
| Liquid fill to tone (EL-052) | 14.0 tone table |
| Friction to heat | THERMAL frictional source |
| Temperature to strength | fracture q6 (d) |
| Dose to release | a threshold and a retention request |
| Airflow to convection | THERMAL ambient multiplier |

### 5.4 Engine behaviour owned outside the engine stories

- **CAT-023c owns an engine correctness fix.** `EL-193-domino.md:57`: the worker writes the body origin into lanes that the host reads as the centre of mass, so the two agree only while the offset is zero. This is a pose-wire defect that affects every offset body. It is owned by an element story, which breaks the engine-first rule (REQ-12). It should move to ENGINE-WIRE-ABI or ENGINE-STATE-DELTAS.
- **Story 15.0 is narrower than its consumers.** The design states placement blending as a general capability for any movable static part (`difficulty-and-assistance.md:21–22`). Story 15.0's text owns only the CAT-049 and CAT-050 criteria (`epics.md`, Story 15.0). CAT-015:76, CAT-048:84, CAT-054:43 and EL-190:51 record that gap. The fix is to widen the story's scope line. No design change is needed.

### 5.5 Load on owner-gated inputs

30 of the 302 identities (10 %) are (d):

- 12 on the fracture gate: the 10 in the fracture family, plus TH-03 and TH-16. EL-090 and EL-208 also wait on it but are counted under (c), for G3.
- 8 on the JOINT-KINDS LL0 hold rules, plus CAT-071.
- 8 on ROW-KERNEL inputs (14)–(19), plus CAT-059 and CAT-070.
- 2 on the liquid seat inputs.

The fracture gate and the LL0 hold rules are the two decisions with the widest effect on the catalogue. Both have a named owner (the coordinator, then the owner on failure), so no catalogue identity is unowned.

## 6. Limits of this audit

- (b) relies on the story text stating the law. I read the domain stories' contracts and sampled the unusual members of each family against them. I did not re-derive every one of the 1,193 rows against its story clause.
- (a) means the spec's own probe finds every capability present in delivered code. I spot-checked the section 3 tables of EL-053, EL-111, EL-156, EL-157, EL-163 and EL-164: each states 0 missing and 0 narrower. The engine programme still re-hosts that code, and the next production build has not re-qualified any of it.
- Browser qualification is out of scope and remains pending.
