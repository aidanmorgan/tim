# Run log: Pages build race

Append-only. Contract: [spec-pages-build-race.md](../spec-pages-build-race.md). Logs are in the git-ignored `.tools/race/` of the lane worktree.

## E1 Cause on `9ac2ebc0`

24 December 2026. CI runs read: 51523012437, 51512410831, 51447856277, 51446979136, 51365577928.

- The binary logs show one generator instance doing the work in a solution build, with the solution's own global properties. The first theory, two instances writing the same folders, was wrong.
- On this machine's default node count one clean gate run and the publish passed.
- On one node the solution build failed twice out of twice with CI's CS0006. The log shows the generator compiled at 16:07:47, cleaned at 16:08:32 for the tests project, and not built again. On four nodes it passed twice.

## E2 Fix `8c383562`

- Five gate runs from clean trees passed with 0 warnings. The fifth also published, and its five deployment files were present.
- On one node the solution build passed twice. The log shows the generator cleaned, then compiled.
- `tools/e2e/.enums` and `.runtime-build` are the same as the unfixed main's.
- The new guard failed on the unfixed main's logs, from runs that had passed. The commit hook passed 161 tests, 0 skipped, including `CSharpStaticGateTests` with matching logs.
- `WorkshopWireBuildTests`, `WireSchemaGuards`, `EnumMirrorTests` and `ElementIsolationTests`: 305 passed, 0 skipped. They ran before two last edits to the static gate tests (a path separator and the target's pin).

**Other nested builds.** `CuriousContraptions.web.csproj` and `WorkerAot.targets` also build projects through MSBuild calls. They are steps of the web build, which the solution does not build, so they run one after another. The guard passes the web gate log. The publish log was read by hand: its repeated Abstractions and generator builds did not overlap.

**Not run.** The full round (owner instruction, 24 December 2026). Separate builds of `CuriousContraptions.csproj` and the tests project, and a rebuild after touching a generator input, were stopped before they started.
