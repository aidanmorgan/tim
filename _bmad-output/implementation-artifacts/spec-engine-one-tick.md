---
title: 'One master tick, a ring of whole ticks, and a page that paces itself (ENGINE-ONE-TICK)'
type: 'feature'
created: '2026-12-25'
status: 'done'
baseline_revision: '64d5c7ad'
review_loop_iteration: 0
context:
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/docs/design/worker-transport-and-lifecycle.md'
  - '{project-root}/docs/design/architecture-and-isolation.md'
  - '{project-root}/docs/design/animation-and-rendering.md'
warnings: []
deferred:
  - summary: >-
      PAGE-MEMORY-GROWTH: the page's memory grows by 4 to 5 MB a minute for as long as the game is open.
    evidence: |-
      40 Runs with 142 parts, second half: published main 2715d877 4.7 MB a minute, this slice 4.6. The live .NET heaps and both workers' memories are flat; the used pages of the page's wasm memory rise in both versions. Cause not found. Figures and next steps in deferred-work.md. Deferred by the coordinator under Re-review scope.
    location: >-
      _bmad-output/implementation-artifacts/deferred-work.md
    severity: medium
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
4. **The Animation worker stays** (coordinator's ruling, 25 December 2026). This slice makes it work without a clock and measures, last, what the page would pay without it. Removing it is a later decision of its own, with those numbers.
5. **Hidden pages keep their own slice** (HIDDEN-TAB-PAUSE).

## Design

### The tick ring

- One shared buffer, one writer (Simulation), any number of readers. Header: slot count, slot capacity, the count of ticks written, the sign of work.
- Tick record *n* goes to slot *n mod depth*. Slot header: sequence, record number, world epoch, tick, last message, byte length. Then the encoded read. The tick is there so that a reader finds a tick by its number without decoding.
- The world epoch says which world the record belongs to. A reader takes only records of the installed world. Any other record is skipped; that is never a fault. The Animation worker needs this most, because it never sees the answers of commands. Pause, Resume and Completed keep the world, so older records are still drawn after them. A Reset and an edit change it, so they are not.
- The ring holds committed ticks only. An attempt that failed is no record: it is a message, with its reason and the tick and revision at which the machine still stands.
- Every access is one atomic 32-bit load or store. The writer makes the sequence odd, writes, makes it even. A reader keeps a copy only if the sequence was even and did not change, and the record number is the one it asked for. Other accesses are not ordered on ARM processors.
- A read that outgrows its slot allocates a new ring with twice the slot capacity. It is posted to the readers. The newest records are copied into it first, so that growth never loses the pair being drawn.
- The writer never waits for a reader.
- An installation reserves the room for its machine before it is committed. If the memory is not there, the edit is refused for lack of room and the present machine stays, as today.

**Cost of a frame.**

- Of the newest record the page reads the header only.
- A frame draws from the *later* of the two records around the playhead: its motion covers the whole tick. Of the earlier one it decodes only the states that have no in-between (lamps, cuts, the goal), and nothing if it has that record already. A page that draws 10 frames a second decodes at most 10 whole ticks a second, not 120.
- The motion holds only the pieces that the tick used: at 120 Hz 4 for each body, of 80 bytes each. Before this slice every body had 8, so half of it was empty. The solver's own table keeps room for 8, the finest cadence; the checked read takes the used ones out of it. An installation reserves the ring's room for the paths of all its bodies. A tick writes every state field, a zero one too, so its size does not depend on what happened in it and the room measured at the installation holds.
- A body's pieces are found by its place in the list. Today every look-up searches all pieces of all bodies, so the cost grows with the square of the number of bodies.
- *Added on 26 December 2026, outside the reading of ticks:* the node that a body moves is found once, when the construction is installed (`InstalledParts`). Until then every frame asked every part for every body: 3.2–3.4 ms of a frame of 133 parts on a page slowed 4 times. This cost is older than this slice. A replaced construction gets its own index. A body that two nodes claim, and a moving body that none does, are refused at the installation.

**Copies of one tick.** Today, in this order: (1) the encoder's result becomes a new array; (2) handing it to JavaScript copies it; (3) the worker copies it into another new array; (4) it is written into the latest-read slot, word by word; (5) the pose slot is composed, handed over, copied and written into the pose ring, all the same; (6) the 24-byte identity takes the same way and comes back as a receipt; (7) the page copies the posted array into C#. Stage 2 removes 3, 5 and 6. Copy 4 becomes the write into the ring. A reader's copy out of the ring is new; it is made only for records that are read. Copies 1 and 2 stay: measured, they cost too little to change (see stage 5).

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

1. **Newest.** Look at the header of the newest adoptable record.
2. **Speed.** `r` = ticks that arrived ÷ ticks that real time would have brought, from 0 to 1, over the last half second and at least the last four arrivals. The longest wait in it, with the ticks that ended it, is left out when it is more than three times the next longest: that is a stall, not the machine's speed.
3. **Speed of a new Run.** `r` is counted from the first tick that arrived: the later ticks ÷ the time since then. It never starts from an assumed value. Until a second arrival there is no speed and the playhead stands.
4. **Wait.** `g` = the longest time between two frames that saw a newer tick. A longer wait counts at once. Otherwise `g` falls towards the longest wait of the last half second, with a time constant of 2 s. In a new Run it is the longest wait so far, at least one frame.
5. **Distance aimed at.** `d` = `r × g × rate`, plus half a tick; at least 1 tick and at most 100 ms of ticks. An even 120 Hz worker and a 60 Hz screen give 2.5 ticks, about 21 ms. A machine at 10 % speed gives 1.5 ticks.
6. **Move.** The playhead advances by `frame time × rate × r`. The distance that is left after this move is compared with `d`: one tick or more too far makes the move 10 % larger, one tick or more too near 10 % smaller, in proportion between.
7. **Limits.** Never past the newest tick: there it waits and nothing is extrapolated. Never backwards within one world. More than 200 ms of ticks behind, or its record is overwritten: one jump to `d` behind the newest.

The frame shows the playhead's exact place between its two records: bodies by the motion that the later record carries, belts from the same bodies, declared channels, ropes, gauges, lamps and the run clock for that same moment. A state that has no between (a lamp, a cut rope, the goal) is that of the earlier record, the one that the playhead has reached.

The numbers in rules 2 to 6 come from a model of arrivals, not from a measurement. The reviewer's own model of these rules ran evenly at 10, 25, 55 and 100 % speed, with ticks at 60, 120 and 240 Hz, screens at 30, 60 and 120 Hz, and after stalls of 50 ms to 1 s; the usual delay was about 22 ms at 120 Hz on a 60 Hz screen. Stage 3 proves them with real ticks at 10, 25, 55 and 100 % speed and with stalls; one that fails is changed here.

### What happens when

| Event | Rule |
| --- | --- |
| New Run | The playhead stands on tick 0 until `d` ticks are there, at most 100 ms of ticks. Then it moves. No clock is waited for. |
| Burst after a stall | The playhead waits on the last tick, then goes on at normal speed. The new lateness raises `g`, so the next stall of that length is not seen. |
| Lost ticks | A record that is overwritten before the page read it is normal. The page jumps once and nothing ends. |
| Pause, Completed | No more ticks come. The playhead goes on at its last speed, or faster so that it takes 0.3 s at most, to the final tick and stands there. Then the picture shows the end. The run clock ends on the committed time exactly. |
| Fault, or a tick refused | It is a numbered message, like Completed, and never a record of the ring. It carries the last committed tick. The playhead goes on to the last committed tick; then the page shows the fault. |
| Goal reached | "SOLVED!" comes when the shown state holds the goal, not when the newest record does. |
| Step | One tick is written; the playhead moves over it and stands. |
| Resume | From the standing tick, like a new Run. |
| Reset, new Run, edit | A new epoch. The page shows its installed state at once. Records of the old epoch are not drawn any more. |
| Cut | The rope is whole until the playhead reaches the tick of the cut. |
| Speed changed by the player's settings | It is an installation; the ring gets the depth of the new rate. |
| Hidden page | It draws nothing. On return it jumps once. |
| Simulation worker lost | The session ends with its reason, as today. The last frame stays. |
| Animation worker lost | It alone is retired, as today. |
| Simulation silent for 10 s | The page says so and offers to reload, as today; the sign of work is read from the ring's header. |
| Building or Paused for a long time | No notice. Simulation has one timer of one second that does nothing but count the sign of work. |

### Order

Each message from Simulation to the page has a number, given when Simulation hands it over: it may still wait in the worker's queue while the next ticks are written. A slot carries the number of the last message handed over before it. This number serves the page's order only; which world a record belongs to is said by its epoch. The page does not use a record while that message is still on its way. So a tick never belongs to an installation that the page does not know. A message does not wait for the picture either: it names its own tick, the page checks it at once, and the playhead comes to that tick in its own time. (Stage 2 took the newest record before each message; stage 3 removes that, because the page now reads a tick only when it draws it.)

A page that slept may have lost the records before a message. So each message carries the tick and the authority revision at which it was made. The page checks a message, and the records after it, against those and against the installation, never against a record that can be overwritten. That holds for the steps of the revision, for cuts that wait for their tick, for the committed state behind a fault, and for the end of a Run. Such a message takes the place of the lost tick before anything is checked against it. Only a Reset cannot say how far the Run went that it ends; its revision may then lie as many ticks further as the Run could still have made.

### The Animation worker without a clock

It reads the same ring, every tick in its order, so a lamp that switches for one tick only still starts its clip. It passes over ticks only when it is more than a tenth of a second behind. Its own timer only wakes it. For each pulse it evaluates all world channels at the pulse's moment of the world and sends one batch, stamped with the world's epoch and that moment in 480 Hz steps. The page drops a batch of an earlier world; one of a later world waits until the page has installed it. When several ticks are there at once the worker evaluates each pulse of them. Before it takes a message of the schedule it reads the ticks that are there, so a Pause hides none of the last ones. Nothing is sent back for a batch, so a machine with many channels needs no more round trips than one with few. The page keeps batches until the playhead has passed them, at most a ring's span of them, and draws the newest one that is not later than the playhead. The hint and the goal banner belong to no world: they run on the worker's own elapsed time, and the page shows the newest result.

Belts are not evaluated there any more: the page draws them from the frame's own bodies.

A world result can so be at most one pulse older than the bodies. Belts and every value that is in the read itself are exact, because the page takes them from the frame's own record.

### What a passed-over tick may not lose

The page copies only the two ticks around the playhead. Whatever happens in one tick alone reaches it, or the Animation worker, in one of these ways:

| What happens | How it is carried |
| --- | --- |
| A hit, a pass, a touch, a pulse, a paid release, a break, a supply or level edge | An event record with its own ordinal and phase. Events have their own ring, and each reader reads every record of it, whichever ticks it reads |
| A ball captured, a node activated, a part broken, and so "SOLVED!" with its occurrence | A latch in every later tick until Reset, with the ordinal and phase at which it closed; the event record wakes the check |
| A goal that asks for two signals, one after the other | It needs both signals in the same tick, so a lesson may only name signals that stay until Reset. Both lessons of this kind name a lamp, which stays. A test over all playable lessons refuses a goal that names a signal which can clear during a Run |
| A count | The number itself, in every later tick |
| A cut rope | The rope's integrity and the cut's place, in every later tick |
| A timer that starts and ends | Its phase, start and due tick, in every later tick |
| A lamp, a supply or a gate that switches on and off again within a tick or two | The Animation worker takes every tick, so a lamp with a clip starts it at the tick of the switch. A picture without a clip (the battery's terminal) shows the level of the moment that is drawn; a level shorter than one picture has none |
| A fault, the end of a Run, an installation | A numbered message with its tick |
| The cause of a sound (there is no sound yet) | The event record |

The Animation worker waits with a tick whose installation it does not have yet, and reads it again once the Commit is there.

### Tests that go in stage 3 with what they tested

| Deleted | What covers the behaviour now |
| --- | --- |
| `AnimationChannelTests` (messages for each target and their receipts) | `WorkshopChannelFramesTests`, `AnimationWithoutAClockTests`, `AnimationTickOrderTests` |
| Codec and refusal tests of the belt message | Nothing to cover: the message is gone. `MechanicalLinkPresentationTests` and `MechanicalLinkSchedulingTests` test the belts that the page draws |
| The declared channels' projection from master time | `ACueInProgressGoesOnThroughEveryInstallation`, on the world's time |
| The hint that opens after a slow clock answer | Nothing to cover: the worker asks for no clock |
| The seven-pose history: its preparations, its recovery and what it keeps over an installation | `PlayheadTests`, `WorkshopSlowRunTests`, `SleepingPageTests`; an answer to Run that is late: `AnAnswerToRunThatComesAfterARunsOwnResultIsNotApplied` |
| The presentation rate's own floor over a change of rate | `ACadenceChangePresentsItsNextFrameWithinOneNewPeriod`; the picture cannot go back, because the playhead does not |
| A late read's lag by its capture stamp; a clock that is matched again within a Run; a restamped read | Nothing to cover: the page compares no clocks and a read carries no time |
| Tests that came with main at the merge (`e5612e15`, `a6d253d0`, `8c5b9f3a`): a master clock set back or ahead, answers that do not agree, a worker that gets no answer | Nothing to cover: nobody asks for a clock. Workers whose clocks lie hours apart are rows 6 and 7 |

## Stages

Each stage builds and passes its tests, and is one commit. Tests come first.

| Stage | Built | Deleted in the same commit |
| --- | --- | --- |
| 1 | This spec and the design text | The design text of the clock exchange |
| 2 | Tick ring; page and Animation worker read it; message order; messages carry their tick and revision; the end of a Run and a failed attempt are messages; sign of work in the ring's header, and its idle timer | Posted reads and their receipts and ledger; the shared pose ring with its encoder; the latest-read slot; the sign of work in the clock ring; the extra read after the end of a Run |
| 3 | Playhead; everything of a frame from one place; one Animation batch for each pulse, stamped with the world's epoch and moment; motion pieces indexed by body and only those used | The seven-pose history; Animation's messages for each target, their receipts and `latestSamples`; its belt geometry (`MechanicalSamples`, `AnimationOutputKind.Geometry`, `MechanicalLinkWire.cs`) |
| 4 | Simulation paces itself with its local clock alone | The page's clock mapping and use of master time; the capture stamp on reads, `ValidateCaptureAtReceipt` and the check of a tick's due time; lost time on the wire (these three were planned for stage 3, but each checks the clock's fields, so one commit takes them all); clock master context, clock ring, peers, probes, replies, derivation, mapping; the master generation on answers and controls; `MasterNativeOrigin`, `InstalledAt`, `AnchorMaster`, `OutputAppliedAt`; the admission in `native-clock.ts`, which can still refuse a device with a coarse clock; their schema records, enums and diagnostic records; the "match their clocks" line and its message; their tests; the clock fixtures in `tools/LifecycleContract`; the Chrome tools' clock signals, their session faults and their recalibration checks |
| 5 | Not built, after measuring. Copies 1 and 2 take about 12 µs together of a tick of 133 parts (68,176 bytes), which itself takes about 25 ms; writing it into the ring takes 158 µs and reading it 154 µs. The measurements after are below | Nothing |

A stage that leaves something half used says so in its commit. Stage 2 does: until stage 3 the page still places a frame by its clock mapping, and its 10 ms timer takes only the newest tick, so ticks that are 8.3 ms apart are partly passed over and the picture moves unevenly. **Stages 2, 3 and 4 are therefore published together, never stage 2 alone.** After stage 4 a search for the deleted names must find nothing outside history and archives. The version-1 wire grammar of `docs/work-orders/P0-005` and its fixture `tools/WireContract` still list a clock probe: that grammar was never built and is a record of that work order.

Stage 4 deletes the Chrome suite `tools/e2e/clock-master.test.ts`. It blocked the Simulation worker for 20 ms, 600 ms and 4 s, changed `performance.now` in the page and in the worker, and asked that the clocks were matched again. There is nothing left to match. What it proved for the player stays proved: that a blocked worker ends no Run by `WorkshopSlowRunTests` and `WorkshopTickLoopTests`, and that a worker whose clock stands still or runs hours apart starts and plays by the Node harness of the Simulation worker and by `WorkshopActivationAnimationTests`, whose workers' clocks are hours apart (rows 6 and 7).

Today a page whose clocks never match waits on the loading screen for ever (`BrowserWorkshopClient.Create`, its loop on `Clock.IsQualified`). The stage that deletes that loop proves that this start is gone (row 7).

`tools/e2e/workshop-driver.ts` and the suites that read the old pose ring through it, such as `capacity-9r5b.test.ts`, are rewritten against the tick ring in the browser phase, which is when they run again.

## Acceptance

| # | The player sees | Proof |
| --- | --- | --- |
| 1 | A thrown ball moves evenly although ticks arrive in uneven groups | Real ticks from Simulation, delivered irregularly within 100 ms: the ball's drawn place advances in every frame. Control: the same arrivals with a delay of one tick make it stand |
| 2 | A long stall holds the picture once, and the ball then goes on without going back | A burst after 150 ms and after 1 s |
| 3 | A machine at 10, 25, 55 and 100 % speed moves evenly at that speed | The drawn ball does not stop at 55 % |
| 4 | Desktop screens of 60, 120 and 144 Hz show the same even motion | The drawn place advances evenly in every frame at each of the three, and place against run clock agrees |
| 5 | Belts stay on their wheels and the run clock fits the picture | In a frame between two ticks, the belt's ends lie on the drawn wheels within the present 1 cm allowance |
| 6 | Clocks of the workers that differ or drift make no difference | After stage 4 no record between workers holds a clock value; the harness runs with workers' clocks hours apart |
| 7 | A device whose workers answer only after 2 ms or more starts and plays | Start and Run with slow answers. This never worked before |
| 8 | Pause, Step, Completed, Reset, a new Run and a cut show the right moment | One scenario for each row of "What happens when" |
| 9 | A torn or overwritten record is never drawn | Two real threads on the compiled ring |
| 10 | Growing machines lose no picture | A read that outgrows its slot during a Run |
| 11 | On a weak laptop the ball moves evenly in the frames drawn | Chrome slowed 4 times, ball height against run clock. Runs slowed 6 and 20 times prove only that nothing ends and nothing gets lost |
| 12 | A bench that only stands, in Building or Paused, never says that the machine is slow to answer | More than 10 s without a tick: no notice. Control: a Simulation that stopped does bring it |
| 13 | A Run that faults shows its last good tick first and then says what happened | A real fault in the middle of a Run. Stage 2: it arrives with its last good tick, also when that record was lost. Stage 3: the playhead reaches that tick first |
| 14 | A page that slept goes on | A Cut is answered, then more than a ring of ticks passes with the page asleep: the rope is cut, the Run goes on, nothing ends |
| 15 | A new Run at 10 % speed moves evenly from its second tick on | Drawn place in the first two seconds |
| 16 | "SOLVED!" does not come before the picture shows it | A goal in the newest tick while the playhead is behind it |
| 17 | A machine with many lamps and gauges shows them for the same moment as one with few | All channels of a pulse arrive together, whatever their number |
| 18 | After a Reset nothing of the first Run comes back, neither in the picture nor in a lamp | Reset and a second Run while records (stage 2) and an Animation batch (stage 3) of the first Run are still unread, for the page and for the Animation worker; nothing ends |
| 19 | One press of Reset always brings the bench back, also just as the Run ends by itself (an older defect, found with a page slowed 20 times) | A Reset that is under way while the Run completes |
| 20 | A hit, a count, a cut, a capture with "SOLVED!" and a lamp that switches for one tick are not missed when the picture passes over the tick in which they happen | For each: that very tick is not drawn, and the next picture or lamp shows it. For the lamp: several ticks arrive at once. Once more with a page that wakes after more ticks than the ring holds |
| 21 | A machine of 133 parts that runs at a third of real time moves slowly but evenly | Its ticks arrive at 40 a second in uneven groups: the drawn place advances in every frame, without stop and go. Also in Chrome, ball height against run clock |

Tolerances follow `docs/testing-guidance.md`. Row 11 is a measurement on a real page; the others are native or Node tests.

## Measuring

Before stage 2 and after stage 5, with the same machines, the same Mac and the same scripts, three runs each, median and worst:

- machines: the 34-part powered one, and the 142 standing parts (30 of them fixed);
- Chrome on a desktop, release bundle, normal and with the page's processor slowed 4 times, as a weak laptop. The owner put phones aside on 25 December 2026: no phone or touch check;
- tick time; frame gaps (median, 95 %, longest); share of real time; bytes per tick; memory and its growth in a minute; time from opening to a usable page;
- in each frame, the time to decode the ticks and the time to prepare the drawing, belts included;
- Animation messages a second, and the age of a result when it is shown; what it costs that worker to decode every tick, at 133 parts;
- time from a press to the changed picture;
- one run with the workers slowed as well as the page, because a weak laptop slows both.

Chrome's setting slows the page only; the workers need their own. The machine's load is written beside each number, because the Mac is shared; the numbers compare with each other only.

**Expected result:** the machine of 142 parts gets clearly better in frame time or in its longest gap. "Not worse" is not enough. A worse start, frame time or memory than before is a finding that is repaired.

What the page would pay for the Animation worker's work is measured last, by evaluating the channels of both machines on the page, slowed 4 times. The page's C# is probably interpreted, not compiled, so this is not to be guessed. The numbers go to the later decision about that worker.

### Measured on 26 December 2026

Chrome on the shared Mac, compiled bundles, in the order main, new, new, main, two Runs each. A new picture is one whose matrices differ by 0.001 or more from the picture before it. All rates are after the first two seconds of a Run.

**The candidate's code, `3c6a35e3`, against the published main, `2715d877`** (load 17–47):

| | Main | This slice |
| --- | --- | --- |
| 120 Hz, 33 parts: new pictures a second | 60.0–60.2 | 60.0–60.1 |
| 120 Hz, 33 parts: 99 % of the gaps within | 16.7 ms in two Runs, 25.0 ms in the other two | 16.7 ms |
| 120 Hz, 133 parts: new pictures a second | 57.0–58.4 | 60.0–60.2 |
| 120 Hz, 133 parts: 99 % of the gaps within | 33.3 ms | 16.7 ms |
| 144 Hz, 33 parts: new pictures a second | 60.0–60.2 | 60.0–60.3 |
| 144 Hz, 133 parts: new pictures a second | 57.1–59.2 | 60.2–60.6 |
| 144 Hz, 133 parts: 99 % of the gaps within | 34.7 ms | 20.8 ms |
| Slowed 4 times, 133 parts: new pictures a second | 40.6–48.9 | 46.1–49.6 |
| Slowed 4 times, 133 parts: longest standstill at the start of a Run | 117 and 267 ms, then 1,267 and 1,633 ms | 283–317 ms |

- Slowed 4 times the two rates overlap, so a higher rate is not shown there. Main's standstill was short on one page load and long on the other.
- 120 and 144 Hz are frames that the measuring script gives out at that rate. How late real frames begin was measured at Chrome's own 60 Hz only: at most 1.3 ms off their usual lateness in three Runs and 5.6 ms once in the fourth. All four Runs showed 60.0 new pictures a second and no gap longer than 16.7 ms.

**`01a86358` against a compiled main of the same day, `d1128e49`.** `3c6a35e3` changes only when a picture is due:

| | Main | This slice |
| --- | --- | --- |
| Slowed 4 times, 142 standing parts: new pictures in the 10 s window (nothing moves after the start) | 6–9 | 55–58 |
| Slowed 4 times, 142 standing parts: longest standstill at the start of a Run | 1,017–1,167 ms | 267–350 ms |
| Normal speed, 133 parts: page work for a frame | 9.7–10.1 ms | 5.1–5.6 ms |
| Normal speed, 142 standing parts: page work for a frame | 10.2–10.4 ms | 5.8–6.1 ms |
| Normal speed, 133 parts: from Run to tick 900, 7.5 s of the game | 10.93–12.08 s | 10.43–11.65 s |
| Normal speed, 142 standing parts: from Run to tick 900 | 10.68–11.06 s | 10.62–10.83 s |

Both large machines still run slower than real time, because their tick takes the physics worker longer than 8.3 ms. This slice does not change that.

**Replaced by the figures above:** the first measurement, a quick local bundle of `83980f2c`, page slowed 4 times (load 19–33 with 133 parts). "Page work" is the frame callback and all messages of the page's thread together, in ms for each drawn frame, from profiles of their own.

| | Main | This slice |
| --- | --- | --- |
| 133 parts: new pictures a second, after the first two seconds | 43.9–46.2 | 47.7–52.1 |
| 133 parts: longest standstill at the start of a Run | 950–1,233 ms | 150–317 ms |
| 133 parts: page work | 19.0–21.0 | 17.4–18.9 |
| 142 standing parts: new pictures in the 10 s window (nothing moves after the start) | 7–16 | 57–62 |
| 142 standing parts: longest standstill at the start of a Run | 900–1,117 ms | 267–317 ms |
| 142 standing parts: page work | 18.4–19.1 | 18.7–19.9 |

- Main's standstill at the start has a cause of its own, which the branch `parts-list` repairs by itself: the page rebuilds the list of parts at every step of catching up. That gain and this slice's overlap, so they must not be added.
- With 142 standing parts the page's work for a frame is 0.7 ms higher on average, and the two ranges overlap.

## Review Triage Log

Two reviewers read every candidate, one informed and one blind. Each confirmed finding is repaired in the commit named, unless the row says deferred.

1. `109d4be1`, design: ten findings, all `[patch]`, in `326510ad`.
2. `7f0d5478`, informed and blind: a frame before an answer stopped the game; the last ticks after Pause came late; a long delay after a hidden page; a search for every body; ticks unread before a schedule message; design texts. All `[patch]`, in `6a8a27d0`.
3. `6a8a27d0`: engine errors ignored in one test, one sentence of the design, spacing. `[low]` `[patch]`, in `0c1c6fc6`.
4. `cdd04ada`, merge of main: one coupling violation of the maintainability gate, `[patch]`, in `46cbac40`. Both Pass there.
5. `bd46cbba`, merge of main, and `73f6e386`: both Pass. A Construct with another cadence ended the session, `[patch]`, in `a2098d1a`. Both Pass there.
6. `55105628`: blind Fail with two findings, a test case that always failed and a tick larger than its room in the ring. `[patch]`, in `01a86358`. Both Pass there.
7. `01a86358`, before approval: uneven pictures at 120 Hz, `[patch]`, in `3c6a35e3`. Both Pass there. `[defer]` PAGE-MEMORY-GROWTH, as old as main and outside the repair, under Re-review scope (owner decision, 21 November 2026); figures in `deferred-work.md`. `[info]` screens above 165 Hz, recorded there too.

## Publication receipt, 26 December 2026

`d3211df5d3bbec1bcb3a3bee915776de1eb63b99`, fast-forward from `2715d877`. Independent SnapshotApproval Pass on that SHA. Full local round counted from `01a86358`: 10,692 C# and 228 Node tests, 0 failed, 0 skipped; affected classes on `3c6a35e3`, whose code this commit has: 4,245 passed, 0 failed, 0 skipped; hook on the published commit 162 passed. Pages run 51854277292 built and deployed it, build mark 639338338534641028. Live playtest on that mark: Pass.

## Later slices, not here

1. **Contacts of boxes against hollow shapes:** 31 % of a tick of 142 standing parts, although nothing moves. Keep them while neither body moves. Worth its own slice first; it changes physics, so it must not hide in this one.
2. **Checking the finished tick:** 10 %. Check only what the tick changed. Worth a slice after the first.
3. **ENGINE-WASM-THREADS:** the ring in the solver's own memory, without the last copy. Both percentages are from native Release runs of 24 December 2026.

