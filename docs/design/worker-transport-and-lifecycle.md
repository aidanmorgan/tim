# Worker Execution, Wire Protocol, Clocks & Lifecycle

This document unifies **execution ownership, single-schema version-free FlatBuffers boundaries (`ENGINE-WIRE-ABI`), WASM Threads zero-copy shared memory (`ENGINE-WASM-THREADS`), unilateral one-way install/commit (`ENGINE-ONE-WAY-INSTALL`), demand-grown leases/credits, host lifecycle & `M01`–`M28` atomicity, `WorkshopTickLoop` bounded scheduling, and the single master session clock (`clock-master.js` / `PhysicalTime`)**.

> **Progressive Disclosure Guide:**
> - **Level 1 (§1):** Parallel execution ownership (`Browser`, `Simulation` WASM Threads, `clock-master.js`, `Animation`, `Audio`).
> - **Level 2 (§2–§3):** Single schema (`schemas/workshop_wire.fbs`) + C#-to-TS enum generation, unilateral one-way physics commits, & demand-grown lease/credit storage.
> - **Level 3 (§4):** Host lifecycle state machine (`Building`/`Running`/`Paused`/`Completed`/`Faulted`) and `M01`–`M28` atomic rollback.
> - **Level 4 (§5–§7):** Single master clock derivation, `PhysicalTime` / exact `nq/p` rational pulses, derived-depth `WorkshopPoseRing` & schema clock/schedule records.

Linked authorities: [Architecture & Isolation](architecture-and-isolation.md), [Physics Core](physics-core-and-soa.md), [Animation Engine](animation-and-rendering.md).

---

<a id="ownership-and-assemblies"></a>
## 1. Parallel Context Ownership & Single-Writer Rules

- **Main Thread (`CuriousContraptions` / `CuriousContraptions.web`):** Construction edits, bundle loading (`PartRegistry`), compilation, `WorkshopCommandRouter`, `WorkshopSaveCodec`, display interpolation from `WorkshopPoseRing`, and universal WebGL 2 / WebGPU GPU-instanced submission.
- **Simulation Worker (`CuriousContraptions.Simulation`, WASM Threads + `wasm-simd128`):** Built with Full-AOT (`LLVMOnly`) + `WasmEnableThreads` over shared linear memory (`crossOriginIsolated` required; unisolated contexts refuse atomically). Owns commands, discrete controllers, columnar SoA physics, `WorkshopRead`, and in-place SPMC `EventRing` / `WorkshopPoseRing` publication with zero producer byte copies.
- **Clock Master Context (`clock-master.js`):** Spawned and owned by Simulation; answers `ClockProbe` exchanges on the session `SharedArrayBuffer` clock ring without stalling solver ticks.
- **Animation Worker (`CuriousContraptions.Animation.Worker`, 60 Hz):** Reads latest-only coalesced physics epochs/`EventRing` occurrences, evaluates `AnimationBatch` tracks, and publishes one batched shared output table per pulse to presentation.

Zero Godot instances or managed heap references cross worker boundaries; every mutable field/buffer has **strictly one writer**.

---

<a id="wire-and-admission"></a>
## 2. Single-Schema Wire Protocol & One-Way Flow (`ENGINE-WIRE-ABI`)

- **Scalar & Text Rules:** Little-endian integers (`U8`/`U16`/`U32`/`U64`, `I64`), `0`/`1` booleans, explicit enums, finite `f32` payloads (`BigInt`/`DataView` in JS). Diagnostic `U64` is 16 lowercase hex digits; sessions are 32 hex digits; `I64` decimals omit `+`/leading zeroes/`-0`; UTF-8 strings are NUL-free $\le 4096\text{ B}$.
- **Single Zero-Version Schema (`schemas/workshop_wire.fbs`):** Size-prefixed FlatBuffers envelopes (`CWCM` Command, `CWRM` Response, `CCWO` ObservationBatch, `CCWS` SavedConstruction `(authoring)`) **and** all fixed shared-memory/boundary `struct`s (pose slot header/body record, event record, schedule control, animation control/batched output table, clock peer/probe/reply/receipt, motion piece, trace record, canonical body, physics read body, mechanical link, cadence settings) declare **once** in `schemas/workshop_wire.fbs` and generate C# + TypeScript accessors via build-time pinned `flatc` (`25.2.10`).
- **Closed Enums — Single Owner:** Closed enums crossing the wire declare once in `schemas/workshop_wire.fbs` (consumed directly by C# and TS). Non-wire closed enums declare once in C# and generate their TypeScript mirrors via the single build-time C#-to-TS generator (`ENGINE-CAPABILITY-INSTANCES`). Unknown-field refusal derives directly from generated table accessors across every table; **zero hand-coded byte offsets or vtable literals exist anywhere in C# or TypeScript**.
- **Unilateral One-Way Commit (`ENGINE-ONE-WAY-INSTALL`):**
  - Simulation publishes installation transitions (`Run`, `Reset`, `Step`, `Completed`, `Configure`) with monotonically advancing epochs and **commits immediately without waiting on Animation or Browser `Prepare`/`Applied`/`Presented` receipts**.
  - Slow or failed animation/rendering consumers never stall, timeout, or fault a physics run (there are no read-stall faults and no install barriers). Lagging renderers hold their last coherent frame, report presentation lag locally, and adopt the newest epoch cleanly on arrival—immediately displaying the first committed state sample for every committed-state binding.
  - Simulation → Animation reads are coalesced latest-only in bounded $O(1)$ space (never accumulating unbounded per-tick queues).
  - **Animation output order:** the Animation worker and the browser install each Commit on their own, so an output is ordered by the installation it names. World-owned output (a declared channel or a mechanical link) is ordered by projection, and UI output, which outlives worlds, by cadence revision. Output of an earlier installation is ignored. Output of a later one is not drawn, because its scene is not installed in the browser yet; the worker publishes every channel again at each pulse, so the first output after the Commit is drawn. A mechanical link that arrives while the browser clock is not qualified is not drawn either, because its time cannot be checked. None of these is a failure. An output whose identity no installation can have, or whose target the installed scene does not own, is refused.
  - **Animation consumer failure:** once the Animation worker has qualified, any failure in handling its output retires that consumer alone. This covers the worker's `onerror`, its failure envelope, a main-thread validation refusal of its output, and a throw from the managed output callback. The browser terminates the Animation worker, the managed client records one `WorkshopFaultDiagnostic` at `FaultSite.Presentation`, and the session keeps running; a later Animation control posts nothing. Declared animation stops (the client's pending animation lease is never released), while pose rendering continues; the consumer is not restarted. The Simulation worker keeps writing the latest-read slot and posting controls to the dead port. Memory stays bounded, because the slot holds one read and a closed port drops what is posted to it. An Animation failure before qualification still fails session creation.
- **Command Ordering `(generation, sequence, target, requiredRevision, dependencySequence, exactTick, payload)`:**
  - Command egress reserves its slot cleanly behind queued physical reads for the main thread's command-receipt ACK.
  - Duplicate pending/terminal command IDs preserve original outcomes; conflicting duplicates, gaps, stale generations, or exhaustion reject explicitly.
  - `ExactTick` requires $\text{committedTick} < T \le \text{committedTick} + 1200$ without rescheduling or blocking due controls.
  - `DependencySequence` waits on lower same-generation `Applied` command results (`DependencyFailed` on failure/cancellation).
  - **In-Run Control Tuning (One Mechanism):** All live parameter edits route through `ConfigureRunControl(owner, id, typedValue)` matching `RunControlRow` bounds (`RunControlLane`).

---

<a id="reliable-storage-and-leases"></a>
## 3. Demand-Grown Storage, Leases & Credits

- **Demand-Grown Capacity:** Transport pools, requests, command results, queries, occurrences (`32` default), pose slots, and animation batches start at category defaults and grow geometrically at `75%` watermarks from actual demand (never worst-case fixed limits; data and control pools never borrow across categories).
- **Session Records:** A list that goes on for as long as the page is open has a fixed store. The diagnostics journal keeps the first and the newest `128` records of each kind, and of each site for a fault, in the page and in each worker; the page keeps its command receipts by the same rule. The captures of the newest two Runs are kept whole, each as long as its Run. A reader gets the entries after its cursor that are still kept, and the count of those that are not. Nothing is recorded per tick, animation sample or display frame. The authored scene of a recorded Run is kept for as long as that Run's capture.
- **Command Lease & Credit Ledger:** Tracks `(edge, session, nonreused BufferId, sequence, bytes, category, phase)` for reliable commands and query transfers. Recipients return exact `Credit` allocations (zero padding, no reverse-edge credit) ahead of new sends; reliable result/event storage reserves **before** physical commit. Transport arrival never frees a semantic command lease before C# validates complete identity/payload admission.

---

<a id="lifecycle-and-atomicity"></a>
## 4. Host Lifecycle State Machine & Atomicity

Host modes: `Building`, `Running`, `Paused`, `Completed`, `Faulted` (Session: `Starting`, `Ready`, `Recovering`, `Renewing`, `Disposed`, `Unsupported`). Startup begins at generation `1`, revision `0`, tick `0`. The page's loading screen leaves only when the interface is built, and a failed start replaces it with the reason.

<a id="loading-screen"></a>
**A slow start is explained, never refused.** No startup step has a time limit: a start ends only in a working game or in a reported failure (a file that does not arrive, an unsupported browser, a worker that stops), whose reason shows at once. The loading screen says in plain words what is happening and changes with each real stage:

1. "Preparing your browser", which says so when the page reloads once and says so again after that reload, so that it does not look like a restart.
2. "Downloading the game: 6 of 26 MB", in the packed bytes that travel, or "Loading the game" when the browser already holds the files; then "Loading the game engine" and "Unpacking the parts". Only the files that travel are counted. A file that another tab is still downloading travels too. The amounts are left out when the site does not name a file's length.
3. "Loading the simulation (34 files so far)", or "Downloading the simulation (34 files so far)" once one of its files travels, without a total, because the runtime finds its files as it loads; then "Starting the workshop". When the workers and the page need more than three seconds to match their clocks, the screen says that this is what it waits for, that the device is busy, and that reloading does not help.

Progress is never invented. After 20 seconds one calm line adds that a slow connection or a busy device can take a few minutes and that the page can stay open; it stops nothing. Screen readers hear each new stage once, politely, and not the amounts. A hard reload loads the page without its isolation worker, so the page reloads itself once.

One case leaves the loading screen up without a reason, and it is accepted: a worker is caught in an endless loop while the game starts. No browser reports it.

**One start uses the files of one build, and each file travels once.** Each publish marks its page and puts the build's files in a folder of their own, named after the mark. The page names that folder as the base of its addresses. Beside the folder lie only the page, the page for unknown addresses and the isolation worker, whose addresses never change. The site keeps no earlier build.
- A file in a build's folder never changes, so the isolation worker takes it from the browser's own store when it is there, and otherwise from the site. Asking the site whether a file has changed would not do: its servers hold one file with different times, and send all of it again when another of them answers. A stored "not found" does not count.
- The isolation worker checks the files beside the folder with the site each time. It tells the page the packed size of each file and whether the browser's store has it. While a file travels to a tab, the tab holds a browser lock with the file's address, so that the other tabs know.
- A browser may keep the page for ten minutes, so it can name a folder that is gone. The page therefore carries its first script (`workshop-start.ts`) in itself. That script alone decides what follows a start that failed, also when a start script is missing.
- When a start fails, the page shows the reason and the Reload button, and says that it asks the site for its present page, past the browser's store. It waits as long as the site needs. If the mark has changed, the page starts again once and says "A new version of the game has been published: loading it". When the browser refuses the page its storage, the page could not know that it has started again: it then leaves the reload to the player and says so.
- A game whose files have all arrived starts, although a newer build may be on the site. A running game never reloads by itself. When it stops and the site has another build, the reason also says that a new version has been published and that the Reload button loads it.
- The site can still serve the earlier build for some minutes. The page asks the player to wait a minute and reload when a file does not arrive or does not fit, and the restarted game finds yet another mark or still misses it, or the page was published within the last half hour. When a file does not arrive and the site shows this page's own mark, the page may still be an old one from the site's caches. So the reason then names both things that help: wait a minute and reload, and if that does not help, check the connection. Any other reason shows as it is, because it tells the player what to do. The page never loops.
- A changed isolation worker waits until a starting page asks it to take over. That page then loads itself again, once in a start. While a second game window is open the worker goes on waiting, and the new window says that the others must be closed first.
- If the site still delivers the isolation worker of the previous version, the page refuses it and says so: wait a minute, then reload. Each start first asks the site for its present worker, so that reload does not meet the old one again.
- Each planned reload leaves a marker, so that a start spends each kind only once. A marker counts only when the page opens within three seconds of it, measured to the page's navigation start. An older one belongs to a start that has ended.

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

### Unilateral Epoch Installation & `M01`–`M28` Atomic Transactions
- **Epoch Transition Semantics:** Simulation increments projection epoch/world generation atomically (`Run` starts tick `0` at committed anchor; `Pause` drains the current tick cleanly; `Resume` excludes paused elapsed time; `Step` advances exactly one configured tick; `Completed` holds terminal endpoint; `Reset` restores pre-Run Machine Graph bits) and broadcasts the new epoch schedule without consumer barriers. Consumers switch epochs cleanly upon reading the committed epoch identifier.
- **Rollback Families (`M01`–`M28`):** Precommit validation/solver failure restores every enrolled family (`Authoring M01–M07`, `Simulation M08–M17`, `Transport M18–M21`, `Presentation M22–M28`) cleanly; a crash of the worker that owns the session (the Simulation worker) or an unrecoverable hardware failure transitions the session explicitly to `Faulted`/`Indeterminate`. A crashed Animation worker is retired alone ([§2](#wire-and-admission)).

---

<a id="clocks-histories-and-performance"></a>
## 5. Master Clock, `PhysicalTime` & Rational Scheduling

- **Single Master Clock (`clock-master.js`):** Initialized once from Simulation's monotonic native clock; runs continuously across `Building`/`Paused`/`Completed` without resetting on `Run`/`Reset`.
- **`PhysicalTime` & Whole-Substep Motion:** `u64` 480 Hz ordinal + `f32` phase in $[-2048, 2048)$. Fractional queries evaluate linear COM displacement and world quaternion increments from committed integrated velocities (`MotionPiece` records from `schemas/workshop_wire.fbs`), owning the exact interval endpoint without backward extrapolation.
- **Startup, Periodic Derivation & Late Renewal:** Simulation performs bounded exchanges (`<= 2 ms` each: it watches for the answer up to `1 ms`, then `Atomics.wait`). A start takes `64` of them. Of the `20` narrowest, at least `16` must agree on one offset. When fewer agree, because a clock was set in between, the start takes `64` new ones, without limit. A longer or missing answer is counted and tried again without limit. Every `100 ms` a derivation check compares the clocks again (`<= 0.1 ms` slews at `50 ppm`). `Browser` and `Animation` watch for up to `1 ms` and then wait asynchronously (`Atomics.waitAsync`, `ReplyWaitMilliseconds = 250`) across 8-probe mappings (`500 ms` expiry, `[w2-b3-2q-d, w1-b0+2q+d]` + `500 ppm`). Unpolled event-loop pauses enter `Renewing`, permitting late renewal within `8,000,000 ns` mapped width (`CCGPU_CLOCK_RENEWED_LATE`) or recalibrating on `StallPastMappedWidth` / `MappingLifetime` (`CCGPU_CLOCK_RECALIBRATED`, `CCGPU_CLOCK_REPLY_REJECTED`). The old mapping can vouch for itself up to `7.4 s` after its last answer.
- <a id="clock-width"></a>**Clock width is measured and carried, never required.** Waking a sleeping worker takes a desktop about 10 µs, a phone hundreds, now and then milliseconds. A clock comparison is no better than its round trip, so the width of the round trips is part of the result:
  - The derivation's uncertainty `d` is half of the range of offsets that the agreeing exchanges admit: about half a round trip plus `15.8 µs`, which is what the declared `100 µs` timestamp uncertainty `q` leaves after the browser clock's own error. Every reply carries `d`, and a slew keeps it. A re-derivation rests on one exchange and carries that exchange's `d`, at most `1.02 ms`.
  - A running check changes nothing while the reading lies within its round trip and `d`. A drift smaller than that is not seen; it is the same for all who ask the master.
- **The clock numbers depend on each other.** Change none of them alone:

  | Number | Value | Follows from |
  | :--- | :--- | :--- |
  | Poses the picture can reach back | `25 ms` | `7` poses at `240 Hz`, the fastest simulation |
  | Delay of the picture | `16.7 ms` | the two poses that enclose each frame |
  | Widest mapping | `8 ms` | the `8.3 ms` that are left. The picture is drawn at the early end of the mapped time, so it is late by at most the width and never shows a pose too early |
  | Longest round trip of a mapping | `7.15 ms - 2d` | `8 ms` less `4q`, `2q` of the sample and `0.25 ms` of drift until the next probe |
  | Longest exchange that is evidence | `2 ms` | how long Simulation may stand still for one check |
  | Lateness kept after dropped time | `33 ms` | must hold the picture's delay and the widest mapping: `16.7 + 8 = 24.7 ms` |

- **A changed mapping does not hold the picture.** Answers of different speed move the mapped time by up to the difference of their widths. The narrowest current answer is used, so the time moves forward in every frame at `60` and `120 Hz`. On a device that answers in milliseconds a motion can step by a few milliseconds when the mapping changes.
- **Display Frame Admission:** the world alone begins a display frame, at most once in each engine frame and before any other node draws. That one call (`TryPresent`) observes the browser clock and uses the time at once, so no worker message can come between them. Every other presentation read (hint, goal, declared channels, mechanical links) answers for the last admitted frame, never observes the clock, and may run between frames. Every installation starts each of its mechanical links at its committed endpoint, as it does each body. The world draws a mechanical link only as it draws the parts the link joins: it takes the links when an authored installation places its parts and with each pose sample it applies, and otherwise keeps the ones it drew. So while an edit waits for its answer, or a Commit waits for its first admitted frame, the links stay with the parts, and a link the new installation does not have disappears with the old parts. Later samples wait in pulse order until their time is shown, and each frame draws the newest one whose tick is not later than the physics time shown with it. Samples waiting behind the shown one are kept no longer than the poses' stale limit. Declared channels, the hint and the goal banner wait in the same way: the sample that is due stays shown until the frame reaches the time of the next one. A sample of these three that is stamped ahead of the page's clock is due on arrival, because the Animation worker's clock may run ahead of the page's; a mechanical link has a tick and waits for it. Display frames also begin while an edit waits for its answer: only the new world's read, poses and links are held, until its parts are installed. No frame is admitted between the browser's Prepare and its Commit. A frame's master time is the later of two bounds that master time has reached: the lower end of the page's clock mapping, and the page's own clock plus the best offset that anything received has proved (the master stamps what it sends before the page receives it, so each Commit, each committed read and each answered exchange proves one, and one that arrives late proves less and takes nothing back). The offset is kept until an answered exchange disproves it. So a page too slow for the clock's own exchanges draws on, later by the time a message needs. The Animation worker takes its pulses from the same rule (`IClockMapping.Reached`), so channels, cues and links go on without the clock's answers too. When the clock is corrected backwards, neither shows a moment again: the page keeps its last presentation pulse and the worker its last evaluated one until the corrected time has passed them. **A slow page shows, in each frame that it draws, where the machine is:** when it holds only ticks later than the frame's moment, it shows the first of them, and when the frame's moment lies between two reads that are more than a tick apart, because the worker sends a busy page only the newest read, it shows the later one. A pose needs no mapped capture to be drawn; without one its wall time is not reported.
- **The page works once for each drawn frame.** It looks at what the workers reported, and changes what it shows, in the drawn frame only. Nothing on the page uses Godot's physics step: Godot repeats that step up to eight times in a late frame, so work there makes a slow page slower still. What has not changed is not built again. The parts list builds its rows once for an inventory and then changes only their counts and whether they can be chosen.
- **Exact Rational Pulses (`nq/p`) & `WorkshopTickLoop`:** Pulse $n$ fires at due ordinal $\lfloor ep/(10^9 q)\rfloor$ without cumulative rounding drift. A Simulation turn ends after **4 whole ticks**, or after the tick with which it has taken `8 ms`, and yields via `MessageChannel` (never timer clamps). So `Pause`, `Reset` and an edit wait for one tick at most when ticks are slow. Hidden tabs auto-`Pause` (not built yet: `HIDDEN-TAB-PAUSE` in the deferred work). Active defaults: **120 Hz** Simulation (`4 × 480 Hz` substeps), **60 Hz** Animation, and **60 Hz** Presentation (`60/120/240 Hz` sim and `30/60/90/120 Hz` anim configurable in `Building` via `ConfigureCadence`). Level Run duration defaults to `30 s` and is declarable per level up to `300 s` (`ENGINE-RUN-LENGTH`).
- <a id="lost-time"></a>**A slow run is never stopped for being slow.** A run makes lateness good by working faster than real time. Before each tick the loop judges the lateness; when it is over `100 ms`, the run gives time up until `33 ms` (four ticks at 120 Hz) are left. It skips no tick and enlarges no step, so the outcome does not depend on the device, and the run length counts simulated time.
  - **Lost time** is the total that the installed run has given up: whole nanoseconds, never less than before, zero at every installation (`Run`, `Pause`, `Resume`, `Step`, `Reset`, `Completed`, an edit). Simulation alone decides it, and every response carries it (`lost_time` in `schemas/workshop_wire.fbs`).
  - **One rule for the shown moment** (`WorkshopProjection.ShownTime`): master time, less the lost time, from the installation's anchor, and never later than the newest committed tick. The browser uses it for bodies, ropes and the run clock, which come from one read, and the Animation worker for declared channels. A shown moment never goes back: when a new total makes less time due than was already shown, that moment stays.
  - **Known limit:** the Animation worker samples at its own pulse. In a steady run, fast or slow, a mechanical link is within one pulse of the bodies, never ahead of them, and a declared channel is at most one pulse ahead or behind. It is no further ahead when the worker's clock is: the worker shows no moment later than its newest committed tick, and the page draws that tick one pulse late. While the page's own clock is being corrected, a declared channel can be a few ticks further ahead for a few frames (`6` at most in the review's probes). While a run makes good a pause, both can be further behind; they are back within three pulses once the simulation has caught up.
  - After three seconds in a row below `80 %` of full speed the page says that the run is slow, and after three at `90 %` or more it stops saying so ([Visual & UX Design](visual-and-ux-design.md#4-typography--surface-hierarchy)). Only a run that is Running and drawn counts: another phase, a new run and five seconds without a frame start afresh. A device that draws less than one frame a second is shown the line too.
- <a id="silence"></a>**Time alone never ends a session.** The owner's rule (24 December 2026): "We shouldn't stop the game due to slowness". It covers runs, sessions, the start, edits and saving.
  - Simulation counts a sign of work (the heartbeat in the clock ring) before every tick and at every check of the clock. When the count has stood still for `10 s` while the page itself was running, the page shows "This machine is taking very long to answer." with one button, "Reload the page". The player decides. The words go by themselves with the next sign, and nothing is ended. The seconds in which the page itself slept or was hidden do not count.
  - Every worker estimates the master clock, and its estimate can be early, late or missing. So no stamp of another worker is refused for being early or late, and no such comparison ends a session or retires a worker. The answer waits, is due at once, or is passed over and asked for again. Order is checked by tick, revision, publication and sequence, and by stamps of one and the same clock.
  - A worker that is really dead ends the session at once: its `onerror`, its failure envelope, or a refused message.
  - A refused allocation is reported as `Capacity`. That is not slowness, but it must not happen with ordinary machines either.

---

<a id="history-capacity-and-unchanged-ceilings"></a>
## 6. Derived Multi-Buffered Pose Ring & Display Sampling (`ENGINE-WIRE-ABI`, `ENGINE-WASM-THREADS`)

- **Derived Ring Depth (Never Fixed at 3):** Presentation renders `DelayNanoseconds = 16,666,667 ns` (`16.67 ms`) behind newest commit and needs two bracketing snapshots while Simulation writes the next slot:
  $$\text{RingDepth} \ge \left\lceil\text{Delay}_{\max}\cdot F_{\text{sim}}\right\rceil + 2\text{ bracket slots} + 1\text{ write slot}$$
  giving at least `4` slots at `60 Hz`, `5` at `120 Hz`, and `7` at `240 Hz`, preventing skipped brackets under up to 4-tick catch-up turns without `AwaitingHistory` stalls.
- **Schema-Defined Zero-Copy Seqlock Protocol:** Both slot headers (`sequence`, `timestamp`, `epoch`, `tick`, `bodyCount`) and body records (`pose`, `linearVelocity`, `angularVelocity`, motion/bracket flags, `bodyId`) are FlatBuffers `struct`s in shared WASM linear memory written directly in place from SoA columns:
  1. **Writer (Simulation):** Whole-word `Atomics.store` odd sequence $2k + 1$ → copy contiguous `f32` SoA slices into slot → `Atomics.store` even sequence $2k + 2$.
  2. **Reader (Renderer & Animation):** Whole-word atomic sequence verify before and after reading into scratch/instance buffers (eliminating plain-access torn-read hazards). Samples bracketing committed slots at coherent display time (linear position + shortest-arc Slerp) with **zero allocations per frame**; missing brackets hold the prior coherent frame without extrapolation or decoding full `WorkshopResponse` payloads.

---

## 7. Schema-Generated Clock & Schedule Boundaries (`schemas/workshop_wire.fbs`)

All cadence settings, session clock rings (`Browser`, `Animation`, `Simulation` slots + derivation exchanges/corrections + diagnostic records), schedule control headers/payloads (`Prepare`, `Commit`, `Abort` — with no physics-blocking `Prepared`/`Applied`/`Presented` wait), motion pieces, trace captures, and batched animation pulse tables are declared once as fixed-size FlatBuffers `struct`s/`table`s in `schemas/workshop_wire.fbs` with zero version headers and strict validation on every field and padding rule.
