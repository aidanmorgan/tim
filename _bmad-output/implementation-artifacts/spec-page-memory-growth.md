---
title: 'The page stops growing: Godot''s unused physics is off (PAGE-MEMORY-GROWTH)'
type: 'bugfix'
created: '2026-12-26'
status: 'in-review'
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
- Godot's physics step itself stays at 120 a second. `Workshop._PhysicsProcess` needs it, which keeps the buttons and the status line up to date. No timer, picking, interpolation or scrolling uses it.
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
| Run and Reset, in use at minute 2, 10 and 20 | 169.2, 195.5 and 209.6 MB | 175.4, 172.6 and 172.9 MB |

- With the settings the end of the heap is at the same address at minute 2, 10 and 20; without them it rises by 38 MB. So no second source is left in the page's native memory. The 1.5 MB in Build are blocks of 16 KB that look like the .NET heap filling up to its usual level.
- With the culling threshold at 100 instead, so that 142 parts pass it, exactly one group a frame leaked with the physics off.

## Not shown

- The whole process over a long time, with the settings as published: to be measured on the built candidate.
</content>
</invoke>
