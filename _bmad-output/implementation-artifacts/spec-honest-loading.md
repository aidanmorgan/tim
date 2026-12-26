---
title: 'A build is downloaded once, and the loading screen counts what travels (HONEST-LOADING)'
type: 'performance'
created: '2026-12-26'
status: 'done'
baseline_revision: 'c544679f'
context:
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/docs/design/worker-transport-and-lifecycle.md'
---

# A build is downloaded once, and the loading screen counts what travels

**Aim.** A player who has opened a build does not download it again, and the numbers on the loading screen are the bytes that travel.

**Cause.**

1. *Return visits.* The isolation worker asked the site for every file at every visit whether it had changed. GitHub Pages' servers hold one file with different write times, and the answer goes by them. For the build `2715d877`, asked with the mark `6b2e7dec`, the site sent `godot.wasm` in full, 22,451,753 bytes; asked with `6b2e7de8`, it answered "not changed" and sent nothing.
2. *First visits.* The page began to fetch `godot.wasm` early and then reloaded itself for isolation. In three of three visits the browser threw away what had arrived, 8.8 to 13.9 MB, and fetched the file again.
3. *The numbers.* The loading screen counted unpacked bytes, 93 MB, while 24 MB of these files travel, and it said "Downloading" when nothing travelled.

**Changes.**

1. *A folder for each build.* The publish puts a build's files in `build-<mark>/`. Beside it stay `index.html`, `404.html` and `workshop-isolation-worker.js`; the worker must, because it serves only its own folder and those below. The page names the folder as its base address.
2. *The browser's own store.* For a file of a build's folder the isolation worker looks in the store first (`only-if-cached`) and otherwise asks the site (`no-cache`). It never uses `force-cache`, which would also keep a "not found". The files beside the folder are asked for each time.
3. *The numbers.* The isolation worker tells the page each file's packed size and whether it came from the store. The page shows the engine's share of the packed total of the files that travel, and "Loading the game" when nothing travels. It shows no amounts when the site does not name a length. The page counts only what travels to itself. A second tab that waits for the download of the first says "Loading the game", and after five seconds without an answer that it waits for the other tab. The simulation's stage says "Getting the simulation ready", with the number of its files so far, whether they travel or not: the isolation worker does not know whose files they are. At a first visit about 16 of the 43.55 MB travel then.
4. *No early fetches* before the planned reload. The reload itself stays: Pages lets nobody set the headers that isolation needs, so the worker must answer the page.
5. *Deployments.* One script, `workshop-start.ts`, decides what follows a failed start. The publish writes it into the page, so a page whose folder is gone still has it. It shows the reason with the Reload button, asks the site for its present page without a time limit, and starts again once with a new build; if a file is then still missing, the player is asked to wait and reload. A page that shows the site's own mark can still be an old one, from the site's caches; when its files are missing it names both a new version on its way and the connection. That advice follows the kind of the failure (`FileFailure`), set where a file is loaded, and not the words of the browser. A refusal of memory, which the loaders report as a `RangeError`, has a reason of its own (`MemoryFailure`). When the browser refuses its storage, the page never reloads by itself but asks the player to. A complete start is no longer thrown away for a newer build. A running game that stops says when a new version has been published, and never reloads by itself.
6. *No packed copies.* The publish no longer writes `.br` and `.gz` files. Pages answers with its own packing (`Content-Encoding: gzip`, 22,451,753 bytes, where our `godot.wasm.gz` has 22,975,609) and never sends ours.
7. *The check of the workers* looks at the folder that ships, after it is put together, and no longer at the bundle it is copied from.

**Why a folder and not a mark behind the address.** Pages ignores what follows a `?`. While a deployment spreads, a server with the old build would send its old file, and the browser would keep it as the new one. For a folder it answers "not found".

**Why no earlier build is kept.** It would double the site. An open page has loaded its files, and the store usually still has them for a worker that starts again.

**Removed.** `MarkPublishedBuild`, the fetch hints in `index.html`, the question for a newer build after a complete start, and the check of packed copies in `tools/WorkerAotGuard`.

**Acceptance.**

| | A player sees | Proof |
| --- | --- | --- |
| H1 | A return visit receives only the page and the isolation worker, checked for every file of the build, from a site whose servers disagree about write times | Chrome, three visits; `isolation-worker.test.ts` |
| H2 | A first visit receives no large file twice | Chrome, three visits |
| H3 | The last number on the loading screen is within 5 percent of the bytes received for the two files that it counts | Chrome, three visits; `workshop-bootstrap.test.ts` |
| H4 | "Loading the game", and no amounts, when nothing travels | `workshop-bootstrap.test.ts` |
| H5 | A page of an earlier build starts the new one by itself, once; if files are still missing, it asks for a minute's patience | Chrome; `workshop-bootstrap.test.ts` |
| H6 | A running game that stops after a deployment says that a new version is there and offers the reload | Chrome; `workshop-bootstrap.test.ts` |
| H7 | A site that is not exactly one build is not published | `ArtifactTests.cs`; `pages.yml` |
| H8 | Every way out of a failed start is a reload or a visible reason with a button: also when storage is refused or full, or the site does not answer | `workshop-bootstrap.test.ts`; `workshop-isolation.test.ts`; Chrome |
| H9 | At a first visit a second tab counts no bytes that do not travel to it, and explains why it waits | `workshop-bootstrap.test.ts`; Chrome |
| H10 | A repeated publish leaves one build's folder, beside the three fixed files, and the page names it | `PublishedSiteTests.cs` |

**Measured** on 26 December 2026 in Chrome with a local release build. The site was a stand-in for Pages on the same Mac: packed answers, a different mark in each, files stale after a second. Load 37 to 54, on the build after both reviews; the opening times are of the build before them.

- *Return visits:* 0.02 MB in each of three, only `index.html` and the isolation worker, each asked for twice. Every file of the build came from the store.
- *First visits:* 43.55 MB in each of three. No large file came twice. One script of 6 KB, `committed-read-slot.js`, was asked for twice in two of the visits: both workers import it at almost the same moment. That is harmless. No large file runs this risk, because each worker has its own files in its own folder. The screen ended at "27 of 27 MB", and the two files that it counts were 27.38 MB. The stand-in packs less tightly than Pages.
- *Opening time*, taken in turn with the build before, four openings each at load 22 to 27: 5.4 s on average for both when the browser holds nothing. The openings with the files in the store were too uneven to compare. The local site needs no time to send, so this shows only that dropping the early fetches costs nothing here.
- *Starts that meet trouble:* with storage refused, the page showed its reason and played after the button. While the site was silent for 12 s, the page showed the reason and the button, and then played by itself. With the folder missing on the site it asked for a minute's patience. An old page from the site's cache named both causes.
- *Two tabs at a first visit*, on the build after the last repair, load 20 to 26: the second said "Loading the game" and then that it may be waiting for another tab, while the large files travelled once. When the first tab was closed in the middle, the second downloaded `godot.wasm` itself, with amounts, and played.
- *Files that do not arrive*, on the same build, with an old mark: the manifest, `godot.wasm`, `godot.pck`, a script of the page and one of the simulation missing, and `godot.wasm` and the simulation's runtime cut in the middle. Each showed its reason, both causes and the button.
- *Size:* the bundle no longer holds packed copies, 88 MB on this disk; the published folder has 140 MB.

**Merge with main** on 26 December 2026, onto `4d9950c7` (ENGINE-ONE-TICK, the placement cues, the memory repair). Main had removed every clock exchange between the workers, and with it the files that this lane had changed for a refused clock (`clock-master.ts`, `native-clock.ts`) and the loading stage "Matching the clocks". That stage, and this lane's tests of a refused clock and of the stage, are gone with their behaviour. The conflicts were in the scripts of the page and the workers, their tests and build list, `ElementIsolation.cs` and the transport design; none was in C# of the game or in a wire schema. The full test round was replaced by the affected classes, the Node tests and a Chrome replay, on the owner's word of 24 December 2026 about testing in proportion. The last full round is the one on `c2dc6485`: 10,027 game tests, 0 failed, 0 skipped ([record](spec-lesson-goal-hotfix.md#9-a-part-stands-where-the-player-points)). After it came the memory repair, with 4,212 affected game tests of its own on `4d9950c7`, 0 failed and 0 skipped, and this lane.

<a id="tabs-during-an-update"></a>
**Repair after publication: tabs that open during an update** (26 December 2026). On the published build `975ba16a`, two tabs of a browser that held the build before both stopped with "A waiting isolation policy requires closing all game tabs and windows". Each tab was the other's second window, so the changed isolation worker went on waiting for both, and a page that could not have it refused to start. It need not refuse: the present worker serves the files of the new build as well.

| Id | What must be true | How it is checked |
|---|---|---|
| H11 | Tabs that open together after a publish all start by themselves, without a reload. The changed worker waits until a start has no other window beside it | `workshop-isolation.test.ts`; `workshop-bootstrap.test.ts`; Chrome |
| H12 | A running game is neither stopped nor reloaded by a tab that opens after a publish | `isolation-worker.test.ts`; Chrome |
| H13 | A start goes on when another tab lets the changed worker take over in the middle of it | `isolation-worker.test.ts`; `workshop-isolation.test.ts` |
| H14 | The page names another tab only while one holds the same download, says "1 file so far", and from "Unpacking the parts" on says that the start needs the player's look | `workshop-bootstrap.test.ts`; Chrome |
| H15 | When the present worker stays silent beside another tab, the page asks the player to close the other tabs, and goes on by itself when they are closed | `workshop-isolation.test.ts`; `workshop-bootstrap.test.ts`; Chrome |

*Removed with their behaviour:* the two refusals "A waiting isolation policy requires closing all game tabs…" and "The site is still delivering old parts of the game…", and the tests that expected them. A changed worker that waits, of whatever version, no longer stops a start.

*In Chrome*, with a stand-in for Pages at 1,500 kB/s and 0.4 s for each answer: two tabs 0.3 s apart reproduced the fault on the published build. With the repair two and three tabs all played, and so did a tab beside a running game, which stayed the same page. One tab opened later took the changed worker over. A tab beside one that still held the isolation worker of 4 October 2026 asked for that one to be closed; when it was closed, the game started by itself.

*Limits.* The isolation worker of 4 to 21 October 2026 never answers today's question. The page cannot tell such a worker from a slow one, so after five seconds of silence it asks for the other tabs to be closed (H15). Chrome lets a second tab wait for a large file only for some time. On a slow line it then downloads that file itself, and both tabs become slower (`deferred-work.md`).

**Not checked.** The stop in H6 was caused by the test, not by a missing file. The live playtest did not see the explanation of a site that is silent for 10 seconds.

## Publication receipt, 26 December 2026

`975ba16af601d4f1a20f450f8bce555171567ae5`, fast-forward from `4d9950c7`. Independent SnapshotApproval Pass on that SHA. On that SHA 268 Node tests, 0 failed, 0 skipped. No full round of its own: the last one is on `c2dc6485`, and 4,212 affected tests followed on `4d9950c7`. Pages run 51875648694 built and deployed it, build mark 639338452568531403.

Live playtest on that mark: play Pass, loading Pass with one fault.

- A first visit was ready after 7.7 s. It received 37.81 MB, `godot.wasm` and `godot.pck` once each.
- A browser that held the build before opened the new one by itself and was ready after 14.6 s.
- Three return visits, 25 minutes later, were ready after 5.5 s at most and received 0.01 to 0.02 MB.
- The build's folder answers, and its files no longer lie at the old addresses.
- At 400 kB/s with 30 s of silence the game was ready after 228 s.
- *The fault:* two tabs that open during an update both stopped. See the [repair](#tabs-during-an-update).
