# Run log: Drag clock hotfix

Append-only. Contract: [spec-drag-clock-hotfix.md](../spec-drag-clock-hotfix.md). Totals are total/failed/skipped unless said otherwise. Chrome logs and pictures are in the git-ignored `.tools/hotfix2/play/out/` of the lane worktree. All entries are of 24 December 2026.

## E1 Clock `5e2e0fe2`

- Before the fix, 14 of 15 cases failed and 1 passed. With it, 16/0/0. Affected tests 878/0/0, hook 154/0/0.
- Chrome before the fix: 2 of 15 lessons stopped. With it, three sweeps opened 45 lessons and none stopped on the clock. "Saved for later" stopped on Capacity in two of the three sweeps, which belongs to another lane.

## E2 Animation order and hint `30353e3e`

- Before the fix, 9 of 14 cases failed. Hook 154/0/0.
- This commit also repairs the blind reviewer's notes on `5e2e0fe2`: the words "an edit's redraw" in the shaft test, an `Assert.All` in the reversed-clock test that could pass on an empty list, and the hint that stood still while an edit waited.
- Merge `65782d5b`: 1,031/0/0, Node harnesses 12/0/0. Git does not run the hook for an automatic merge commit, so it did not run here. It ran on the next merge, whose tree contains this one.

## E3 First publication `7b368b41`

- Hook 161/0/0, build 0 warnings, `WorkshopWireBuildTests` 74/0/0.
- Chrome on the release bundle of `7b368b41`: edits with Runs, 25 mixed actions, three Loads and 15 of 15 lessons, with no fault, no console problem and no Capacity stop.
- The coordinator pushed it to main. The live playtest is pending.

## E4 Belt queue `7f2991e2`, merged as `d0bd511e`

- Chrome on `7b368b41`: the belt was in 3 of 42 pictures (3 of 24 during Runs, 0 of 18 while building or after Reset). On `d0bd511e`: 42 of 42.
- The first version dropped the shown belt while the poses were held. The case `RunningWithHeldPoses` found it before the commit.
- The Run case's earlier red result does not count: the harness left the shown physics time at 0. The case now sets that time. The reviewer showed by reading that the old code returns no belt in any of the cases, and the 3 of 24 Chrome pictures agree.
- Hook 161/0/0 on both commits, affected tests 734/0/0 on `d0bd511e`.

## E5 Belt from the first frame `431d56fd`

- Counting every drawn frame on `d0bd511e` found the belt gone for 16 to 72 ms at each edit, Run, Pause, Step, Resume and Reset.
- Before the fix, 11 of 60 cases failed. With it, affected tests 921/0/0, hook 161/0/0.
- Chrome on `431d56fd`: no frame without the belt, and 42 of 42 pictures.

## E6 Belt with its wheels `dd9db038`, test `6cfb9c50`

- Chrome on `431d56fd`: in each of 8 Undos of a long conveyor move, one game frame (31 to 47 ms) had the belt at the new place and the conveyor at the old one; 11 of 1,049 browser frames.
- Before the fix, 2 of 55 cases failed. With it, affected tests 1,004/0/0, hook 161/0/0. On `6cfb9c50`: belt and edit tests 69/0/0, hook 161/0/0.
- Chrome on the release bundle of `dd9db038`: 0 of 1,229 browser frames apart in 8 Undos, and 42 of 42 pictures.
- The same bundle, every browser frame counted in two passes: 33,871 frames, none without the connected belt. They cover an idle bench, six rounds of edit, Run, Pause, four Steps, Resume and Reset, two whole Runs to their end at 30 seconds with Reset, and two pauses of the page in each pass. After Disconnect shaft no belt pixel was left. No faults or console problems.
- Both reviewers passed `dd9db038`; the informed Pass was conditional on this Chrome run.

## E7 Final code

- On `e49c9e2c`, whose code is that of `6cfb9c50`: the reviewer's class list with the static-gate and source-scan classes and fresh matching compiler logs, 1,585/0/0.
- The commits after it change records only. main is `f0cac51b`, already merged in `d0bd511e`, so the publication is a fast-forward by the coordinator. The live playtest is pending.
