---
title: 'The solver rows last: a contact that comes or goes is added or removed, and nothing is rebuilt (ENGINE-ROWS-IN-PLACE)'
type: 'performance'
created: '2026-12-25'
status: 'done'
baseline_revision: 'start: a2398289; compare and measure: the commit that publishes ENGINE-RESTING-ISLANDS'
context:
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
  - '{project-root}/docs/design/physics-core-and-soa.md'
---

# Engine: rows in place

**Aim.** The user: "Well make it only rebuild once". Today every substep, 480 times a second, empties the row table, fills it again, sorts it, finds the islands and copies every row into two views. After this slice the table is filled by insertion, lasts for the whole Run, and changes only by the rows that appear or go. Motion stays the same.

**Design authority.** [Physics Core](../../docs/design/physics-core-and-soa.md) §4, §5.3 and §5.5. The changed text is in this slice's diff; see "Documents".

**Line numbers** are those of `b9c77a10`, in `CuriousContraptions.Simulation/`, so find the places by name. The rest rule (`IslandSleep.Observe`, `RestWindow`) is not touched here.

## What it needs from ENGINE-RESTING-ISLANDS

| Name | Where | What this slice does with it |
| --- | --- | --- |
| `RestingIslands`, `RestingIsland` | `Rows/RestingIslands.cs` | `Warm` becomes the list of slots set aside. `Release` lets the next emission find them. The constructor takes the table in place of the warm store. One count says that the list of islands changed |
| `ReturnWoken` | the same | Compares the number of rows, not `Count` |
| `StoreSettledIslands` | `WorkshopPhysicsEngine.Resting.cs` | Its last loop walks rows and sets each aside, in place of `Warm.Take`. **Which islands may be stored stays its rule, untouched**, the cut face of another body among them |
| `RowAssembler.Append`, `ContactRowAssembly.Append` | `Rows/` | Used as they are: a returned island's rows go through the same `Add` |
| `IslandPartition.RootOf`, `Partition(..., resting)`, `Push(..., resting)` | `Rows/` | Kept. The order stays: components, sleep rule, return of woken islands, `Sort`, lists |
| `SleepRowWatch.IsContact` | `Rows/SleepRowWatch.cs` | Used as it is |
| `KeepCarriedState`, `DiscardCarriedState` | `WorkshopPhysicsEngine.RowLedger.cs` | The table's keep and discard take the place of the warm store's, before those of `_resting` |

It needs nothing of the rest rule and nothing of the pair search (`SpatialIndex`).

## Order of work

Each step is a commit with the tests passing. The slice is published whole: after step 1 alone the table and the old store both exist.

1. The table (rules 1 to 5), T9 and T10, readers on rows, the test repairs below.
2. Warm values in the slot, keep and discard, stored islands (rules 6, 9, 11), T3, T4, T5, T11. **T3 and T4 first.** Delete `RowWarmStore.cs`.
3. Islands, views, body lookup (rules 7, 8, 10).
4. The ledger's list (rule 12).
5. Documents, the comparison with the engine before, the required checks, the speed measurement.

## Measured on the prototype

How often the set of rows changes against the substep before, over 1,440 substeps, rows of waking islands included:

| Machine | Substeps with a change | Rows joined / left |
| --- | --- | --- |
| 131 powered parts | 911 | 6,195 / 5,317 |
| 142 parts | 31 | 1,428 / 844 |
| 40 balls | 487 | 3,940 / 3,350 |
| 120 falling balls (720 substeps) | 402 | 9,505 / 7,810 |
| Three belts with loads | 254 | 1,217 / 1,126 |
| Fan, windmill, bumper, balloon (3 of each) | 19 | 138 / 60 |
| 33 powered parts | 8 | |
| Stack of 8 | 4 | |
| Cannon; 12 swinging weights on ropes | 1 each | |

A change is common and small, so the table must take a change cheaply. Rebuilding once a tick would not do: rows change inside a tick as often as between two.

Rows and tables, ms a tick, before to after:

| Machine | Native, moving | Native, later | Chrome, moving | Chrome, whole tick moving |
| --- | --- | --- | --- | --- |
| 131 parts | 0.77 to 0.37 | 0.84 to 0.43 | 2.44 to 1.18 | 9.03 to 7.57 |
| 142 parts | 1.01 to 0.54 | 0.37 to 0.22 | 3.28 to 1.32 | 9.48 to 7.37 |
| 40 balls | 0.11 to 0.07 | 0.85 to 0.38 | | |
| 120 balls | 1.04 to 0.51 | 3.60 to 1.37 | | |
| Three belts | 0.13 to 0.07 | 0.12 to 0.06 | | |

Medians, turns in the order A B B A. Native: equal ticks, load 30 to 69. Chrome: load 20 to 46, equal time and not equal ticks (this favours the new form slightly), and built before the friction repair of rule 6. On all ten recorded machines the farthest any body was apart from today's result, in any tick, was 0 m.

**Seen later in Chrome profiles of the simulation worker** (26 December 2026; one profile each, so a guide), ms of a tick of 15 to 16:

| | 133 powered parts | 142 parts | Rule |
| --- | --- | --- | --- |
| `Blocks.Heads`: `MatchBlock`, `CopyFrom`, `Blocks.Add` in `Rows/RowWarmStore.cs` | 0.25 | 0.75 | 11 |
| `_payers` and the `SortedDictionary` in `Rows/LedgerProvision.cs` | about 0.1 together | not given | 12 |

The first line is **not a further gain**: the saving is already in the table above. The second would be new.

The slice gives nothing to a machine asleep. It gives little to a heap of balls, whose cost lies in the solver.

## Design

One path. There is no "rebuild instead", no switch and no comparison mode. Building from nothing is inserting into an empty table by the same code.

**1. A row has a slot; the order is separate.** A row keeps its slot, and with it its columns and warm values, while it is emitted. `Order` is a list of slot numbers in the canonical row order.

**2. Emission.** `RowTable.Clear` becomes the beginning of a substep's emission. `Add` looks first at the row that followed in the last substep's emission; the same key costs one comparison. Otherwise it asks a dictionary from key to slot. A key found nowhere is inserted. A row not emitted by the time of `Sort` retires. A key added twice in one substep is refused with the key named. The production callers of `Add` stay as they are.

**3. Order.** `Sort` removes the rows that left and merges the sorted new ones in one pass. It does nothing when the set is the same. It may be called more than once in a substep, as now: after assembly, after finite-work rows and after the return of woken islands. A row whose bodies change, with the same key, takes a new place.

**4. Readers walk the rows, not the slots.** Every reader walks `table.Rows`, the slots in today's emission order, or `Order`. So a freed slot is never read, and every sum of floats is made in today's order. This is why results do not change. `Count` as "number of rows" goes; the public size is the number of rows, and the slot count is a separate name that only sizes arrays.

**5. Which columns are written when.** At insertion: key, warm key, bodies. At every emission: every other column, so that no value can outlive its cause. (The prototype left some conditional columns as they were.)

**6. Warm values live in the slot, and a block's live on its first row.** Held or not, activity, bound side and impulse stay with the row. A friction or rolling block has up to three rows. Its impulses (up to three), its normal total and its normal are stored on its **head**, the row with `RowIndex` 0. The blocks of a pair are linked. A block takes the values of the last substep's block of that pair whose normal agrees best, at least 0.99 (Physics Core §5.6). When two agree equally well, the one that came earlier in the last canonical order wins, as today.

> **The trap.** On a driven face the twist row (`RowIndex` 2) acts on fewer bodies than the two slip rows. The canonical order sorts by bodies first, so the twist row comes **first** in its block. A block must therefore be known by its row 0, never by the first of its rows met in `Order`. The prototype had this wrong: a box half on a belt and half beside it was carried 0.76 m where it should stay. The nine machines compared by then did not show it; an existing test did. T11 guards it.

A retired row's values are gone at the end of its substep: a source that pauses for one substep starts cold, as today.

**7. Islands.** The components are found again, by the same union-find, when the set of rows, the bodies or the stored islands changed. The lists of islands are made again when also the sleepers changed. Joining in place or a delayed split is not needed: this stage costs 0.04 to 0.08 ms in Chrome.

**8. One view for Push and Relax.** Each island has its view, written by index. Relax takes the same view and replaces its targets only: both passes start from the same velocities, impulses and activity. PostBounce and Kick build their own, for other sets of rows.

**9. Row watch.** `SleepRowWatch` keeps a row's compared values by slot. A row that joined, left or changed names its bodies, as today. A new engine counts every row as added, as today.

**10. Body lookup.** `RowBodyTable.IndexOf` reads a map from handle to index instead of searching.

**11. No keyed lookup for a row that stayed.** `Blocks.Heads`, a dictionary with the key (pair, `RowFamily`), was asked and refilled for every friction and rolling block in every substep, and copied each tick. With warm values in the slot (rule 6) it is unnecessary and goes, with all of `RowWarmStore.cs`. Two things must not bring it back:
- *The blocks of a pair* form a ring by slot number: each head holds the slot of the pair's next head of its family, or its own when it is alone. Matching walks the ring from the asking block, so it needs no table. Its order does not matter, because the last canonical place settles a tie.
- *A block that joins* must find its ring. That one lookup, by pair and family, is made only when a block joins or leaves.

Both remaining dictionaries, from row key to slot (rule 2) and from pair and family to a ring, have an enum in their key. Each has its own comparer class, with `Equals` and `GetHashCode` written out over the fields. The default comparer reaches the enum through `EnumEqualityComparer`, whose shared form the compiler for the browser left out in the report of 20 October 2026.

**12. The ledger's lanes are a flat list.** `Rows/LedgerProvision.cs` is changed by itself, as the last code commit of the slice:
- `_lanes`, a `SortedDictionary` of (drive, source), becomes a list of (drive, source, grant) kept in that order; `Grant` places a new lane or replaces the grant of an existing one, as today. `_order` goes.
- `_payers` goes. `Open` adds the stores first and then the lanes in order, so lane `i` has payer `stores + i`.
- `Assign` finds a drive's first lane by halving and walks on from there, instead of all lanes for each drive row. `Payer` uses the same search.

The payers and their order stay the same, so every debit does. `LedgerProvisionTests` and the existing supply Runs pass unchanged.

### What is kept and what is written new

| | From substep to substep | Copied at commit, copied back at a discard |
| --- | --- | --- |
| Slot of a row, its order key, warm key and bodies | Kept while the row is emitted or set aside | No. A discard frees the slots inserted in the tick and gives the retired rows their keys back |
| `SlotState` | Kept | Yes |
| Warm values of a row: held or not, activity, bound side, impulse. Of a block, on its head: up to three impulses, normal total, normal, last canonical place | Kept; written once, after Kick | Yes |
| The ring of a pair's blocks | Kept; changed only when a block joins or leaves | No. Joined and left again with the rows |
| `Order` | Kept; merged when the set changes | No. Made from the next emission |
| Emission list | The last one is kept to compare with the new one | Yes |
| Components, island lists | Kept while rows, bodies, stored islands and sleepers are the same | No. A discard counts as a change of the set |
| Row watch values | Kept by slot | Yes |
| Every other column, the entries, the normal rows and shares, the ledger consumers | **Written new at every emission** | No |
| Views | Written new for Push; Relax changes the targets; both read them in the same substep only | No |

The warm key stays: `CaptureReactions` and the ledger's shortfall records read it. Only its use as a dictionary key ends.

### What each change to a pair does

A pair of colliders has contact normal rows (one a feature), friction and rolling blocks (one a patch), and perhaps release rows. "Joins" and "retires" are those of rules 2 and 3.

| Change | Its rows | Its warm values |
| --- | --- | --- |
| Nothing changes | Keep their slots. Every number is written again (rule 5) | The row's own; the block's by its normal |
| The pair appears | All join, `Free` to `Live` | None: cold start |
| A contact point appears or goes | Its normal row joins or retires; the others keep their slots. The block's list of normal rows is written new | The others keep theirs. The block keeps its normal total of the last substep |
| A point keeps its place but its feature changes | A new key: one row retires, one joins | The new row starts cold, as today |
| A patch gets another number, or one patch becomes two | Its rows join or retire by key | **From the pair's block with the best agreeing normal, also one that retires in this very substep.** Each old block warms at most one new one |
| A patch turns by more than the 0.99 allows | Keeps its slots | Cold start, unless another old block of the pair agrees |
| The twist row comes or goes, or acts on other bodies | It joins or retires; with other bodies but the same key it takes a new place | Stays with the head |
| The pair separates | All retire: `Live` to `Retired` | Gone after this substep's commit. A pair that parts for one substep starts cold |
| A tick is discarded | Those that joined are freed, those that retired come back | As at the last commit |
| The island is stored | `Live` to `Parked`, slots kept; out of `Order` | Kept, untouched |
| The island wakes | `Parked` to `Live`. Its points are emitted again. A row not emitted retires | Kept for each row found again |

So a retired block must stay in the ring until the warm values of the substep are committed. `Sort` marks it; the end of the substep takes its key and its place in the ring; the commit of the tick frees its slot. These are three moments, in this order.

A joint, rope, drive or work row follows the same rules by its own key. There is no rule for a kind of row, and none for a part.

### `SlotState`

`internal enum SlotState : byte`, in `Rows/`:

| Member | Meaning | Leaves it by |
| --- | --- | --- |
| `Free` | No row. In the free list | A row joins: `Live` |
| `Live` | Emitted in this substep, or in the last one until `Sort` has run | Not emitted: `Retired`. Island stored: `Parked` |
| `Retired` | Left in this tick. No reader sees it; the slot waits | Tick committed: `Free`. Discarded: its state at the last commit. The same key emitted again before the substep ends: `Live` |
| `Parked` | A contact row of a stored island | Island released: `Live`. Discarded: its state at the last commit |

Its wire role is `NoRecord` (`CuriousContraptions.tests/WireEnumMirrorTests.Roles.cs`). That role holds only while nothing converts the enum to or from a number. It crosses no worker, so it needs no schema and no TypeScript.

### Names

The solver's names may hold no word of a part's id (`WorkshopPhysicsLawTests.TheShippedSolverNamesNoElement`). `Hold` is one, from the Hold timer; `Clock` and `Switch` are others.

| Prototype | Name to use |
| --- | --- |
| `SubstepPasses.Hold` | **`KeepImpulses`** |
| `SubstepPasses.ApplyHeld` | `ApplyWarm`, the name of what it replaces |
| `RowTable.Count` | `RowCount` for rows, `SlotCount` for the size of the slot arrays |

### The hard cases

| Case | Rule |
| --- | --- |
| Discarded tick | The set of rows needs no copy: the next emission corrects it. At commit only flat columns are copied: slot states, warm values, watched values, the emission list. A discard copies them back, removes what the tick inserted, brings back what it retired, and the order is made from the next emission |
| A freed slot | It is used again only after the tick in which its row left was committed. Otherwise a discard would find another row there |
| Stored island | Its contact rows stay in their slots, set aside: no reader and no order sees them. `Release` lets the next emission find them; a row whose contact is not found again retires. Nothing is taken out or put back |
| Reset, new Run | A new engine with an empty table, as now. Nothing is carried over |
| Order of placement | Slot numbers depend on history, so nothing may read them as an order. The canonical key alone decides order |
| Growth | Every slot column grows in one place. The columns of a slot, the order and the warm values keep their contents |
| A row on many bodies | Every slot has the same number of places for bodies; the number grows for all slots when a row needs more, with the contents kept (T12). A Run never throws for it |
| Finite-work and contact releases | Ordinary rows, added by the same `Add`, present for as many substeps as they are emitted |
| A body added or removed, a changed mass | Not possible inside a Run without a new body table; the handles are compared before islands are reused |

### Constants of a Run

Inverse masses, material pairs and `TorqueScale` stay where they are. The whole Bodies stage is 0.13 ms in Chrome, and `TorqueScale` depends on collider sizes that change in a Run. Keeping it needs its own notice of a changed shape. That belongs to the slice of repeated reads (X1), with a measurement.

Out of scope as well: keeping contacts (they are searched each substep), joint rows of stored islands (X3), and a kernel that reads the table without a view.

## Deleted

- `Rows/RowWarmStore.cs` whole: `RowWarmStore`, `WarmStates`, `Blocks`, with `Take`, `Return`, `Keep` and `Discard`; `SubstepPasses.Warm`; `RestingIsland.Warm`.
- In `LedgerProvision`: `_lanes` as a `SortedDictionary`, `_payers`, `_order`.
- `ShapeEpochStart`, `ShapeEpochCount`, `ShapeEpochs`, `Epochs`, `AddShapeEpoch` of `RowTable`. Nothing calls `AddShapeEpoch`.
- In `SleepRowWatch`: the three records and their dictionaries.
- `CoSolveEntries` and the repeated building of co-solve keys; the full sort of `RowTable.Sort`.
- The binary search in `RowBodyTable.IndexOf`; `BuildView` for Push and Relax. It stays for PostBounce and Kick.

## Documents

In `docs/design/physics-core-and-soa.md`:
- §4 step 1 and §5.5: rows last in slots; assembly emits, a missing row leaves, a new one is merged into the canonical order.
- §5.3, life of an island: its contact rows are set aside in the table instead of "their warm states leave the working tables".
- §5.5 `warmKey` and §5.6 item 3: decided by the coordinator, a `shapeEpoch` is not stored with a row. The one writer of a `ShapeDelta` drops the warm values of every row on that collider, contact normals, friction and rolling alike, so stale warm state can never act. That feature does not exist yet, so this slice writes no code for it.

In `docs/design/architecture-and-isolation.md`:
- Layer L5: "warm start by warm key" reads the row's own slot.
- "Shape, mass and material change travel through one channel" says that the epoch is part of every warm key: corrected as above. Its sentence about mass stays.

## Tests

No assertion of time and none of bytes. T1 and T8 read two counts of `SolverDiagnostics`, rows joined and rows left in a substep, beside its candidate pairs.

| Row | Case | Expected | Control, and the failure it excludes |
| --- | --- | --- | --- |
| T1 | A box stands awake on the floor beside a powered hinge that turns freely | After it has landed, 0 rows join and 0 leave in every substep of a second | A second box that lands makes rows join. **The guard against a return of rebuilding** |
| T2 | The existing Runs of contacts, joints, ropes, drives, jets, gas, releases and sleep | Pass unchanged | Their own controls |
| T3 | A tick in which a ball lands and another leaves the floor is discarded and run again | Every body as in a Run without the discard, within the Untouched Motion bound | The discarded try really had joined and left rows. Excludes a row lost or doubled by a retry |
| T4 | A row leaves and another joins in one discarded tick; then the same with a committed tick | After the discard the returned row has its own warm side, not the newcomer's. After the commit the slot may serve again: the slot count does not grow over 100 such ticks | Excludes a slot used too early, and a table that grows for ever |
| T5 | A sleeping stack is stored, a ball wakes it, in a kept and in a discarded tick | The stack does not jump: no body faster than the ball's push explains, and it sleeps again | Without the ball it stays asleep. Excludes rows set aside and then lost |
| T6 | Reset in the middle of a Run with contacts, then Run | The same goals and events in the same order as the first Run | The first Run had them. Excludes a warm value carried into a new Run |
| T7 | The same machine placed in two orders | The same outcome within the existing placement bounds | Excludes a slot number read as an order |
| T8 | 120 balls dropped: the table grows while rows live | No ball passes the floor or another ball; rows joined less rows left equals the rows present | One ball alone. Excludes values lost in growth |
| T9 | A built table, by the kernel's test interface: rows in two emission orders, one row whose bodies change, one key added twice | `Order` is the canonical order each time; the second `Add` is refused with the key named | Excludes a merge that leaves a row in its old place |
| T10 | A row that had a budget, a restitution or a friction coefficient is emitted without it, under the same key | The solve shows no trace of the earlier value | The row with the value acts. Excludes rule 5 broken |
| T11 | A box half on a driven face and half on an ordinary one beside it. Exists: `DrivenSurfaceBindingTests.AdjacentOrdinaryFaceDoesNotAcquireItsNeighboursDrive`, `x = 0` | It stays within 0.05 m | On the driven half it is carried. Excludes rule 6's trap, which carried it 0.76 m |
| T12 | A built table: one row acts on 9 bodies while others keep their slots | The row stands in the canonical order; the other rows keep their bodies, places and warm values | The same table without that row. Excludes a Run stopped by a row with many bodies |

The table "What each change to a pair does" is covered by T3 and T4 (appears, separates, discard), T5 (stored, woken), T11 (twist row) and `SubstepPassesTests` (features, patches, normals).

Rule 11 needs no test of its own: T3, T4 and T11 and the existing `SubstepPassesTests` cover which block a block is warmed by. One profile in Chrome at the slice's close shows whether a dictionary or a comparer still appears among the worker's costs. It is a finding to report, not an acceptance.

### Existing tests that change, and why

| Test | Why | Form |
| --- | --- | --- |
| `FrictionBoundTests.AFrictionPatchExceedsMuTimes...`, `RestitutionPassTests.AStruckGroupKeepsItsMomentum...` | `RowCapture` copied only the public fields of a table, so the copy had no rows | The tables offer a copy for the test interface that carries rows, order and warm values. The copy by reflection is deleted. Rows are walked, not slots |
| `ContactWorkKickTests.AReleaseWhoseContactCarriedNoImpulse...` | Counted slots, among them rows that had left | Walks rows |
| `RestingIslandTests.AMachineAtRestCostsNoContactWork...` | Counted the contact rows set aside | Walks rows |
| `IslandSleepTests.ADeclaredRowKeepsItsIslandAwake...` | Never called `Sort`, which ends an emission | Calls `Sort` after the rows |
| `IslandSleepWakeRuleTests.ARowWhoseStoreStops...` | The same | Calls `Sort`; one table for the three substeps |
| `RowSourceIntakeTests.ARowSourcesWarmState...` | A new table each substep, and it read the warm store that is deleted | One table for all substeps, with `Clear` before each; the row's side is read from the table |
| `RowAssemblyTests.ASecondEntryForABodyIsAddedToItsOneEntry` | Never called `Sort` | Calls `Sort` |
| `RowAssemblyTests.GuardG6...` | Two hand-built rows had one key and differed only in bodies. No engine row does | The two rows have their own keys |
| `SubstepPassesTests.ABoxWhoseClippedFeaturesAlternate...` and the other Runs of two substeps | Walked slots; a new table each substep, which now starts cold | Walks rows; one table with `Clear` before each substep |
| `CarriedStateRollbackTests.TheWarmStoreKeepsACommittedTickAndRollsBackADiscardedOne` (kept built by ruling of 17 December 2026) | Its subject is deleted | Its cases become T4's, on the table's own keep and discard |

Every other reader of `table.Count` in the tests was read once and moved to rows.

### Comparison with the engine before

Once, by the implementer, outside the tree: the ten recorded machines, one of them with belts, every body in every tick, against the baseline commit. Expected 0 m, as the prototype gave. A difference is not a failure in itself: name its cause, and show that outcomes and resting stay the same. The comparison does not replace the full test round: nine machines at 0 m had missed the belt defect.

## Speed measurement

Once, at the slice's close, by the implementer, **outside the tests**: no test asserts a time. A is the baseline commit, B is the slice, each built in its own folder with the same settings. B holds one path, so A and B are two builds and not a switch.

| Machine | Save | Part count |
| --- | --- | --- |
| 33 parts | `powered33.save` | 33 |
| 131 parts | `powered133.save` | 131 |
| 142 parts | `standing150.save` | 142 |

The names of the other two saves are not their counts.

- **Order:** A B B A, five times, so ten turns of each. One turn of each before them is not counted.
- **Calm Mac:** no build, test or other lane at work. Write the load average before and after each turn. If it was not calm, say so beside the number.
- **Native:** equal ticks, 480 a turn, ticks 5 to 119 as "moving" and 120 to 479 as "later". Process time, not wall time. The whole tick needs no timer in the engine. A split into stages needs one in both builds; it stays out of the commit.
- **Chrome:** the worker's milliseconds a tick, and **equal ticks this time**, not equal time. The published build of each side, one tab in front.
- **Report** medians and the spread of the ten turns, before and after, for each machine and phase.

| Expected | Reading |
| --- | --- |
| 131 and 142 parts: rows and tables cost about half | As in "Measured on the prototype" above |
| 33 parts: a small gain or none | Never timed before. Its row set changed in 8 of 1,440 substeps |
| No machine is slower in the whole tick | If a median of B lies above that of A by more than the spread, find the cause before publishing |

## Required checks

Each is done and its result written down before the slice is accepted. The prototype left them open.

**C1. The 88 bytes.** `PostCollectionAllocationTests.ATickAndItsCandidateCheckAllocateNoMoreRightAfterAFullCollection` asks that a tick allocates the same with and without a full collection before it. On the prototype the steady tick took 2,112 bytes and the one after the collection 2,024, in 9 of 9 runs, with today's rows and with the new ones, but always in the prototype's build. The cause is not known.
1. On the baseline, in a clean checkout with a full build, run the class alone five times.
2. The same with the slice.

| Baseline | Slice | Then |
| --- | --- | --- |
| Passes | Passes | It came from the prototype's build. Done |
| Passes | Fails | The slice causes it. Find the allocation and repair it |
| Fails | Fails | Not this slice's. Tell the coordinator at once; it is still a confirmed fault and needs its repair |

The two numbers stay equal in the test. Do not give it a tolerance.

**C2. The 89 tests without setup.** They did not judge the prototype, so they must judge the slice.
- 74 `WorkshopWireBuildTests` need `DOTNET_HOST_PATH="$DOTNET_ROOT/dotnet"`. They take more than 290 s on a loaded Mac; they run by themselves first.
- 15 need the five compiler logs and `CSHARP_STATIC_GATE_BINLOGS`: 11 `CSharpStaticGateTests`, 3 `WireEnumMirrorTests`, 1 float guard. The commands are in [the delivery workflow](../../docs/delivery-workflow.md#local-test-authority). The logs come from the slice's final source.

**C3. The three guards that refused the prototype** pass with no new exception in them, apart from the one line for `SlotState`: wire roles, no `double` in `Rows/`, element names.

**C4. `HalfPrecisionGuardTests`** passes.

**C5. `RowKernelDiagnosticsTests`** runs to its end, all methods, on baseline and slice. `R2sCandidatePairs...` takes more than 290 s with today's solver, so it gets a longer limit, not a filter.

**C6. The full round,** once at the end: 0 failed, 0 skipped.

## Follow-ups, not part of this slice

Two further cuts that lasting rows make possible. **Both savings are estimates, not measurements:** 4 to 5 million instructions a tick each, on the settled heap of 120 balls. Measure each by itself before it becomes a slice.

1. **Do not write a row's unchanged fields again.** Emitting the friction and rolling rows of one touching pair costs about 5,800 instructions, also when nothing about the pair changed. *This goes against rule 5.* It needs another proof of the same thing: the emission names what it wrote, and T10 holds for each column.
2. **Keep the solver's view while the row set is unchanged.** When no row joined or left and no island changed, only the numbers in the view change. It needs one clear sign that the set changed, read in one place.

## Risks

- **A value that outlives its cause.** The table no longer starts empty, so a column that nobody writes keeps an old value. Rule 5 and T10.
- **A block known by the wrong row.** Rule 6 and T11.
- **A new reader that walks slots.** The row count and the slot count have clearly different names.
- **Two rows with one key.** The refusal of rule 2 would stop a Run, so the full round must show that no machine reaches it.

## Publication receipt, 30 December 2026

`40e3c7bcd10711f652ba8d0721422fb44dbe2b7e`, fast-forward from `89b3c0b7`, pushed on 30 December 2026 with the approval of both reviewers. Full local round: 11,103 C# and 292 Node, 0 failed, 0 skipped. Played in Chrome before the push: machines of 33, 131 and 142 parts, the Balloon, the Fan and seven more scenes; every Reset exact, and 0 pictures drawn at rest. Pages run 52667949967 deployed it; live since 11:23 with build mark 639341977048648897. The live playtest is running.

## Run log

- **26 December 2026, step 1.** The table, the readers on rows and the test repairs. The hash of a row key leaves out the row's family, because a `NoRecord` enum may not be converted to a number (`WireEnumMirrorTests`); equality compares it. That is the form of rule 11's "written out over the fields" here.
- **26 December 2026, step 2.** Warm values in the slots, keep and discard, stored islands; `RowWarmStore.cs` is gone. T1, T3, T4, T5, T8 and T12's warm values are new tests. T6, T7 and T11 are covered by existing ones: `DeviceDiscardRetryTests` (its reset phase and its reversed order) and `DrivenSurfaceBindingTests`. Added to the design: a row whose bodies changed in a tick remembers the ones it had, so a discard restores them.
- **26 December 2026, step 3.** The islands are kept while the rows, the bodies and the stored islands stay; each island has one view for Push and Relax; the body lookup reads a map. One `BuildView`, written by index, serves every pass that makes a view, so there is no second way to make one; Relax only takes new targets. `Ordering.Search` had no other caller and is deleted with its test; `RowTableTests.ABodyIsFoundWhereItStandsNowAndAnAbsentOneNowhere` tests the lookup that took its place.
- **26 December 2026, step 4.** The ledger's lanes are one flat list in payer order. `LedgerProvisionTests` is unchanged.
- **26 December 2026, C1.** Baseline and slice failed alike: the class alone, 5 of 5 runs each, 2,112 bytes against 2,024. So the slice does not cause it. The cause is the test's scene, not a collection: the still sphere falls asleep in tick 61, and tick 62, the "steady" one, is the first of the process that begins with a body set aside. `RestingIslands.BeginTick` compares that body, and the first use of the runtime's default comparer for `SimBody` allocates 88 bytes, once in a process. In a whole test run an earlier test has paid them. The comparer used once beforehand costs exactly 88 bytes, and tick 62 then takes 2,024. The test now runs until the still sphere has begun a tick asleep, and then measures; the two numbers stay equal without a tolerance. Alone it passes in 5 of 5 runs. What makes the 2,024 bytes is in [deferred work](deferred-work.md) for `ENGINE-TICK-ALLOCATION`.
- **26 December 2026, comparison with the engine before** (a2398289 against 238bda28). Ten machines, 1,440 ticks each and 480 for the 120 balls: 131, 142 and 33 parts, 40 and 120 balls, three belts, three fans with windmill, bumper and balloon, a stack of eight, a cannon, twelve weights on ropes. In every tick every body stands in the same place (0 m), turns at the same rate (0 rad/s) and sleeps or wakes alike.
- **26 December 2026, speed, native** (a2398289 is A, 238bda28 is B). Milliseconds of processor time a tick, median of A > median of B, then the median of B/A inside each block of A B B A. The Mac was not calm: other lanes built and tested beside it. Three blocks at load 9 to 17, not the five that the plan asks for:

  | | Table, moving | Table, later | Whole tick, moving | Whole tick, later |
  | --- | --- | --- | --- | --- |
  | 33 parts | 0.071 > 0.036, 0.52 | 0.084 > 0.041, 0.49 | 0.619 > 0.578, 1.00 | 0.571 > 0.503, 0.89 |
  | 131 parts | 0.361 > 0.185, 0.51 | 0.390 > 0.212, 0.56 | 2.989 > 2.498, 0.86 | 3.372 > 3.243, 0.96 |
  | 142 parts | 0.541 > 0.263, 0.50 | 0.138 > 0.079, 0.60 | 4.563 > 4.074, 0.89 | 1.776 > 1.713, 1.00 |

  Five earlier blocks at load 17 to 33 gave the same for the table with 131 and 142 parts (0.48 to 0.57) and 0.75 to 0.89 for their whole tick. There the 33 parts were slower while moving (2.205 > 3.489): that machine ran first in its process, so the runtime was still compiling. Timed last, as in the table, or with tiered compilation off (0.386 > 0.337, 0.87), it is not slower. The solver itself costs the same on both sides.
- **26 December 2026, speed, Chrome.** Published builds of a2398289 (A) and 0cbdac4e (B), equal ticks, one tab in front, three blocks of A B B A at load 7 to 21. Milliseconds a tick in which the physics worker is busy, median of six turns (spread), then the median of B/A:

  | | Moving | Later |
  | --- | --- | --- |
  | 33 parts | 1.99 (1.92 to 2.49) > 1.72 (1.51 to 2.47), 0.86 | 1.82 (1.76 to 2.21) > 1.62 (1.39 to 2.05), 0.85 |
  | 131 parts | 6.73 (6.29 to 8.47) > 5.64 (5.50 to 6.03), 0.79 | 8.56 (7.56 to 9.81) > 7.07 (6.75 to 7.16), 0.80 |
  | 142 parts | 8.38 (8.26 to 8.50) > 6.69 (6.56 to 7.82), 0.81 | 3.21 (3.02 to 3.71) > 2.81 (2.73 to 3.43), 0.89 |

  Of the 18 ratios (three machines, two phases, three blocks) one shows no gain: the 33 parts, later, in the third block (1.02, load 16 to 21).
