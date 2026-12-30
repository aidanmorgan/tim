---
title: 'Parts at rest cost no contact work, and pairs of neighbours last (ENGINE-RESTING-ISLANDS)'
type: 'performance'
created: '2026-12-25'
status: 'done'
baseline_revision: 'b642663e'
context:
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
  - '{project-root}/docs/design/physics-core-and-soa.md'
  - '{project-root}/docs/design/architecture-and-isolation.md'
---

# Engine: resting islands

**Aim.** Complex machines run without slowdowns. A machine of 131 powered parts, 69 of its 79 moving bodies asleep, still searches the contacts of every sleeper four times a tick. After this slice a part at rest costs no contact search, no contact rows and no solve, and two neighbouring colliders are found once instead of four times a tick.

**Baseline.** Branch `engine-speed-1` at `b642663e`. The slice merges main once, when ENGINE-SPEED-1 is published.

**Design authority.** [Physics Core](../../docs/design/physics-core-and-soa.md) §4, §5.1 [life of a pair](../../docs/design/physics-core-and-soa.md#pair-life), §5.3 [rest rule](../../docs/design/physics-core-and-soa.md#rest-rule) and [life of an island](../../docs/design/physics-core-and-soa.md#island-life), §7, and [§5.8](../../docs/design/physics-core-and-soa.md#box2d-programme) for the programme. That text is part of this slice's diff.

## INVEST card

- **Independent.** Needs only ENGINE-SPEED-1's sorts and layout. It touches no wire schema except the body's sleep lanes.
- **Negotiable.** Class and file names, list layouts. Not negotiable: the substep order, the invariants and the rest rule.
- **Valuable.** Native medians per tick at `b642663e`, five repeats in turns, machine load 13 to 21:

| Machine | Today | A and B | A, B and C |
| --- | --- | --- | --- |
| 131 parts, seconds 2 to 4 | 4.02 ms | 3.06 | 3.00 |
| 131 parts at rest | 2.61 | 0.63 | 0.61 |
| 142 parts, seconds 2 to 4 | 2.28 | 0.29 | 0.27 |
| 142 parts at rest | 2.23 | 0.29 | 0.27 |
| 40 balls at rest | 3.58 | 3.49 | 0.094 |

  It gives nothing to parts in motion: 12 running drives (1.18 ms) and 120 falling balls stay as they are.
- **Estimable, small.** Three commits in one publication: A pairs, B stored islands, C rest rule. A and B change no result. C changes when things come to rest. If C is refused in review, A and B stand alone.
- **Testable.** The rows below.

## A. Lasting pairs (`SpatialIndex.cs`)

State: `_pairs`, a sorted list of packed keys (lower slot, higher slot); `_moved`, the slots inserted into the dynamic tree since the last search, each once.

1. Every insertion into the dynamic tree records its slot in `_moved`. A change of either tree's membership or of a static box records every slot.
2. The pair step first removes every pair that names a moved slot. Then each moved slot asks both trees with its fat box and adds a pair with every collider of another body, unless both are static. Two moved slots find each other twice; the lower slot keeps the pair. Then the list is sorted.
3. Each substep reads the list in order and applies today's definition unchanged: `T ± m` overlap, both enabled, not jointed. Those three are read each time, so they need no invalidation.

**Invariant.** `T ± m` lies inside the fat box of every collider in a tree, so the list holds every candidate pair. **Discarded tick:** nothing to undo.

**Legacy to delete:** the query per collider in `Pairs` with its `_pairKeys`.

## B. Stored islands (new `RestingIslands.cs`, `WorkshopPhysicsEngine.Resting.cs`)

**What one holds.** Its bodies, with the pose and mass of each; its contact points in canonical order, with their impulses; its contact rows' warm states and `Coulomb` blocks by warm key; and which of its points an observer reads. It does not hold body records, or joint, drive, span or capture rows, sensors, stores or thermal state: those stay in the working tables, because a change in them wakes the island.

**When a component is stored.** At the end of a substep, after the L8 commit, when every body of it is asleep with `SleepSubsteps >= 1`. A collider that can change its shape on a static body is no exception, because of the wake committed before B: a real change names the island through its stored points, and step 2 of the next substep releases it before the pair search. Its pair with such a collider is skipped only while a stored point lies on that collider, so no contact is found twice and a new one is not missed. An island on a `ContactWork` that releases on a body at rest is not stored.

**Substep order.**

1. Loads, sources, shape and mass changes run as today and write wake requests.
2. Before the pair search, an island named by a wake request returns its warm states and is released without its points. Its contacts are searched anew this substep.
3. Sync, pairs, narrowphase and rows skip what is stored. A stored collider keeps its box and its reaches. A pair with one awake side is searched.
4. The partition joins all bodies of each stored island first, then reads the rows.
5. `IslandSleep.Settle` decides as today, from bodies and non-contact rows.
6. A stored island that is now awake returns: its warm states, then copies of its points, then their rows with block numbers that continue. The row table is sorted once afterwards.
7. Islands, warm start and solve follow. `Partition` therefore moves to the top of `SubstepPasses.Push`, before the arrays per row are sized.

A belt that starts under a sleeper needs no rule of its own. A driven surface's source is always a hinge and its friction row names the hinge's bodies, so the drum is in the same component; its drive row stays in the table and wakes the island. Step 4 must join all bodies for this, the drum included.

**Three holes of the prototype, each a task:**

- [ ] **Order of the contacts observers read.** The prototype appends a returned island's points and the observed ones at the end of the list. Sort the list in the canonical pair order (`min`, `max` collider handle, `FeatureId`) after both are added.
- [ ] **Copy on return.** `CommitPoints` writes to a point. The prototype gives back the stored points themselves, so a discarded tick would find them altered. Return copies.
- [ ] **`WakeAround` sees every neighbour.** The prototype shows it only the observed points of a stored island. It reads the points of the stored islands too.

Two more differences from the prototype: a changed static geometry releases every stored island, and the island objects are reused from a free list, so storing allocates nothing in a steady state. A wake makes copies of the points it returns, as the contact search makes new points for a body in motion on every substep.

**Readers of contact points** that must get the observed ones: `DispatchContactRows` (triggers, loads, integrity, touches), `ServoCommands.Observe`, a prismatic joint's `MovingContact`, `SimPrismaticRetention.Commit`, `WakeAround`.

**Lifecycle.**

- *Discarded tick:* a stored island is never altered. `KeepCarriedState` keeps the list of references, `DiscardCarriedState` puts it back. At the start of a tick an island whose bodies are not all asleep at the stored pose and mass is released.
- *Reset and a new Run:* admission makes a new engine, which has none.
- *The page:* no change. Sleepers keep pose, zero velocity and sleep phase in the world record, written every tick. The diagnostics count of contacts counts worked contacts; its description says so.
- *Limits:* none on bodies or islands. Lists grow by doubling.
- *Ownership:* one thread owns all of it. No locks, no workers.

**Legacy to delete:** the narrowphase, row assembly, sort and warm lookup of sleeping components, and the code in the passes that carries the impulses of sleeping contact rows from substep to substep where nothing else needs it (joint rows of a sleeper still do).

## C. Rest rule (`Rows/IslandSleep.cs`)

The [rest rule](../../docs/design/physics-core-and-soa.md#rest-rule) replaces the growth of speed. Each body has its own window of 240 substeps. State: `Σv·h` and `Σω·h` of the movement each substep really makes (the Push velocities as integrated, after the hold at the edge of the world), both sums at the half, and the verdict. They replace `MidSpeed` and `MidSpin` in the body's sleep lanes of the world record, so commit and discard need nothing more. This is 40 to 48 bytes a body, about 3 kB a tick at 131 parts. Every non-finite sum refuses the world, as the lanes do today. The prototype keeps the sums in a dictionary; do not take that over.

**Exact form.** At each substep an awake body's running window counts on; at its half the sums are recorded; when it is full the body is judged and a new window starts from zero.

- *One value for travel and turn.* For a travel `m` and a turn `t`, the length is `|m| + r·|t|`, `r` the body's torque scale divided by its load scale: the distance from its centre of mass to its farthest point. Every test uses it. There is no separate verdict for turning.
- *Quiet:* with `d1` and `d2` the sums of the two halves, all three hold.
  - *Near:* `|d1| + |d2|` is below 0.2 mm. The first version took `|d1 + d2|`, which is zero for a body that turns back.
  - *Not growing:* `|d2| − |d1|` is at most 0.625 µm, what `a_q` adds to a body from rest.
  - *Not turning:* `|d2 − d1|` is below 31 µm. A steady acceleration `a` makes it `a·(0.25 s)²` whatever the starting speed and direction, so no push from 5e-4 m/s² on, half of the bar, ever ends in sleep. One window is enough, with no state added.
- *No memory of earlier windows.* Each window is judged alone. A window that is not quiet, or a restart, leaves nothing behind. A full window that is not quiet starts the next one from zero.
- *State:* four vectors (travel, turn, and both at the half: 48 bytes) and the running window's substep count. The verdict stays where it is today: `SleepSubsteps` reads the full 240 while it stands and at most 239 otherwise. The window's count is its own lane beside the verdict, so the body record grows from 208 to 256 bytes.

**The bar.** A steady push or turning push of 1e-3 m/s² or more, of the body or of its rim, in any direction and against any starting speed, never ends in sleep. A push that kept a body awake from rest at `b642663e` still does.

**Tried and not used: the distance of `d2` from the line between 0 and `d1` as growth.** It also catches a weak push across a drift. But a heap trembles by a few µm in changing directions, so 40 balls and the stack of eight never slept (12 s). The difference bound leaves both alone: their halves differ by less than 5 µm.

**When the test machines come to rest.** The tick, read every 20 ticks at 120 a second, from which as many bodies sleep as ever will.

| Machine (bodies) | `b642663e` | C, first version | C, as above |
| --- | --- | --- | --- |
| 133 parts, powered (69 of 79 sleep) | 480 | 520 | 540 |
| 150 parts, standing (60 of 60) | 220 | 220 | 220 |
| 33 parts, powered (14 of 23) | 180 | 180 | 180 |
| 40 balls (40) | never | 680 | 680 |
| Stack of eight and a ball (9) | never | 260 | 260 |

**A weak push against a drift (known gap).** A steady push below 5e-4 m/s² that slows a drifting body looks like a brake: the body may sleep once it is slower than about 0.5 mm/s, before or just as it turns back. Across a drift the same holds below 1.3e-4 m/s², for a drift of 0.25 to 0.4 mm/s at 1e-4. *Origin: the rule on exact motions, 5,001 starting speeds up to 10 mm/s for each push.* At `b642663e` a push against the motion froze a body more often: at 0.02 m/s² too, and at up to 9 mm/s; across a drift of 0.3 mm/s it froze one at 9e-5 but not at 1e-4 m/s² (Informed's probe).

**A ball that spins in place.** A ball touches at one point, so its friction patch has no twist radius and nothing brakes a spin about the contact normal. Such a ball spins for ever, stays awake and keeps the bodies it touches awake. From 0.02 rad/s that was so before this slice; under C it begins where the surface turns 0.2 mm in a window, about 0.004 rad/s at a radius of 0.1 m. In E4 the ball ends at 0.0064 rad/s. The brake, a general law for spin at a contact from declared material data, is its own slice, `ENGINE-SPIN-REST`; nothing is added for it here (coordinator, 25 December 2026).

**What C does not catch.** A push of up to about 1e-3 m/s² (a ten-thousandth of the weight) can end in sleep if it pauses for 0.5 s or longer, or if it is hidden in the jostling of a heap. That is so at `b642663e` too, and less often under C. A window that falls into a pause sees no push. A change of load on the body itself above about 1.2e-3 m/s² restarts its window, so stronger pushes that act on the body directly are seen; one that arrives through a contact has no such guard.

How often a pushed body falls asleep. One free body, 200 random starts, up to 30 s each, `a_q` = 1e-5 m/s². *Origin: a calculation of the two rules on made-up motions, not a run of the engine; the restart by a load change is left out.*

| Motion | `b642663e` | C |
| --- | --- | --- |
| Steady push of 1.1 `a_q` | 0 % | 0 % |
| Push that triples every 0.5 s, from `a_q` | 0 % | 0 % |
| Push that triples every 0.5 s, from `a_q`/10 | 100 % | 100 %, after 0.5 s, while it is still below the bound |
| On and off every 0.125 s, mean 2, 10 or 100 `a_q` | 0 % | 0 % |
| On and off every 0.5 s, mean 2 / 10 / 100 `a_q` | 78 / 56 / 49 % | 77 / 37 / 5 % |
| On and off every 2 s, mean 2 / 10 / 100 `a_q` | 100 / 100 / 100 % | 100 / 92 / 42 % |
| Jostling of about 20 µm/s and a push of 2 / 10 / 100 `a_q` | 100 / 100 / 0 % | 100 / 63 / 0 % |

A stricter rule, the mean growth over eight windows, was tried. It still let some of these pushes sleep and kept 40 balls awake, so it is not used. A heap of 120 balls does not come to sleep under C; that belongs to ENGINE-LARGE-ISLAND.

**Legacy to delete:** `MidSpeed`, `MidSpin`, `QuietGrowth`, their ABI lanes, validation and wire test cases.

### Two questions settled

**Push after the verdict.** Windows are not in step, so a body's verdict can be up to 0.5 s old when the last body of its island becomes quiet.

- *A load on the body itself* (weight, jet, delivery, wake request, changed row): its window restarts at once. This is today's behaviour.
- *A push through a contact:* the pusher is in the same island. If a load, delivery or row began its push, its own window restarted, and the island cannot sleep for the next 0.5 s. If it arrived moving, it has no quiet window. It becomes quiet only after a whole window of less than 0.2 mm without acceleration, and the body it pushes moves with it.
- *Motion that begins by itself* under constant loads, such as a stack that starts to lean: a verdict ends as soon as the running window has moved the body 0.2 mm. So sleep can stop such a motion only within its first 0.2 mm, a tenth of what the envelope's Creep row allows in a minute.

One window clock for all bodies was tried, so that no verdict could be old. It kept 40 balls awake that otherwise sleep and broke two tests that fix when a body falls asleep. It is not used.

**60 m from the origin.** The verdict sums velocities and does not depend on the place. The pose is stepped in world `f32`: at 60 m one step is 3.8 µm, so a body slower than 0.92 mm/s stays where it is while it is awake and keeps its speed; at 5 m the same holds below 0.11 mm/s. That is today's behaviour and this slice does not change it. What is required at 60 m: a pushed body stays awake and its speed grows, and once it is faster than 1 mm/s it moves. No test asks for movement below that speed.

## Acceptance

Float rules: the [float comparison and effort rules](../../docs/testing-guidance.md#float-comparison-and-effort-rules) apply. Each row is one scenario through `LawScene`, `PlayRun` or the integration harness; expected values come from the scene's physics, never from production constants. Sleep is read from `BodySleepPhase`. Rows E1 to E4 come first: write them before the change, and stop and report if one cannot pass.

| Row | Scenario | Expected | Control, and the failure excluded |
| --- | --- | --- | --- |
| E1 | A ball falls on a sleeping tower of 8 boxes | Every box is awake on the committed tick of the touch; the tower stands; all sleep again within the 10 s stall guard | No ball: stays asleep. Excludes a stored tower that acts as a fixed body, or returns without its warm states and jumps |
| E2 | The span that holds a shelf under a sleeping stack is cut | The stack wakes and falls by at least half the free height | Not cut: stays asleep. Excludes a stack left hanging |
| E3a | A free 1 kg body under 1e-3 m/s² for 4 s, near the origin and at 60 m (or the farthest place admission allows) | Never asleep; speed 4 mm/s ± 10 %; it has moved more than 4 mm of the ideal 8 mm in both places | Without the load it sleeps and does not move. Excludes a push frozen by sleep. The bound of half leaves room for the slow first second at 60 m |
| E3b | A box slides at 0.008 m/s without friction on a resting box for 10 s | It never sleeps and travels 0.08 m ± 10 % | A free box at 0.0002 m/s (0.1 mm a window) sleeps. Replaces the 0.008 case of `ASlideAboveTheSleepSpeedStaysAwakeAndOneBelowItSleeps`, now `ASlowSlideIsNeverFrozenBySleep`; the 0.012 case stays |
| E3c | Two free bodies touch; both are quiet; a jet then starts on one of them, away from the instant at which the other became quiet, and pushes both at 1e-3 m/s² | Neither sleeps, and both have moved more than half of the ideal distance after 4 s | The jet stays off: both sleep. Excludes a push through a contact stopped by an old verdict |
| E3d | A free body under a force that starts at 1.1 `a_q` and triples every 0.5 s, for 3 s | It never sleeps, and moves at 3.6 mm/s ± 10 % at the end. No scene authors a growing force, so the test drives the rule itself, substep by substep | The same body under a steady 0.5 `a_q` sleeps. Excludes a growing push taken for rest. The steady case of 1.1 `a_q` is the existing test at :820 |
| E3e | 40 balls dropped into a tray | All come to rest in the tray and all sleep within a stall guard of 20 s | Excludes a heap whose trembling keeps it awake for ever, at 3.5 ms a tick instead of 0.1. Do not assert the time at which they sleep |
| E3f | Free 1 kg bodies under a steady 0.001, 0.003, 0.01 and 0.039 m/s², with 25 starting speeds each, against the push and across it, for 4 s | None sleeps; each gains `a·t` ± 10 % | Excludes a body frozen where it stops to turn back, as at a quarter of `a`·1 s before the repair. What sleeps is shown by E3a's and E3b's controls |
| E3g | The same for a turning push whose acceleration at the rim is 0.001, 0.01 and 0.039 m/s². No scene authors a steady torque, so the test drives the rule itself | It never sleeps | A brake that stops the ball and holds it: every one sleeps. Excludes a wheel frozen at its turning point |
| E4 | A stored pile is woken in a tick that is discarded, and the Run goes on (`LawWorld.Step`, `discard`) | It ends in the poses of a Run in which nothing was discarded, within 0.1 mm | Excludes stored points altered by the discarded tick. Sleep is not asserted: the ball ends spinning in place (section C, "A ball that spins in place") |
| R5 | A winch starts to pull a sleeping box by a rope | The box wakes and moves with the rope | The winch stays off: asleep. Excludes a new pull that a stored island never sees |
| R6 | A box sleeps on a gas body, whose outlet opens only then (admission allows gas shapes on dynamic bodies only) | The box follows its top with a gap of at most 1 mm | No outflow: asleep, unmoved. Excludes an island stored on a shape that changes |
| R6b | A box sleeps on a clipped extrusion of a static post; the carriage that holds its other end draws it back until it ends 5 cm past the box's centre, still under its edge | The box tips off the end and falls by more than half of the free height; so does a box of side 4 cm when the bar is drawn right past it at 4 m/s | The bar shortens but still carries the box, then stops: awake on the way, then asleep where it was. The carriage stands: asleep throughout. Excludes a sleeper left hanging where a static body's shape was, and one kept awake by a bar that stands. Without the wake it stayed there asleep, so the wake is a commit of its own before B |
| R6c | A deflating gas ball rolls up to a sleeping box; the tick in which the box wakes, and those beside it, are discarded and computed again; the ball arrives in every part of a tick | The box wakes at the same moment as in a Run without the discard and ends in the same place, within 0.1 mm | Excludes a shape change that wakes what only the discarded attempt had touched. Before the repair the box woke up to three substeps early |
| R6d | A ball without weight sleeps against the cut face of a clipped rod, a face that belongs to the static post, while the rod's carriage slides on; a second ball strikes it from the side | They share the blow, 0.25 m/s each ± 5 %, and are solved with one row for each of the two contacts | Excludes a contact counted twice at the wake (three rows): once stored, once found for the moving rod. Such an island sleeps but is not stored |
| R7 | A load plate under a box that sleeps, then a second box is laid on it | The reading is steady through the sleep and the storing, and rises by the second box's weight ± 5 % | Excludes a stored island whose points no observer reads |
| R8 | A ball rolls between two sleeping stacks and touches both | Both wake at their own touch, not before; all come to rest and sleep | Excludes stored islands that merge or wake wrongly |
| R9 | Two stacks far apart fall asleep in either order, then each is struck | The outcome of each stack is the same in both orders | Excludes results that depend on the order of storing |
| R10 | Pairs, at `SpatialIndex` (test interface): moving, resting, disabled and jointed colliders, a body that leaves and comes back, a static box that changes | On every step the pairs are those of the definition tested over all colliders, in the same order | Excludes a missed neighbour, which falls through its support |
| R11 | Architecture guard: a machine all asleep | The diagnostics read of a tick shows no searched pair, no contact row and no solve, while its load and touch sensors still report | An awake one shows more than none. Work itself has no other observable |

**Existing tests that must pass with what they assert unchanged** (`IslandSleepTests`): drive target, supply opens, belt starts under a sleeper, jet starts, slow belt, rolled ball topples a sleeping stack, deflating gas body, sensor load of a sleeper, occupancy, load thresholds, retention released, struck box, cut span, acceleration just under and just over the bound; with `IslandSleepContactRowTests`, `IslandSleepLifecycleTests` and `SpatialQueryTests`. These changed with the rule or its state, and no others:

- The slide test: E3b above.
- `ALoadStartingAsABodyFallsAsleepOrJustAfterMovesIt` (`IslandSleepWakeRuleTests`) no longer assumes the exact substep of falling asleep; it starts the load at several substeps around it.
- The declared-row and load-threshold tests drive the rule directly, so they also call its new step after Push, or pass its new state.
- `D3Reference` in `SpatialQueryTests` leaves out pairs in which no body is worked. It reads the stored state from the engine, so it proves which pairs are found given the stored islands; R5 to R9 prove that by what the stored bodies do.

**What would prove the slice wrong:** with A and B in and C out, a pose of any test machine that differs from `b642663e` beyond the tests' own tolerances. The prototype showed none on 11 machines.

**Verification.** Affected groups per commit, then the full local round once, since this is the shared engine. Chrome with the machines of 131 and 142 parts before any speed is promised to the user.

## Prototype

Worktree `lane-engine-speed`, uncommitted, never to be merged. 2,012 tests of the affected groups ran on it with all three parts, before the rule that a running window ends a verdict was added: 2 failures, one from its own throwaway names and one the 0.008 case that E3b replaces. With that rule added, three of the five groups ran again (884 tests): only the 0.008 case fails, and the 40 balls, the tower and both large machines sleep as before.

*Worth taking over:* `WorkshopPhysicsEngine.Resting.cs` (`Park`, `Thaw`, `DropNamedResting`, `Restore`), `RestingIslands.cs`, `RowWarmStore.Take` and `Restore`, `ContactRowAssembly.Append`, the seed and the return point in `IslandPartition.Partition`, `SpatialIndex.KeptPairs` and `MovesOnStatic`, and the arithmetic of `SpeedShortcuts.QuietSubsteps` and `Moved`.

*To leave:* `SpeedProbe`, `KeptContacts`, every switch, the dictionary of sums.

## Out of scope

Reuse of contacts between parts in motion, rows changed in place, the output of a tick, the exact solve of large heaps, workers, and the resolution of a pose far from the origin.

## Publication receipt, 26 December 2026

`a239828946f2835e01bb6b944fbd4a6024e4fef7`, fast-forward from `975ba16a`. Both independent reviews Pass, SnapshotApproval on that SHA. Full local round on it: 11,028 C# tests and 280 Node tests (268 of the page and its workers, 12 of the tools), 0 failed, 0 skipped; maintainability 0 violations. Pages run 51887329186 built and deployed it, build mark 639338520711744368. The live playtest is running.
