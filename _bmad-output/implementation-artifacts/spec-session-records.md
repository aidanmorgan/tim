---
title: 'The page no longer keeps a record of every tick and every display frame'
type: 'bugfix'
created: '2026-12-25'
status: 'in review'
baseline_revision: 'bed5c2e9'
---

# Session records

**Problem.** The memory of the open page grew for as long as it was played. The playtest lane measured the live build `bed5c2e9` with 33 parts, 9 of them running Motors: 727 MB when opened, 1.5 GB after 5 min 12 s. A phone closes such a page, and the player loses the machine.

**Cause.** The page and each worker keep a diagnostics journal in a list without a limit. Three kinds were recorded all the time: `BalanceTransfer` for every tick that moved electrical energy (a whole committed read, encoded a second time, sent and decoded), and `AnimationSample` and `Presentation` for every display frame, also while the machine stood still. Nothing in the game reads any of them. Command receipts and the authored scene of every Run were also kept for the whole session.

**Change.**

- The three kinds, their record types and their wire forms are deleted, with the interaction telemetry that only the presentation record carried. No requirement or design page asks for them.
- The journal keeps the newest 128 records of each kind (`NewestRecords`), so a kind that repeats does not push out a rare one. The page keeps the newest 128 command receipts by the same store.
- A reader of the observation port gets what is still kept after its cursor, and `dropped`, the count of what is not.
- The authored scene of a recorded Run is kept for as long as that Run's capture can be read.

| Row | Acceptance | Proof |
| --- | --- | --- |
| R1 | A kind that repeats 20,000 times keeps as many records as after 10,000, the newest ones, and a single fault stays readable | `AKindThatRepeatsForHoursKeepsItsNewestRecordsAndPushesOutNoOtherKind` |
| R2 | The reader is told how many records it can no longer have, and one that follows along misses nothing | the same test |
| R3 | After 400 commands the newest receipts are kept, without a gap | `ManyCommandsKeepTheNewestReceipts` |
| R4 | Every machine whose Run can still be read can be read too, and older machines go | `AMachineIsKeptAsLongAsTheRecordOfItsRun` |
| R5 | A display frame leaves no record | `ADisplayFrameLeavesNoRecordBehind` |

All four tests failed before the change; that run was made on branch `play-faults-1` (`707cfbff`), where the change was written, not on this base.

**Memory held after a full collection** (native test host, page and Simulation in one process, each Run 1,200 ticks): with 33 powered parts 17.5 MB before the first Run and 11.9 MB after the sixth Reset; with 131 parts 22.0 MB and 16.6 MB. The cost of the deleted record per tick was, natively, 71 µs to encode and 40 µs to decode with 33 parts, and 361 µs and 75 µs with 133.

**Tests deleted with the behaviour they covered:** `PresentationDiagnosticBindsCadencePulseAndFullWidthTimeWithoutARecordCap`, `TransferDiagnosticsKeepEveryPaidTickAfterLaterCommittedReads`, `TransferObservationsRequireAPhysicalPublication`, `OnlyACommitThatMovesEnergyCarriesABalanceTransfer`, `TelemetryFollowsTheInteractionBodyOrTheLowestSelectedBody` and `ARecoveredTransferPublicationReportsTheLostRecordAndKeepsTheSimulationRunning`. That a lost record is reported and the game goes on is still proved by `ARecoveredWorkerPublicationKeepsDroppedCaptureDetailVisibleWithoutFaultingGameplay`.

**Not in this change.**

- What a tick and a display frame allocate and give back. WebAssembly memory never shrinks, so this garbage also counts on a phone. It has its own follow-up in this lane.
- The memory of an empty bench, 727 MB in the live build.
