# Parallel Performance Budgets & Release Qualification

This specification defines the multi-worker performance targets, memory endurance rules, GPU instancing controls, and hardware measurement protocol pairing [Standing Requirements](../delivery-workflow.md#standing-requirements) with the [Game-Grade Numerical Envelope](physics-core-and-soa.md#game-grade-envelope).

> **Progressive Disclosure Guide:**
> - **Level 1 (§1):** Independent parallel execution rates & zero-fallback rule.
> - **Level 2 (§2):** Quantitative Release-Gate Budgets (`p95`/`p99` CPU, GPU, freshness, memory, startup).
> - **Level 3 (§3–§4):** Real-browser scenario matrix and rendering/worker cost controls (open engine backlog tracked in [Architecture & Isolation](architecture-and-isolation.md#current-status)).

---

<a id="architecture-under-measurement"></a>
## 1. Parallel Architecture Under Measurement

Three concurrent execution contexts run unilaterally, each at its own rate, with one-way data flow (`physics → animation → renderer`, `physics → renderer`). Physics keeps its tick whatever the drawing rate:
- **Simulation Worker (`WasmEnableThreads` + `wasm-simd128`):** Committed `60`, **120** (default), or `240 Hz` tick (`8/4/2 × 480 Hz` substeps) in Full-AOT (`LLVMOnly`) WASM Threads over 64-byte-aligned columnar SoA shared memory (`ENGINE-SOA-SIMD`), publishing to `EventRing` and the tick ring (`19`/`31`/`55` slots at `60`/`120`/`240 Hz`) without ever blocking on cosmetic consumers (`ENGINE-ONE-WAY-INSTALL`).
- **Animation Worker (`60 Hz`):** Independent declarative curve evaluator (`AnimationBatch` / `BindingDescriptorId`), reading coalesced state and emitting one batched shared output table per pulse (`ENGINE-WIRE-ABI`).
- **Main-Thread Renderer (`30–144 FPS`, paced by the display):** AOT-compiled C# (`LLVMOnlyInterp`), always, except [what Mono still interprets](architecture-and-isolation.md): the download it adds is reported, not traded against speed. Universal **WebGL 2 (`drawElementsInstanced`) and WebGPU (`drawIndexed`) GPU-instanced** draw batches (`ENGINE-INSTANCED-RENDERING`), reading the tick ring at the page's playhead and `AnimationOutputBatch` into instance buffers with zero per-frame allocations.

Missing required browser capabilities (`crossOriginIsolated`, `SharedArrayBuffer`, `wasm-simd128`) display an explicit unsupported error state prior to `Run`—never downgrading to single-thread CPU fallback or dropping contacts, step fidelity, or hollow SDF accuracy.

---

## 2. Release-Gate Budgets

| Metric | Release-Checklist Target |
| :--- | :--- |
| **Frame Pacing (`REQ-02`)** | Aim `30–144 FPS`, paced by the display. On baseline hardware at 60 Hz: zero $>1\text{ s}$ window $< 30$ distinct frames/s across any Run; $\le 1\%$ missed 60 Hz slots; `p95 <= 18 ms`, `p99 <= 25 ms` |
| **Physics Tick (`REQ-04`)** | Complete 120 Hz tick (4 substeps, each with the kernel's Push and Relax solves per awake island holding a row and one PostBounce solve per restitution group, plus at most two Kick solves per group holding a kick row, the second only when a store cannot pay ([the rule](physics-core-and-soa.md#kick-solves)), networks, events, in-place ring writes) `p95 <= 2.5 ms`, measured in WASM SIMD on the reference devices at this gate. The native costs in the [Solver Annex](physics-core-and-soa.md#solver-annex) exceed it and do not establish it |
| **Animation & Bridge (`REQ-04/05`)** | Animation worker `p95 <= 2 ms`; bridge CPU service `p95 <= 1 ms` per displayed frame |
| **Main-Thread CPU / GPU (`REQ-04`)** | Main-thread total `p95 <= 10 ms` at 60 Hz (`5 ms` host/orchestration, `2 ms` UI, `3 ms` GPU submit); async GPU `p95 <= 8 ms` where supported |
| **Freshness & Responsiveness (`REQ-05`)** | Snapshot/animation sample age `p95 <= 33.3 ms`, `p99 <= 50 ms`; canvas input-to-visible `p95 <= 100 ms` |
| **Clock Independence (`REQ-03`)** | Identical simulated outcomes across Animation `30–120 Hz` and Render `30–144 Hz`; sustained wall ratio `0.99–1.01` |
| **Memory Endurance (`REQ-10`)** | Zero steady-state allocations per tick/frame at fixed topology (`ENGINE-TICK-ALLOCATION`); zero worker/listener/lease leak across 20 Run/Reset + Save/Load cycles and 20 level loads |
| **Startup Latency** | Usable workshop $\le 15\text{ s}$ cold / $\le 5\text{ s}$ warm local; $\le 5\text{ s}$ at `20 Mbps / 50 ms RTT` |
| **Hitches & Resilience** | Zero stalls $> 50\text{ ms}$ post-warmup; passes 10,000-message reorder/saturation/duplicate/hidden-tab/unresponsive-renderer stress |

Thresholds alter only by explicit owner approval prior to a run; missing hardware metrics keep that gate `Incomplete`.

---

## 3. Measurement Protocol & Scenario Matrix

1. **Reference Devices:** Named integrated-GPU desktop/laptop and named physical mid-range mobile device (Chrome via Playwright required; real Firefox/Safari checks).
2. **Production Bundle Verification:** Capture stage timings on diagnostic Release builds, then confirm final budgets on diagnostics-stripped production bundles (compressed Wasm size, Brotli/gzip transfer, draw calls, unique batch count, triangles, allocations, GPU pass time).
3. **Real UI Construction Scenarios (`10 s` warmup, $\ge 3$ matched Runs + `5 min` thermal run):** Empty bench; sparse vs doubled populations ($O(N \log_4 N)$ Quad-BVH scaling); dense 16-body stacks + disturbed support; `64 m/s` vs `1 cm` walls & hollow compounds; ropes/joints/motors/springs/airflow assemblies; overlapping beams/cones/wavefronts; coupled multi-domain chains (`electrical → motor → contact → heat`, `light → heat → flow`, `pressure → actuator`, `radiation → sensor → gate`); rapid Run/Reset, lagging-renderer continuity, & tab-visibility cycles.

---

## 4. Parallel Rendering & Worker Cost Controls

- **GPU Instanced Batching (`ENGINE-INSTANCED-RENDERING`):** Group repeated element geometry and strands strictly by `(Mesh, Material)` using immutable shared meshes/materials and per-instance attribute transforms/colors (`gl.drawElementsInstanced` / `renderPass.drawIndexed`), keeping draw batches invariant to placed instance counts (`0` per-body node transform writes); suppress idle redraws only when camera, UI, animation, and inputs are settled; apply enum-typed DPR caps preserving silhouettes ([Visual & UX Design](visual-and-ux-design.md)).
- **Worker Execution:** Dual persistent Quad-BVH static/dynamic separation (`ENGINE-SPATIAL-QUERIES`), 64-byte-aligned shared-memory SoA tables (`ENGINE-SOA-SIMD`), DSU sleeping islands + bounded island worker pool (`ENGINE-ISLANDS-SLEEP`, `ENGINE-PARALLEL-ISLANDS`), one Push and one Relax kernel call per awake island holding a row and one PostBounce call per restitution group, plus at most two Kick calls per group holding a kick row, the second only when a store cannot pay ([the rule](physics-core-and-soa.md#kick-solves)), with no trial substep, replay or further round, `WorkshopTickLoop` (max 4 ticks/turn; lateness over `100 ms` is [given up](worker-transport-and-lifecycle.md#lost-time), never a stop), zero per-tick allocations (`ENGINE-TICK-ALLOCATION`, `Scratch<T>`), with AOT/SIMD size vs throughput tuned cleanly inside one path.
