---
title: 'The page no longer keeps a record of every tick and every display frame'
type: 'bugfix'
created: '2026-12-25'
status: 'done'
baseline_revision: 'bed5c2e9'
---

# Session records

**Problem.** The memory of the open page grew for as long as it was played. The playtest lane measured the live build `bed5c2e9` with 33 parts, 9 of them running Motors: 727 MB when opened, 1.5 GB after 5 min 12 s. A phone closes such a page, and the player loses the machine.

**Cause.** The page and each worker keep a diagnostics journal in a list without a limit. Three kinds were recorded all the time: `BalanceTransfer` for every tick that moved electrical energy (a whole committed read, encoded a second time, sent and decoded), and `AnimationSample` and `Presentation` for every display frame, also while the machine stood still. Nothing in the game reads any of them. Command receipts and the authored scene of every Run were also kept for the whole session.

**Change.**

- The three kinds, their record types and their wire forms are deleted, with the interaction telemetry that only the presentation record carried. No requirement or design page asks for them.
- The journal keeps the first and the newest 128 records of each kind (`NewestRecords`), and of each site for a fault. One that repeats pushes out neither a rare one nor its own first report, which tells the cause. The page keeps its command receipts by the same store.
- The captures of the newest two Runs are kept whole. A capture is as long as its Run, up to 300 s. In the shipped build it holds the step times only: 36,000 numbers of 8 bytes, 288 KB, whatever the number of parts. The poses are recorded only in a `PLAYTEST` build.
- A reader of the observation port gets what is still kept after its cursor, and `dropped`, the count of what is not.
- The authored scene of a recorded Run goes with that Run's capture.

| Row | Acceptance | Proof |
| --- | --- | --- |
| R1 | A kind that repeats 20,000 times keeps as many records as after 10,000, the newest ones, and a single fault stays readable | `AKindThatRepeatsForHoursKeepsItsNewestRecordsAndPushesOutNoOtherKind` |
| R2 | The reader is told how many records it can no longer have, and one that follows along misses nothing | the same test |
| R3 | After 400 commands the newest receipts are kept, without a gap | `ManyCommandsKeepTheNewestReceipts` |
| R4 | Every machine whose Run can still be read can be read too, and older machines go | `AMachineIsKeptAsLongAsTheRecordOfItsRun` |
| R5 | A display frame leaves no record | `ADisplayFrameLeavesNoRecordBehind` |
| R6 | A fault in every frame pushes out neither its first report nor an earlier fault from another site | `AFaultInEveryFramePushesOutNeitherItsFirstReportNorAnotherSitesFault` |
| R7 | A 300 s Run can be read whole, and older Runs go | `TheLongestRunIsRecordedWholeWhileOlderRunsGo`, `WorkshopTraceTests.CompleteTimingRetainsEveryOriginalSpanAtTheTerminalBarrier` |

R6 and R7 came from the two reviews of the first commit, `89d70004`, which kept 128 captures of one kind and one store for all faults. The four tests of R1 to R5 failed before the change; that run was made on branch `play-faults-1` (`707cfbff`), where the change was written, not on this base.

**Memory held after a full collection** (native test host, page and Simulation in one process, each Run 1,200 ticks): with 33 powered parts 17.5 MB before the first Run and 11.9 MB after the sixth Reset; with 131 parts 22.0 MB and 16.6 MB. While 33 parts stood for ten minutes of display frames, nothing was added after the first quarter; a frame allocates 8.3 KB and gives it back. The cost of the deleted record per tick was, natively, 71 µs to encode and 40 µs to decode with 33 parts, and 361 µs and 75 µs with 133.

**In Chrome** (release bundles, a loaded Mac, the same 33 powered parts loaded from a save, 30 s Runs at 120 ticks a second in both; "after" is the bundle of `89d70004`):

| MB | `bed5c2e9`, loaded | after Run 1 | Run 2 | Run 3 | after, loaded | after Run 1 | Run 2 | Run 3 | Run 5 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Page's process, workers included | 771 | 1,254 | 1,469 | 1,758 | 758 | 938 | 957 | 962 | 945 |
| WebAssembly memory of the page | 256.0 | 442.5 | 531.0 | 723.1 | 256.0 | 256.0 | 256.0 | 256.0 | 256.0 |
| of Simulation | 46.1 | 165.6 | 286.3 | 412.3 | 46.1 | 66.5 | 66.5 | 66.5 | 66.5 |
| of Animation | 38.4 | 66.5 | 66.5 | 66.5 | 38.4 | 66.5 | 66.5 | 66.5 | 66.5 |

**Tests deleted with the behaviour they covered:** `PresentationDiagnosticBindsCadencePulseAndFullWidthTimeWithoutARecordCap`, `TransferDiagnosticsKeepEveryPaidTickAfterLaterCommittedReads`, `TransferObservationsRequireAPhysicalPublication`, `OnlyACommitThatMovesEnergyCarriesABalanceTransfer`, `TelemetryFollowsTheInteractionBodyOrTheLowestSelectedBody` and `ARecoveredTransferPublicationReportsTheLostRecordAndKeepsTheSimulationRunning`. That a lost record is reported and the game goes on is still proved by `ARecoveredWorkerPublicationKeepsDroppedCaptureDetailVisibleWithoutFaultingGameplay`.

**The same machine built by mouse** on the bundle of `89d70004`, 16 Runs in 15 minutes: the process went from 923 MB before the first Run to 1,008 after the second Reset and 1,055 after the last. The live build went from 1,075 to 1,557 MB in two Runs.

**The merged build** (`c042ca82`, this change on main `df125231`).

- Full local round: 10,413 passed, 0 failed, 0 skipped (CuriousContraptions.tests 9,496, BundleElements.Tests 382, E2eRunner.Tests 378, Coverage.Tests 140, WorkerAotGuard.Tests 17). Normal hook 162 of 162.
- Release bundle in desktop Chrome, the 33 powered parts loaded from a save, six Runs in six minutes: 120 ticks a second, 16.7 ms a frame. After a forced JavaScript collection macOS counts 802 MB loaded, then 882, 903, 909, 926, 913 and 926 after Runs 1 to 6, and 916 a minute after the last Reset.
- A Weight tray wired to a Powered gate: the Bowling ball opens the gate, the Basketball beside it does not, and Reset restores the picture. Built by mouse, played twice.
- With fingers at phone size, sideways and upright: a Weight found in the list, placed, Run and Reset. This was desktop Chrome made to act as a phone, not a phone.
- No faults and an empty console in all of them.

**Receipt.** Published as `727a140a17539e793cfbc045e98833c018671c86` on 25 December 2026, run 51654868771. The playtest lane then measured the memory of the live page's process in desktop Chrome. A player's browser is not made to collect its garbage, so the last column is what he has:

| Machine | MB, read after a forced collection | MB, all other readings |
| :-- | :-- | :-- |
| 33 powered parts from a save, six Runs | 795 before Run 1, then 885 to 934 | 901 to 978 from Run 1 on |
| The same machine built by mouse, twelve Runs | 888 before Run 1, then 913 to 963, and 982 at the last reading | 911 to 1,034 from Run 1 on |
| Five parts, standing for ten minutes | 739 at the end, 17 more than at the start; the build before it grew by 208 | 722 at the start, 825 at the end, highest 846 |

- The page's WebAssembly memory stays at 256.0 MB. The simulation worker's goes from 46.1 to 66.5 MB in Run 1 and the animation worker's also reaches 66.5; both then stay. Over the twelve Runs JavaScript accounts for 2 MB of the growth, read after a collection.
- The graphics process holds about 600 MB, without growth.
- Open, cause unknown: the page keeps about 3.5 MB more after each Run, which is not in WebAssembly; over the twelve Runs JavaScript accounts for 2 MB of it. The clock worker did not answer the reading, so it is not ruled out.

**Not in this change.** The memory problem is much smaller, not solved.

- The first Runs. The loaded machine above takes about 100 MB more over Runs 1 and 2 and then stays level through Run 6. The machine built by mouse stood at 871 MB before the first Run and at 967 after the sixteenth, both after a collection; between them nothing was read after a collection, so a growth per Run is not proven. The WebAssembly memories of the two workers account for 31 MB of those 96 and the page's JavaScript for 2; the page's own WebAssembly memory stayed at 256.0 MB. Where the other 63 MB sit is not known.
- The level itself is high, and it is the subject of the next change. Open, owner: lane `play-faults`.
- What a tick and a display frame allocate and give back. WebAssembly memory never shrinks, so this garbage also counts on a phone. It has its own follow-up in this lane.
- The memory of an empty bench, 727 MB in the live build.
