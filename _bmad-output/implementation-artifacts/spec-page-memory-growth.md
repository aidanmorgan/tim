---
title: 'The page stops growing: Godot''s unused physics is off (PAGE-MEMORY-GROWTH)'
type: 'bugfix'
created: '2026-12-26'
status: 'done'
baseline_revision: 'd3211df5'
review_loop_iteration: 0
context:
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/docs/design/architecture-and-isolation.md'
warnings: []
---

<intent-contract>

## Intent

**Problem:** the page takes 4 to 5 MB more memory every minute for as long as the game is open, in Build too.

**Cause:** Godot steps its own 2D and 3D physics 120 times a second, although the game has its own physics in a worker and uses neither. Each of the two opens two task groups of `WorkerThreadPool` in each step, so 480 a second. Godot frees a group only in `WorkerThreadPool::wait_for_group_task_completion`, and the whole body of that function stands under `#ifdef THREADS_ENABLED`. The browser build has no threads, so no group is ever freed.

**Approach:** two settings in `project.godot`, no new code.

1. Both physics engines are `Dummy`, the server that Godot offers for games that do not use them.
2. `threaded_cull_minimum_instances` is raised to 1,000,000,000. Godot splits the culling of a scene with more than 1,000 drawn pieces over task groups, which leaks in the same way.

## Acceptance

- **Given** 142 parts, Runs of 25 s and Resets of 5 s for 20 minutes, **when** the page's native heap is walked at minute 2, 10 and 20, **then** the memory in use does not rise.
- **Given** the game has started, **when** Godot's 2D or 3D physics is asked for a body, **then** it gives none (`EnginePhysicsOffTests`).

</intent-contract>

## Why it is safe

- No shipped scene holds a body, an area, a joint, a ray or a particle collision, and no C# calls `PhysicsServer2D`, `PhysicsServer3D` or a space's direct state. The scenes hold collision shapes without a body; the element bundle reads them from the scene files, and they stay resources as before.
- Godot's step rate stays at 120 a second, although by a search of the merged tree nothing uses it any more: the parts list slice removed `Workshop._PhysicsProcess`, and `PartsListTests` forbids a new one. No timer, picking, interpolation or scrolling uses it. With both physics engines off the steps are empty.
- Culling in one piece costs nothing here: without threads Godot ran the same loop in one thread before, only cut into groups.

## Other callers of task groups

Read in the engine's source at the commit that `2dog.browser-wasm.release` 4.7.2.6 names (`1612363404adbcd3e45f9c3d43a7fd086a4867dd`), and in the relocations of its library. None runs in every frame here: navigation agents (none in the game), nodes processed in thread groups (none), the signed distance field of particles, shader compilation of the other renderers, and glyphs drawn from distance fields.

Godot's `master` still has the empty function on 26 December 2026. Nine searches of Godot's issue tracker found no report of it. Reporting it is for the owner to decide.

## Measured on 26 December 2026

The page's one wasm memory was written out and the allocator's blocks were walked (dlmalloc, block by block). The bundles are `3c6a35e3`, whose code is the published `d3211df5`, and a copy of it in which only the settings in `godot.pck` differ.

| 142 parts | Published | With the settings |
| --- | --- | --- |
| Build, nothing pressed, minute 1 to 3: blocks in use grow by | 6.3 MB | 1.5 MB |
| of that, task groups | 57,600 in 7,194 frames, 8 in each | none |
| Run and Reset, in use at minute 2, 10 and 20 | 209.6 MB at minute 20; the walks of minute 2 and 10 were not kept | 175.4, 172.6 and 172.9 MB |

- With the settings the end of the heap is at the same address at minute 2, 10 and 20.
- **A page without parts still rises at first, and that is .NET garbage that is collected late, no leak.** In a Run with the settings, in use at minute 2, 20 and 40: 155.2, 170.4 and 165.6 MB; after one forced full collection 159.4 MB. The blocks of 16 KB that make up the rise number 181, 856 and 527 at those minutes and 141 after the collection; the Godot objects of 392 bytes 696, 2,390, 342 and 113. What stays above minute 2 is 4.3 MB: eleven new single blocks of 0.1 to 1.4 MB, 5.5 MB together, less what became smaller elsewhere. What those eleven hold was not looked up. A page without parts in Build rose from 150.5 to 163.8 MB in 18 minutes, in the same blocks; there no collection was forced.
- **The whole process,** 142 parts, 40 Runs of 25 s with a Reset of 5 s, a line through the values after Reset of Runs 21 to 40: 0.5 MB a minute with the settings (`287bdbfb`), 4.6 with `01a86358`, 4.7 with main `2715d877`. Single values scatter by about 15 MB, so 0.5 is flat within what this shows. The 40 Runs were not repeated on the merge with main.
- With the culling threshold at 100 instead, so that 142 parts pass it, exactly one group a frame leaked with the physics off.

## Not shown

- More than 40 minutes in one page, and any phone.
- Scenes of more than 1,000 drawn pieces with the settings as published: only that the threshold is far above them.

## Publication receipt, 26 December 2026

`4d9950c7c21c1d9fc84e4d318f0711438a52016b`, fast-forward from `3fee2812`. Independent SnapshotApproval Pass on that SHA; the blind review passed it without findings. Affected classes and guards on the merged tree: 4,653 C# and 216 Node tests, 0 failed, 0 skipped; hook 162 passed. No full round, by the coordinator's decision: the change is three settings and a test. Local publish with 0 guard findings; all 15 recipes of the short play reached their end without a fault. Its own Pages run 51875643751 was cancelled while it was building, because the newer `975ba16a`, pushed right after it, was live already: this commit was never deployed by itself. `975ba16a` contains it; run 51875648694 built and deployed that one.

Live page `975ba16a`, build mark 639338452568531403, 142 parts, 40 Runs of 25 s with a Reset of 5 s, a line through the values of Runs 21 to 40, in MB a minute with its standard error:

| | After Reset | End of the Run | Mean after Reset, Runs 31 to 40 |
| --- | --- | --- | --- |
| Live, `975ba16a` | 1.7 ± 0.7 | 0.1 ± 0.9 | 920 MB |
| Local, `287bdbfb` | 0.5 ± 0.8 | 0.6 ± 0.8 | 918 MB |
| Before the repair, `2715d877` | 4.6 ± 0.6 | 4.5 ± 0.7 | 1,273 MB |

The live page stays at the level of the local one and grows clearly less than before the repair. A small remaining growth is not excluded: 1.7 ± 0.7 alone does not show a flat line. No faults, no console messages; the build mark was the same before and after. The table takes the Runs as evenly spaced; with their real times, as under "Measured", the line of `2715d877` gives 4.7.

Seen in the short play, older than this commit and with an owner (agent `a31f36882a4e4f260`):

- On a slowed page the status line keeps saying "Playback updated." after Pause and Resume.
- A lesson opens in the front view, not in the angled one.
