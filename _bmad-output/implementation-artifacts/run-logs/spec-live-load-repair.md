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
