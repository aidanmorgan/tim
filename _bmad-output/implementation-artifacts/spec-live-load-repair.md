---
title: 'The live game starts, and a start explains itself'
type: 'bugfix'
created: '2026-12-24'
status: 'published at 85929552; slow clocks (L15 to L17) in review at 812706fc'
baseline_revision: '05d73c1a (first publication of this fix, on origin/main)'
---

# Live load repair

**Problem.** The published game stopped on its loading screen. The first publication (`92ccdcc6`, `05d73c1a`) made it load. It still refused a slow device or connection after a few seconds, and several real failures left the loading bar up with no reason.

**Owner decision, 24 December 2026.** "We don't need a slow startup fault, just display text on the loading screen that explains what is happening - people will wait if they know what is happening".

**Change.** A start has no time limit. The loading screen says in plain words what is happening, with real counts, and adds one calm line after 20 seconds. A failure shows its reason at once. The rule is in [worker transport and lifecycle](../../docs/design/worker-transport-and-lifecycle.md#loading-screen).

| Row | Acceptance | Proof |
| --- | --- | --- |
| L1 | Stages appear in order with true counts, and the text survives the planned reload | `workshop-bootstrap`, `workshop-isolation` harnesses; Chrome pictures |
| L2 | The slow line appears and stops nothing | `workshop-bootstrap` harness; Chrome through a 180 kB/s proxy |
| L3 | A slow or missing clock answer never refuses a start; a clock at no stable offset does | `WorkshopClockDerivationTests`, `workshop-clock-ring`, `workshop-observation` |
| L4 | A device too busy for a precise clock reading waits; a clock with steps too coarse is refused | `native-clock` harness |
| L5 | A clock worker that fails, before or during its answers, still shows its reason | `worker-load-failure`, `workshop-observation` |
| L6 | A failed download, worker or engine start shows its reason | `workshop-bootstrap`, `worker-load-failure`; Chrome with blocked files |
| L7 | A hard reload uses the one planned reload; if it is spent, the page says why; an earlier start's reload never counts | `workshop-isolation` harness; Chrome Shift+Reload |
| L8 | A player who returns after a deployment gets the new build. Once, a player whose browser still holds the page of a build before this change closes all game tabs or presses Shift+Reload | `isolation-worker`, `workshop-isolation` harnesses; Chrome with two builds swapped on a server that caches like Pages |
| L9 | A deployment during a start restarts it once with the new build and says so; a second mismatch asks for a reload in plain words; no loop | `workshop-bootstrap`, `workshop-isolation`; Chrome swap during the download |
| L10 | A changed worker never ends a game that is being played: it takes over only when a starting page asks, and that page always loads again, once. A worker of the previous version is refused with the advice to wait and reload | `isolation-worker`, `workshop-isolation` harnesses; Chrome with two windows, a reload during play, Shift+Reload and one old edge file |
| L11 | A page without a build mark cannot be deployed | The publish refuses it, and the "Check static deployment" step looks for the mark |
| L12 | A clock worker that answers slowly after each pause still lets the game start, and one that fails is still heard | `workshop-clock-ring`, `workshop-observation` harnesses |
| L13 | On a busy computer a check of the browser clock never holds the game up | `native-clock` harness |
| L14 | A loaded game starts although the site never answers the question about its build | `workshop-bootstrap`, `workshop-isolation` harnesses; Chrome with a silent connection |
| L15 | A device whose workers answer each other slowly starts and plays: no fixed narrow width is needed, and ordinary slow answers never start the calibration again | `WorkshopClockDerivationTests`; Chrome with a clock worker that answers late, and with a processor slowed six and twenty times |
| L16 | On such a device time never runs backwards and the picture moves forward in every frame at 60 and 120 Hz | `WorkshopClockDerivationTests` |
| L17 | A start that waits more than three seconds for its clocks says so and says that reloading does not help | `workshop-client-lifecycle`, `workshop-observation` harnesses; Chrome |

**Files of two builds.** The live site showed this after `8be01611`: a player who had visited minutes before got "Failed to fetch" for the game's own files and an endless loading bar. The browser kept the old file list, with its checksums, for the ten minutes that Pages allows, and .NET fetched the new files. The design text says how one start now keeps to one build.

**The one silent case.** A worker caught in an endless loop while the game starts leaves the loading screen up. No browser reports it, and a time limit would refuse slow devices.

**Clocks on a phone.** The owner's Android phone failed with "0 of 16 narrow consistent exchanges in 500 attempts (500 wider than 31600 ns, 0 unanswered)": waking a sleeping worker takes a phone longer than the 31.6 µs that the start required of every exchange. The width of an exchange is now measured and carried with each answer instead. [Clock width](../../docs/design/worker-transport-and-lifecycle.md#clock-width) has the rule and shows how its numbers depend on each other.

**Two known defects remain.** A device that needs 2 ms or more for every clock answer waits without end, and the page says why; ENGINE-ONE-TICK removes the exchange. On a page whose processor is very slow a run plays while its picture stands still; that was so before this repair. Both are in [deferred work](deferred-work.md) with their owners.

**The page's own clock wait** in `BrowserWorkshopClient.Create` has no end either. A reply is unusable there for three reasons. It came late or its round trip was wide, which is slowness and passes. It disagrees with earlier replies, which starts the calibration again. Or it carries another identity, which only a defect in our own code can cause: one worker answers one page. A worker that stops ends the wait with its reason, because the loop checks for a failed transport on every turn.

Proof follows the owner's instruction of 24 December 2026: "Be smart about the extent and amount of testing that is proportional to the type and complexity of the change that is being made". There is no full round: the solver, collision and substep order are untouched, and the wire format changes only in the clock's own records. Results are in the [run log](run-logs/spec-live-load-repair.md).
