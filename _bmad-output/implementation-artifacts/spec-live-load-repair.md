---
title: 'The live game starts, and a start explains itself'
type: 'bugfix'
created: '2026-12-24'
status: 'in-review'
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
| L7 | A hard reload uses the one planned reload; if it is spent, the page says why | `workshop-isolation` harness; Chrome Shift+Reload |

**The one silent case.** A worker caught in an endless loop while the game starts leaves the loading screen up. No browser reports it, and a time limit would refuse slow devices.

**The page's own clock wait** in `BrowserWorkshopClient.Create` has no end either. A reply is unusable there for three reasons. It came late or its round trip was wide, which is slowness and passes. It disagrees with earlier replies, which starts the calibration again. Or it carries another identity, which only a defect in our own code can cause: one worker answers one page. A worker that stops ends the wait with its reason, because the loop checks for a failed transport on every turn.

Proof follows the owner's instruction of 24 December 2026: "Be smart about the extent and amount of testing that is proportional to the type and complexity of the change that is being made". There is no full round: the solver, collision, wire format and substep order are untouched. Results are in the [run log](run-logs/spec-live-load-repair.md).
