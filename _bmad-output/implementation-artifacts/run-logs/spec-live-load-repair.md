# Run log: Live load repair

Append-only. Contract: [spec-live-load-repair.md](../spec-live-load-repair.md). Dates are 24 December 2026.

## E1 First publication: `92ccdcc6`, then `05d73c1a`

- The owner approved publishing `92ccdcc6` first, on 24 December 2026.
- Full round on `92ccdcc6`: CuriousContraptions.tests 9,121 passed, 1 failed, 0 skipped. The failure was the load-format guard, repaired by `05d73c1a`. E2eRunner 375, BundleElements 366, Coverage 135 and WorkerAotGuard 17 passed, with 0 failed and 0 skipped.
- `05d73c1a` had no full round of its own, under the owner's proportionate-testing instruction. The hook passed 154, the 17 source-scan classes 725 and BundleElements 366, with 0 failed and 0 skipped. `--check-pack` accepted the good pack and refused the old one, naming 19 icons.
- Chrome on `92ccdcc6`: six of six loads started, and a lesson ran and reset. Through a 180 kB/s proxy the start was refused at 5.0 s, which led to this repair.

## E2 `ffc0bad5` and `e48c1fa3`

- `ffc0bad5` gives every failed start a reason. `e48c1fa3` removes the time limits and adds the loading text.
- A scratch build with fifteen-minute limits reached the game through the 180 kB/s proxy in 702 s: 484 s downloading and 213 s starting. No second fault stood behind the limits.
- `e48c1fa3`: hook 155, Node harnesses 13 and `WorkshopClockDerivationTests` 59 passed, with 0 failed and 0 skipped.
- Informed review: one Medium finding (F5, 500 slow clock answers still refused the start) and one Low. Blind review: S1 High (a hard reload waited for ever), S2 Medium (a clock worker that failed its first check was not heard) and S3 Low (a byte count shown as files).

## E3 Repair of F5 and S1 to S3

- All findings are repaired, each with a test. The native clock's own check had F5's fault and follows the same rule now.
- On the tree before its commit: solution build 0 warnings; Node harnesses 14 and `WorkshopClockDerivationTests` 58 passed, with 0 failed and 0 skipped. Two tests of the old answer limit became one test of 30,000 slow and missing answers.

## E4 One start uses one build, and the clock findings C1 to C3

- Cause, reproduced in Chrome on a server that caches like Pages: the browser kept `dotnet.boot.js`, the list of files with their checksums, for ten minutes, while .NET fetched the new files. The published game then waited for ever, also after a reload.
- Chrome also answered the page itself from its cache while the isolation worker started, although the worker had asked for a check. The worker now asks for the address and not for the browser's own request, and the first visit after a deployment gets the new page.
- Chrome 159 with two builds, 600 s of caching and a swap: before a start; during it at six files, some of them on a player's first visit; across the switch; and for a returning player with the old worker and old files. Every start with the new code reached the game, at most one restart later. A page of the old code that was caught across the switch waited for ever and worked at its next reload.
- One old file on an edge cache: the page asks for a reload in a minute, with a button and no loop, and that reload reached the game.
- A player of the old code who returns after this deployment can see "A waiting isolation policy requires closing all game tabs and windows" for a moment. It comes from the old page, and the new worker then loads the window again. With a second old window open it stays until the windows are closed, as it says.
- MSBuild wrote the one backslash in `index.html` as a slash when it set the mark. The page has none now, and the publish refuses one.
- Informed review of `ec36c445`: Pass, with one item for this commit. Blind review: S1 to S3 closed, C1 High (a slow clock worker could keep the start waiting for ever), C2 Low (the width of a clock exchange, kept and explained in the design text) and C3 (a check of the browser clock on a busy computer could block play). C1 and C3 are repaired, each with a test.
- On the tree before its commit: solution build 0 warnings; Node harnesses 15 passed, with 0 failed and 0 skipped. `WorkshopFormatTests` had one failure, whose repairs are on main and not yet on this branch.

## E5 The merge, and the findings on `78a6977f`

- `78a6977f` merges main at `f0cac51b`. Checks on it: hook 162, startup classes 36, clock classes 907, Node harnesses 15 passed, with 0 failed and 0 skipped; LifecycleContract 510 checks, 0 failures. The source-scan classes passed 732 and failed 1: a test enum of `ffc0bad5` had the name of a C# enum. It is renamed.
- Informed review: the merge passes; G1 (a loaded game could wait for ever for the site's answer about its build). Blind review: C1 and C3 closed; D1 Medium (the page could wait for ever for the worker to load it again), D2 (the same as G1), L1 to L4, and C2 (a wrong sum in the design text).
- G1 and D2: the question about the build ends after five seconds, its body included. D1: the page now asks the changed worker, waits for it and loads itself again, and the worker acts alone only for a page of the old code, which cannot ask. L1: the restart is remembered also without a service worker. L2: one start follows one changed worker. L3: the "just been updated" sentence shows only for a failed download or files that do not fit; every other reason shows as itself. L4: the clock check decides on the step it sees.
- Found in Chrome while testing this: Shift+Reload with a changed worker waiting refused to start in 5 of 7 tries. Chrome gave the page the restart marker of the first visit, which the isolated page had removed in another process, so its one reload counted as spent. A marker now counts only when the page opens within three seconds of it. After that, none of ten tries was refused; eight were playing when the script stopped after eight seconds, and two were still starting.
- On the tree before its commit: solution build 0 warnings; the five changed Node harnesses passed 89 tests, with 0 failed and 0 skipped.

## E6 One way to take over, after the review of `c3653495`

- `c3653495`: source-scan classes 733, startup classes 45, clock classes 907 and Node harnesses 15 passed, with 0 failed and 0 skipped; LifecycleContract 510 checks, 0 failures; hook 162.
- F6 (forward-only gate): the worker's own takeover for pages of the old code, described in E4 and E5, was a second path. It is deleted, with the page's lock. A changed worker waits until a starting page asks for it. The cost, accepted by the coordinator: a player whose browser still holds an old page reads "close all game tabs" once. In Chrome an ordinary reload did not help that player within the ten minutes of caching; closing all tabs did, and so did Shift+Reload.
- Rest of D1: the page also loads itself again when the changed worker becomes active without an answer, because the browser can stop it in between. N1: a worker of the previous version, from an edge cache, is refused with the advice to wait a minute and reload. The page now checks the site for its present worker before it asks a waiting one, so that this reload does not meet the old one again.
- F7: the three-second rule is in the design text. The gap from marker to navigation start in Chrome was at most 0.2 ms at full speed (2 tries) and 2.1 ms on a processor slowed six times (3 tries), so the limit stays.
- On the tree before its commit: solution build 0 warnings; the five Node harnesses of this repair passed 90 tests, with 0 failed and 0 skipped.
