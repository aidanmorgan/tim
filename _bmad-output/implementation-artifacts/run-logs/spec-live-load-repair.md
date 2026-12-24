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
