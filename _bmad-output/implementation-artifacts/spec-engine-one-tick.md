---
title: 'One master tick, a ring of whole ticks, and a page that paces itself (ENGINE-ONE-TICK)'
type: 'feature'
created: '2026-12-25'
status: 'draft'
baseline_revision: '64d5c7ad'
review_loop_iteration: 0
context:
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/docs/design/worker-transport-and-lifecycle.md'
  - '{project-root}/docs/design/architecture-and-isolation.md'
  - '{project-root}/docs/design/animation-and-rendering.md'
warnings: ['Whether the Animation worker goes is an owner decision: AGENTS.md names it. See "Where this differs from the entry".']
deferred: []
---

<intent-contract>

## Intent

**Problem:** The page, the Animation worker and Simulation each keep a clock and match them by exchanging probes. A slow device cannot match them well, so it starts late or shows motion in steps, and belts and lamps are drawn for another moment than the bodies. Committed ticks also reach the page as posted messages, one in flight at a time, so a busy page loses most ticks.

**Approach:** Only Simulation decides when a tick happens. Every tick is written once, whole, to a ring of N slots. The page keeps a playhead, counted in ticks, a small distance behind the newest one and draws everything of a frame from there. The tick number and the run epoch are the only time that crosses a worker. The clock exchange is deleted.

**What the player gets:** even motion on slow devices and with large machines; bodies, belts, ropes, lamps, gauges and the run clock always from the same moment; a start that does not wait for clocks.

**Always:** the engine names no part. One path: no fallback, no old format. Slowness ends nothing. Reset restores the machine exactly, as today.

**Never:** a wall-clock stamp in a record between workers; a tick skipped or a step enlarged; a solver change in this slice.

</intent-contract>

## What was found (searched at 64d5c7ad, nothing measured yet)

| Claim of the entry | Finding |
| --- | --- |
| Only the page, the Animation worker and Simulation's schedule use the clocks | True for the running game. Observation records, tools and tests use them too. The clock ring also carries the sign of work behind "This machine is taking very long to answer"; it moves to the tick ring's header. |
| Commands already use ticks | They use no clock, but they name no tick either: a command is applied at the next tick boundary. `exactTick` exists only in a test fixture. Nothing has to change. |
| No sound yet | True. |
| Bodies are drawn from the pose ring | False. Simulation fills the shared pose ring on every tick and no production code reads it. Bodies come from posted reads. The pose ring is pure cost and is deleted. |
| Slots can be written straight from the solver's columns | Not today. `WasmEnableThreads` is off everywhere, so the solver's memory is private to its worker. One copy into the ring remains. ENGINE-WASM-THREADS removes it. |

## Where this differs from the entry

1. **The playhead's speed follows the simulation's, not only "a few per cent".** A machine that runs at 55 % of real time brings 66 ticks a second. A playhead that moves at 97 % or more would reach the newest tick and stop, again and again. So its speed is the measured speed of the arriving ticks, and the few per cent only correct the distance.
2. **The slot holds the committed read as the schema already encodes it,** not a new pose layout. It already holds everything that a frame needs. A second layout would be a second description of the same tick.
3. **Messages and ticks need an order.** Commands' answers and installations stay messages; ticks go through memory and can overtake them. Each slot therefore names the last message that Simulation sent before it (see "Order").
4. **Removing the Animation worker is not mine to decide.** `AGENTS.md` and the requirements name it as one of three graphs. This slice makes it work without a clock and measures what the page would pay without it. The owner then decides, with the numbers. The other stages do not depend on the answer.
5. **Hidden pages keep their own slice** (HIDDEN-TAB-PAUSE).

## Design

### The tick ring

- One shared buffer, one writer (Simulation), any number of readers. Header: slot count, slot capacity, the count of ticks written, the sign of work.
- Tick record *n* goes to slot *n mod depth*. Slot header: sequence, record number, world epoch, projection, tick, last message, byte length. Then the encoded read.
- Every access is one atomic 32-bit load or store. The writer makes the sequence odd, writes, makes it even. A reader keeps a copy only if the sequence was even and did not change, and the record number is the one it asked for. Other accesses are not ordered on ARM processors.
- A read that outgrows its slot allocates a new ring with twice the slot capacity. It is posted to the readers. The newest records are copied into it first, so that growth never loses the pair being drawn.
- The writer never waits for a reader.
- The reader copies only the records it draws: the two around the playhead, one of which it usually already has. A page that draws 10 frames a second decodes at most 20 ticks a second, not 120.

**Depth.** The playhead may be up to 200 ms behind the newest tick before it jumps (see below). Added to that: 2 records around the playhead, 4 ticks that one turn may write while a frame reads, and 1 being written.

depth = ceil(0.2 s × tick rate) + 7

| Tick rate | Depth |
| --- | --- |
| 60 Hz | 19 |
| 120 Hz | 31 |
| 240 Hz | 55 |

Memory is depth × slot capacity. Bytes per tick are measured first, for 34 and about 150 parts. If a ring for 150 parts at 120 Hz needs more than 8 MB, the read's parts that do not change within a Run leave the slot before the ring is accepted.

### The playhead

All in ticks; the page's own frame time is the only time in it. In each engine frame, once:

1. **Newest.** Read the newest adoptable record.
2. **Speed.** `r` = ticks that arrived ÷ ticks that real time would have brought, over about the last half second, from 0 to 1. A new Run starts with 1.
3. **Wait.** `g` = the longest recent time between two frames that saw a newer tick; it shrinks slowly while arrivals are even.
4. **Distance aimed at.** `d` = `r × g × rate`, plus half a tick; at least 1 tick and at most 100 ms of ticks. An even 120 Hz worker and a 60 Hz screen give 2.5 ticks, about 21 ms. A machine at 10 % speed gives 1.5 ticks.
5. **Move.** The playhead advances by `frame time × rate × r`, up to 10 % faster or slower, in proportion to how far it is from `d`.
6. **Limits.** Never past the newest tick: there it waits and nothing is extrapolated. Never backwards within one world. More than 200 ms of ticks behind, or its record is overwritten: one jump to `d` behind the newest.

The frame shows the playhead's exact place between its two records: bodies by the motion that the later record carries, belts from the same bodies, declared channels, ropes, gauges, lamps and the run clock for that same moment. A state that has no between (a lamp, a cut rope) is that of the earlier record.

### What happens when

| Event | Rule |
| --- | --- |
| New Run | The playhead stands on tick 0 until `d` ticks are there, at most 100 ms of ticks. Then it moves. No clock is waited for. |
| Burst after a stall | The playhead waits on the last tick, then goes on at normal speed. The new lateness raises `g`, so the next stall of that length is not seen. |
| Lost ticks | None is lost in memory. If the page slept past the ring, it jumps once. |
| Pause, Completed, end of a Run | No more ticks come. The playhead goes on at its last speed to the final tick and stands there. The run clock ends on the committed time exactly. |
| Step | One tick is written; the playhead moves over it and stands. |
| Resume | From the standing tick, like a new Run. |
| Reset, new Run, edit | A new epoch. The page shows its installed state at once. Records of the old epoch are not drawn any more. |
| Cut | The rope is whole until the playhead reaches the tick of the cut. |
| Speed changed by the player's settings | It is an installation; the ring gets the depth of the new rate. |
| Hidden page | It draws nothing. On return it jumps once. |
| Simulation worker lost | The session ends with its reason, as today. The last frame stays. |
| Animation worker lost | It alone is retired, as today. |
| Simulation silent for 10 s | The page says so and offers to reload, as today; the sign of work is read from the ring's header. |

### Order

Each message from Simulation to the page has a number. A slot carries the number of the last message sent before it. The page does not adopt a record while that message is still on its way, and before it handles a message it adopts the newest record written before it. So an answer never refers to a tick the page has not admitted, and a tick never belongs to an installation that the page does not know.

### The Animation worker without a clock

It reads the same ring. Its own timer only wakes it. It evaluates world channels at the newest record's moment and stamps each result with that moment in 480 Hz steps. The page keeps results until the playhead reaches them, then draws the newest one that is not later than the playhead. The hint and the goal banner belong to no world: they run on the worker's own elapsed time, and the page shows the newest result.

A world result can so be at most one pulse older than the bodies. Belts and every value that is in the read itself are exact, because the page takes them from the frame's own record.

## Stages

Each stage builds and passes its tests, and is one commit. Tests come first.

| Stage | Built | Deleted in the same commit |
| --- | --- | --- |
| 1 | This spec and the design text | The design text of the clock exchange |
| 2 | Tick ring; page and Animation worker read it; message order; sign of work in its header | Posted reads and their receipts and ledger; the shared pose ring and its encoder; the latest-read slot |
| 3 | Playhead; everything of a frame from one place; Animation results stamped with the world's moment | The page's clock mapping and use of master time; the seven-pose history; lost time on the wire |
| 4 | Simulation paces itself with its local clock alone | Clock master context, clock ring, peers, probes, replies, derivation, mapping, their schema records, enums and diagnostic records, the "match their clocks" line and its message, their tests |
| 5 | Unchanged bodies marked, no allocation per frame in the ring and the playhead; measurements after; the Animation worker removed if the owner says so | What the marks make superfluous; possibly the Animation worker with its .NET runtime |

A stage that leaves something half used says so in its commit. After stage 4 a search for the deleted names must find nothing outside history and archives.

## Acceptance

| # | The player sees | Proof |
| --- | --- | --- |
| 1 | A thrown ball moves evenly although ticks arrive in uneven groups | Real ticks from Simulation, delivered irregularly within 100 ms: the ball's drawn place advances in every frame. Control: the same arrivals with a delay of one tick make it stand |
| 2 | A long stall holds the picture once, and the ball then goes on without going back | A burst after 150 ms and after 1 s |
| 3 | A machine at 10, 25, 55 and 100 % speed moves evenly at that speed | The drawn ball does not stop at 55 % |
| 4 | Screens of 30, 60 and 120 Hz show the same motion | Place against run clock agrees |
| 5 | Belts stay on their wheels and the run clock fits the picture | In a frame between two ticks, the belt's ends lie on the drawn wheels within the present 1 cm allowance |
| 6 | Clocks of the workers that differ or drift make no difference | After stage 4 no record between workers holds a clock value; the harness runs with workers' clocks hours apart |
| 7 | A device whose workers answer only after 2 ms or more starts and plays | Start and Run with slow answers. This never worked before |
| 8 | Pause, Step, Completed, Reset, a new Run and a cut show the right moment | One scenario for each row of "What happens when" |
| 9 | A torn or overwritten record is never drawn | Two real threads on the compiled ring |
| 10 | Growing machines lose no picture | A read that outgrows its slot during a Run |
| 11 | On a page slowed 6 and 20 times the ball moves in the frames drawn, and no second passes without a frame after the start | Chrome, ball height against run clock |

Tolerances follow `docs/testing-guidance.md`. Rows 1 to 10 are native or Node tests; row 11 is a measurement on a real page.

## Measuring

Before stage 2 and after stage 5, with the same machines, the same Mac and the same scripts, three runs each, median and worst:

- machines: the 34-part powered one, and the 142 standing parts (30 of them fixed);
- Chrome, release bundle, normal and with the page's processor slowed 6 times;
- tick time, frame time and longest gap, share of real time, bytes per tick, memory, time from opening to a usable page.

Slowing the page in Chrome slows the page only, not the workers. The numbers are of a loaded Mac and compare with each other only. No fixed limit on time is a gate; a worse frame time or start than before is a finding that is repaired or reported.

Whether the page can carry the Animation worker's work is measured in stage 5 by evaluating the 34-part and the 142-part machine's channels on the page, slowed 6 times. The page's C# is probably interpreted, not compiled, so this is not to be guessed. The proposal is to remove the worker if that costs less than 1 ms of a frame.

## Later slices, not here

1. **Contacts of boxes against hollow shapes:** 31 % of a tick of 142 standing parts, although nothing moves. Keep them while neither body moves. Worth its own slice first; it changes physics, so it must not hide in this one.
2. **Checking the finished tick:** 10 %. Check only what the tick changed. Worth a slice after the first.
3. **ENGINE-WASM-THREADS:** the ring in the solver's own memory, without the last copy. Both percentages are from native Release runs of 24 December 2026.

