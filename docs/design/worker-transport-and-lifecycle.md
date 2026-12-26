# Worker Execution, Wire Protocol, Ticks & Lifecycle

This document unifies **execution ownership, single-schema version-free FlatBuffers boundaries (`ENGINE-WIRE-ABI`), WASM Threads zero-copy shared memory (`ENGINE-WASM-THREADS`), unilateral one-way install/commit (`ENGINE-ONE-WAY-INSTALL`), demand-grown leases/credits, host lifecycle & `M01`–`M28` atomicity, `WorkshopTickLoop` bounded scheduling, and the one master tick (`PhysicalTime`)**.

> **Progressive Disclosure Guide:**
> - **Level 1 (§1):** Parallel execution ownership (`Browser`, `Simulation` WASM Threads, `Animation`, `Audio`).
> - **Level 2 (§2–§3):** Single schema (`schemas/workshop_wire.fbs`) + C#-to-TS enum generation, unilateral one-way physics commits, & demand-grown lease/credit storage.
> - **Level 3 (§4):** Host lifecycle state machine (`Building`/`Running`/`Paused`/`Completed`/`Faulted`) and `M01`–`M28` atomic rollback.
> - **Level 4 (§5–§7):** The master tick, the page's playhead, the tick ring & schema schedule records.

Linked authorities: [Architecture & Isolation](architecture-and-isolation.md), [Physics Core](physics-core-and-soa.md), [Animation Engine](animation-and-rendering.md).

---

<a id="ownership-and-assemblies"></a>
## 1. Parallel Context Ownership & Single-Writer Rules

- **Main Thread (`CuriousContraptions` / `CuriousContraptions.web`):** Construction edits, bundle loading (`PartRegistry`), compilation, `WorkshopCommandRouter`, `WorkshopSaveCodec`, display interpolation from the tick ring, and universal WebGL 2 / WebGPU GPU-instanced submission.
- **Simulation Worker (`CuriousContraptions.Simulation`, WASM Threads + `wasm-simd128`):** Built with Full-AOT (`LLVMOnly`) + `WasmEnableThreads` over shared linear memory (`crossOriginIsolated` required; unisolated contexts refuse atomically). Owns commands, discrete controllers, columnar SoA physics, `WorkshopRead`, and in-place SPMC `EventRing` and tick-ring publication.
- **Animation Worker (`CuriousContraptions.Animation.Worker`, 60 Hz):** Reads every tick of the tick ring in its order and the `EventRing` occurrences, evaluates `AnimationBatch` tracks, and publishes one batched shared output table per pulse to presentation.

Zero Godot instances or managed heap references cross worker boundaries; every mutable field/buffer has **strictly one writer**.

---

<a id="wire-and-admission"></a>
## 2. Single-Schema Wire Protocol & One-Way Flow (`ENGINE-WIRE-ABI`)

- **Scalar & Text Rules:** Little-endian integers (`U8`/`U16`/`U32`/`U64`, `I64`), `0`/`1` booleans, explicit enums, finite `f32` payloads (`BigInt`/`DataView` in JS). Diagnostic `U64` is 16 lowercase hex digits; sessions are 32 hex digits; `I64` decimals omit `+`/leading zeroes/`-0`; UTF-8 strings are NUL-free $\le 4096\text{ B}$.
- **Single Zero-Version Schema (`schemas/workshop_wire.fbs`):** Size-prefixed FlatBuffers envelopes (`CWCM` Command, `CWRM` Response, `CCWO` ObservationBatch, `CCWS` SavedConstruction `(authoring)`) **and** all fixed shared-memory/boundary `struct`s (tick-ring headers, event record, schedule control, animation control/batched output table, motion piece, trace record, canonical body, physics read body, mechanical link, cadence settings) declare **once** in `schemas/workshop_wire.fbs` and generate C# + TypeScript accessors via build-time pinned `flatc` (`25.2.10`). The headers of the tick ring join the schema with `ENGINE-WIRE-ABI` (owner's decision); until then `tick-ring.ts`, which writes and reads them, is their one declaration.
- **Closed Enums — Single Owner:** Closed enums crossing the wire declare once in `schemas/workshop_wire.fbs` (consumed directly by C# and TS). Non-wire closed enums declare once in C# and generate their TypeScript mirrors via the single build-time C#-to-TS generator (`ENGINE-CAPABILITY-INSTANCES`). Unknown-field refusal derives directly from generated table accessors across every table; **zero hand-coded byte offsets or vtable literals exist anywhere in C# or TypeScript**.
- **Unilateral One-Way Commit (`ENGINE-ONE-WAY-INSTALL`):**
  - Simulation publishes installation transitions (`Run`, `Reset`, `Step`, `Completed`, `Configure`) with monotonically advancing epochs and **commits immediately without waiting on Animation or Browser `Prepare`/`Applied`/`Presented` receipts**.
  - Slow or failed animation/rendering consumers never stall, timeout, or fault a physics run (there are no read-stall faults and no install barriers). Lagging renderers hold their last coherent frame, report presentation lag locally, and adopt the newest epoch cleanly on arrival—immediately displaying the first committed state sample for every committed-state binding.
  - Simulation → Animation ticks go through the one tick ring ([§6](#6-the-tick-ring-engine-one-tick)) in bounded space (never an unbounded per-tick queue).
  - **Animation output order:** the Animation worker and the browser install each Commit on their own, so its output names its world. At each animation pulse the worker sends all declared channels of the world in one batch, stamped with the world's epoch and the pulse's moment in 480 Hz steps. The page keeps the batches that its drawn moment has not passed and draws the newest one that is not later than that moment. A batch of an earlier world is dropped. A batch of a later world waits until the page has installed that world. Neither is a failure. The hint and the goal banner outlive worlds: they come in a batch of their own that names no world, only when they changed, and the page shows the newest. Belts are no Animation output; the page draws them from the frame's own bodies. A channel whose target the installed scene does not own is refused.
  - **Animation consumer failure:** once the Animation worker is ready, any failure in handling its output retires that consumer alone. This covers the worker's `onerror`, its failure envelope, a main-thread validation refusal of its output, and a throw from the managed output callback. The browser terminates the Animation worker, the managed client records one `WorkshopFaultDiagnostic` at `FaultSite.Presentation`, and the session keeps running; a later Animation control posts nothing. Declared animation stops (the client's pending animation lease is never released), while pose rendering continues; the consumer is not restarted. The Simulation worker keeps posting controls to the dead port. Memory stays bounded, because a closed port drops what is posted to it. An Animation failure before it is ready still fails session creation.
- **Command Ordering `(generation, sequence, target, requiredRevision, dependencySequence, exactTick, payload)`:**
  - A command's answer reserves its place among the messages to the page when its command has been applied, before it is posted. Ticks are never queued: each one names the last message sent before it, which orders the two ([§6](#6-the-tick-ring-engine-one-tick)).
  - Duplicate pending/terminal command IDs preserve original outcomes; conflicting duplicates, gaps, stale generations, or exhaustion reject explicitly.
  - `ExactTick` requires $\text{committedTick} < T \le \text{committedTick} + 1200$ without rescheduling or blocking due controls.
  - `DependencySequence` waits on lower same-generation `Applied` command results (`DependencyFailed` on failure/cancellation).
  - **In-Run Control Tuning (One Mechanism):** All live parameter edits route through `ConfigureRunControl(owner, id, typedValue)` matching `RunControlRow` bounds (`RunControlLane`).

---

<a id="reliable-storage-and-leases"></a>
## 3. Demand-Grown Storage, Leases & Credits

- **Demand-Grown Capacity:** Transport pools, requests, command results, queries, occurrences (`32` default), tick slots, and animation batches start at category defaults and grow geometrically at `75%` watermarks from actual demand (never worst-case fixed limits; data and control pools never borrow across categories).
- **Session Records:** A list that goes on for as long as the page is open has a fixed store. The diagnostics journal keeps the first and the newest `128` records of each kind, and of each site for a fault, in the page and in each worker; the page keeps its command receipts by the same rule. The captures of the newest two Runs are kept whole, each as long as its Run. A reader gets the entries after its cursor that are still kept, and the count of those that are not. Nothing is recorded per tick, animation sample or display frame. The authored scene of a recorded Run is kept for as long as that Run's capture.
- **Command Lease & Credit Ledger:** Tracks `(edge, session, nonreused BufferId, sequence, bytes, category, phase)` for reliable commands and query transfers. Recipients return exact `Credit` allocations (zero padding, no reverse-edge credit) ahead of new sends; reliable result/event storage reserves **before** physical commit. Transport arrival never frees a semantic command lease before C# validates complete identity/payload admission.

---

<a id="lifecycle-and-atomicity"></a>
## 4. Host Lifecycle State Machine & Atomicity

Host modes: `Building`, `Running`, `Paused`, `Completed`, `Faulted` (Session: `Starting`, `Ready`, `Recovering`, `Renewing`, `Disposed`, `Unsupported`). Startup begins at generation `1`, revision `0`, tick `0`. The page's loading screen leaves only when the interface is built, and a failed start replaces it with the reason.

<a id="loading-screen"></a>
**A slow start is explained, never refused.** No startup step has a time limit: a start ends only in a working game or in a reported failure (a file that does not arrive, an unsupported browser, a worker that stops), whose reason shows at once. The loading screen says in plain words what is happening and changes with each real stage:

1. "Preparing your browser", which says so when the page reloads once and says so again after that reload, so that it does not look like a restart.
2. "Downloading the game: 6 of 26 MB", in the packed bytes that travel, or "Loading the game" when the browser already holds the files; then "Loading the game engine" and "Unpacking the parts". Only the files that travel to this page are counted. The amounts are left out when the site does not name a file's length. A second tab at a first visit waits until the first one has downloaded a file, and the browser does not tell it so. It therefore says "Loading the game", and when a large file has not answered for five seconds it adds: "If the game is also opening in another tab, this one waits for that download."
3. "Getting the simulation ready (34 files so far)", whether its files travel or not, and without a total, because the runtime finds its files as it loads; then "Starting the workshop".

Progress is never invented. After 20 seconds one calm line adds that a slow connection or a busy device can take a few minutes and that the page can stay open; it stops nothing. Screen readers hear each new stage once, politely, and not the amounts. A hard reload loads the page without its isolation worker, so the page reloads itself once.

One case leaves the loading screen up without a reason, and it is accepted: a worker is caught in an endless loop while the game starts. No browser reports it.

**One start uses the files of one build, and each file travels once.** Each publish marks its page and puts the build's files in a folder of their own, named after the mark. The page names that folder as the base of its addresses. Beside the folder lie only the page, the page for unknown addresses and the isolation worker, whose addresses never change. The site keeps no earlier build.
- A file in a build's folder never changes, so the isolation worker takes it from the browser's own store when it is there, and otherwise from the site. Asking the site whether a file has changed would not do: its servers hold one file with different times, and send all of it again when another of them answers. A stored "not found" does not count.
- The isolation worker checks the files beside the folder with the site each time. It tells a page the packed size of each file that the page asks for and whether the browser's store has it. It does not know which page a worker belongs to, so nobody hears of the files of the simulation; each page counts those of its own workers, which report them.
- A browser may keep the page for ten minutes, so it can name a folder that is gone. The page therefore carries its first script (`workshop-start.ts`) in itself. That script alone decides what follows a start that failed, also when a start script is missing.
- When a start fails, the page shows the reason and the Reload button, and says that it asks the site for its present page, past the browser's store. It waits as long as the site needs. If the mark has changed, the page starts again once and says "A new version of the game has been published: loading it". When the browser refuses the page its storage, the page could not know that it has started again: it then leaves the reload to the player and says so.
- A game whose files have all arrived starts, although a newer build may be on the site. A running game never reloads by itself. When it stops and the site has another build, the reason also says that a new version has been published and that the Reload button loads it.
- The site can still serve the earlier build for some minutes. The page asks the player to wait a minute and reload when a file does not arrive or does not fit, and the restarted game finds yet another mark or still misses it, or the page was published within the last half hour. When a file does not arrive and the site shows this page's own mark, the page may still be an old one from the site's caches. So the reason then names both things that help: wait a minute and reload, and if that does not help, check the connection. What counts is the kind of the failure, set where the file is loaded, and not the words, which differ between browsers. When the browser refuses the memory for the game or for a worker's runtime, the page says that the device does not have enough free memory, and to close other tabs or programs and reload. Any other reason shows as it is, because it tells the player what to do. The page never loops.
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
## 5. One Master Tick, `PhysicalTime` & the Page's Playhead

- **Only Simulation decides when a tick happens.** It paces itself by its own monotonic clock, which no other context reads. The tick number and the run epoch are the only time that crosses a worker. No record between workers holds a wall-clock value, and no context matches its clock to another's.
- **`PhysicalTime` & Whole-Substep Motion:** `u64` 480 Hz ordinal + `f32` phase in $[-2048, 2048)$. Fractional queries evaluate linear COM displacement and world quaternion increments from committed integrated velocities (`MotionPiece` records from `schemas/workshop_wire.fbs`), owning the exact interval endpoint without backward extrapolation.
- <a id="playhead"></a>**The page paces itself.** It keeps one playhead, counted in ticks, a small distance behind the newest tick, and moves it once in each engine frame by the frame's own duration:
  - **Speed:** the speed at which ticks have arrived over about the last half second, from 0 to 1 times real time, corrected by up to 10 % towards the distance aimed at. So a machine that runs at half speed is shown evenly at half speed. In a new Run it is counted from the first tick that arrived, never assumed. One stall is not counted as the machine's speed.
  - **Distance aimed at:** the ticks that the longest recent wait for a newer tick would have brought, plus half a tick; at least 1 tick, at most `100 ms` of ticks. Even arrival gives a short distance, uneven arrival a longer one. A longer wait counts at once and is forgotten with a time constant of `2 s`. It counts for no more than the greatest distance needs, so a page that was hidden for a minute soon has its short distance again.
  - **Limits:** never past the newest tick, where it waits without extrapolating; never backwards within one world. More than `200 ms` of ticks behind, or behind a record that is overwritten, it jumps once.
  - A new Run and a Resume stand until the distance is filled. After Pause, Step, Completed or a fault the playhead goes on to the last committed tick at the machine's speed, or as much faster as it must to be there within `0.3 s`, and stands there; only then does the picture show the end or the fault. The answer to a press shows at once. Reset, a new Run and an edit show their installed state at once.
- **Everything of a frame comes from one place of the playhead:** bodies, belts, ropes, lamps, gauges and the run clock. Moving things lie between the two records around the playhead; a state that has no between is that of the earlier record. A cut rope is whole until the playhead reaches the tick of the cut, and "SOLVED!" appears when the shown state holds the goal.
- **Display frame:** the world alone begins it, at most once in each engine frame and before any other node draws. Every other presentation read answers for that frame. The world draws a belt only as it draws the parts that the belt joins, so while an edit waits for its answer, belts stay with the old parts. No frame is admitted between the page's Prepare and its Commit. An answer may wait for its handling while frames are drawn: the page has one admitted place in the run, which an answer moves when it arrives and a newer tick when it is drawn, and a drawn read is checked against that place. Whether an answer is out of date is decided when it is handled, by the page's cursor.
- **The page works once for each drawn frame.** It looks at what the workers reported, and changes what it shows, in the drawn frame only. Nothing on the page uses Godot's physics step: Godot repeats that step up to eight times in a late frame, so work there makes a slow page slower still. What has not changed is not built again. The parts list builds its rows once for an inventory and then changes only their counts and whether they can be chosen.
- **Animation worker:** its own timer only wakes it. For each pulse it evaluates all world channels at the pulse's moment and sends one batch, stamped with the world's epoch and that moment as `PhysicalTime`; nothing is sent back for it. The page drops a batch of an earlier world; one of a later world waits until the page has installed that world. The worker reads every tick in its order, and when several arrive together it evaluates each pulse of them. More than a tenth of a second behind, it goes on from a tenth of a second behind the newest tick. Before it takes a message of the schedule it reads the ticks that are there, so a Pause or the end of a Run hides none of the last ones. The page keeps batches until the playhead has passed them and draws the newest one that is not later than the playhead, so a result is at most one pulse older than the bodies. Belts are drawn by the page from the frame's own bodies. The hint and the goal banner belong to no world: they run on the worker's own elapsed time, and the page shows the newest result.
- **Tick pacing (`WorkshopTickLoop`):** tick $n$ is due at the installation's anchor plus $n$ tick lengths, without cumulative rounding. A Simulation turn ends after **4 whole ticks**, or after the tick with which it has taken `8 ms`, and yields via `MessageChannel` (never timer clamps). So `Pause`, `Reset` and an edit wait for one tick at most when ticks are slow. Hidden tabs auto-`Pause` (not built yet: `HIDDEN-TAB-PAUSE` in the deferred work). Active defaults: **120 Hz** Simulation (`4 × 480 Hz` substeps), **60 Hz** Animation, and **60 Hz** Presentation (`60/120/240 Hz` sim and `30/60/90/120 Hz` anim configurable in `Building` via `ConfigureCadence`). Level Run duration defaults to `30 s` and is declarable per level up to `300 s` (`ENGINE-RUN-LENGTH`).
- <a id="lost-time"></a>**A slow run is never stopped for being slow.** A run makes lateness good by working faster than real time. Before each tick the loop judges the lateness; when it is over `100 ms`, the run gives time up until `33 ms` (four ticks at 120 Hz) are left. It skips no tick and enlarges no step, so the outcome does not depend on the device, and the run length counts simulated time. Lost time stays inside Simulation: the page follows the ticks that arrive.
  - After three seconds in a row below `80 %` of full speed the page says that the run is slow, and after three at `90 %` or more it stops saying so ([Visual & UX Design](visual-and-ux-design.md#4-typography--surface-hierarchy)). Only a run that is Running and drawn counts: another phase, a new run and five seconds without a frame start afresh. A device that draws less than one frame a second is shown the line too.
- <a id="silence"></a>**Time alone never ends a session.** The owner's rule (24 December 2026): "We shouldn't stop the game due to slowness". It covers runs, sessions, the start, edits and saving.
  - Simulation counts a sign of work (in the tick ring's header) before every tick, and once a second by a small timer that does nothing else, so a bench that stands in Building or Paused counts too. When the count has stood still for `10 s` while the page itself was running, the page shows "This machine is taking very long to answer." with one button, "Reload the page". The player decides. The words go by themselves with the next sign, and nothing is ended. The seconds in which the page itself slept or was hidden do not count.
  - A worker that is really dead ends the session at once: its `onerror`, its failure envelope, or a refused message.
  - A refused allocation is reported as `Capacity`. That is not slowness, but it must not happen with ordinary machines either.

---

<a id="history-capacity-and-unchanged-ceilings"></a>
## 6. The Tick Ring (`ENGINE-ONE-TICK`)

- **One record per tick, whole.** Simulation writes each committed read once, as `schemas/workshop_wire.fbs` encodes it, into slot *record number mod depth*. The slot header holds the sequence, record number, world epoch, tick, last message and byte length. The ring holds committed ticks only; an attempt that failed is a message. A reader takes only records of the installed world and skips every other one, which is never a fault. The ring's header holds the slot count, slot capacity, the count of records written and Simulation's sign of work.
- **Depth:** the playhead's furthest distance, 2 records around it, 4 ticks of one turn and 1 record being written:
  $$\text{RingDepth} = \left\lceil 0.2\,\text{s}\cdot F_{\text{sim}}\right\rceil + 7$$
  that is `19` at `60 Hz`, `31` at `120 Hz` and `55` at `240 Hz`. The writer never waits for a reader.
- **Sequence lock:** every access is one atomic 32-bit load or store. The writer makes the sequence odd, writes, and makes it even. A reader keeps a copy only when the sequence was even and unchanged and the record number is the one it asked for. A torn or overwritten record is never drawn.
- **Growth:** an installation reserves the room for its machine, and is refused as `Capacity` when there is none. A read that outgrows its slot during a Run allocates a ring with twice the slot capacity. The newest records are copied before the ring is posted to its readers.
- **Readers copy only what they draw.** Of the newest record the page reads the header. A frame decodes the later of the two records around the playhead, whose motion covers the tick, and of the earlier one only the states without a between. The motion holds only the pieces that the tick used, found by the body's place in the list. So a slow page does less work than a fast one, and the cost of a frame grows with the number of bodies, not with its square.
- **Order against messages:** command answers, installations, the end of a Run and faults stay messages, numbered when Simulation hands them over, not when they are posted. A record names the last message handed over before it; the number serves this order only. The page does not use a record while that message is on its way. A message does not wait for the picture either: it names its own tick, the page checks it at once, and the playhead comes to that tick in its own time.
- **A lost record is normal.** A page that slept finds records overwritten. Each message carries the tick and authority revision at which it was made; it takes the place of the lost tick, and the page checks only against those and the installation, never against a record that can be overwritten. A Reset does not say how far the Run went that it ends, so its revision may lie as many ticks further as that Run could still have made.
- **One copy remains** from the solver's private memory into the ring until `ENGINE-WASM-THREADS` puts the ring into the solver's own shared memory.

---

## 7. Schema-Generated Schedule Boundaries (`schemas/workshop_wire.fbs`)

All cadence settings, schedule control headers/payloads (`Prepare`, `Commit`, `Abort` — with no physics-blocking `Prepared`/`Applied`/`Presented` wait), motion pieces, trace captures, tick-ring headers and batched animation pulse tables are declared once as fixed-size FlatBuffers `struct`s/`table`s in `schemas/workshop_wire.fbs` with zero version headers and strict validation on every field and padding rule. The tick-ring headers follow with `ENGINE-WIRE-ABI` ([§2](#wire-and-admission)).
