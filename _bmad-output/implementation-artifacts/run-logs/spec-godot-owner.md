# Run log: C# holds what it makes for Godot

Contract: [spec-godot-owner.md](../spec-godot-owner.md). SDK 10.0.403, Node 26.12.1, macOS arm64, 2dog 4.7.2.91 with natives 4.7.2.6.

## The cause, with a program of its own (2 January 2027)

The program uses the same binding and natives. One thread hands over new objects, another collects and waits for the finalizers.

| Kind | Nothing holds it | `using var` holds it, 30 s |
|---|---|---|
| style | code 139, frames of the two reports | 1,705,569 hand-overs, 86,377 collections, no fault |
| icon | code 139 | 895,349 and 115,108 |
| font | code 139 | 589,661 and 187,759 |
| material | 467,102 in 15 s, none lost | 336,579 and 161,965 |
| texture | 1,062,113 in 15 s, none lost | 2,155,953 and 66,431 |
| texture rectangle | 679,575 in 15 s, none lost | 1,460,934 and 49,256 |
| mesh | 430,668 in 15 s, none lost | 851,200 and 76,351 |
| name | no fault, also with a collector that moves objects: 608,894 names, 113,540 collections | 10,025,003 and 85,264 |

Two runs of the program were faults of its own and do not count: one had no main scene, one held the object by a later call in the same method.

## Tests

- Before the repair, `PalettePlacementTests` on main plus the new test: 1,257 passed, 1 failed, 0 skipped. `AToolTakenAgainHasTheLookItHad` found 368 looks where it had known 92.
- That test held every style it had seen, so its collections proved nothing. After the first review it compares Godot's numbers of the styles and is called `TakingToolsAgainMakesNoNewStyles`. The new form was not run on the old product code.
- Commit `4c95270d`: 2,377 passed, 0 failed, 0 skipped, recorded as run `20270102T075739.2983790Z-e92be3f4`. Both reviews failed it on `SwipeList`, which gave Godot an input event that nothing held.
- After the repair, before the commit: `PalettePlacementTests`, `PresentationRouteTests` and `DirectionalCompositionTests` 1,507 passed, `CSharpStaticGateTests` 204 passed, 0 failed, 0 skipped. All five builds with compiler logs ended without a warning or an error, and the coupling gate found no violation.
- The lint rule found 20 places in `ui/` and 6 in the tests before the repair, and none after it. One more finding, a class named `Image` in `tools/anvil/VerifyPolicy.cs`, was no resource; the name went from the rule, so the rule does not see an `Image` of Godot. The one place that hands one over (`WorkshopIcons.Rasterise`) holds it.
- `RotationGizmo.Follow` became simpler, from 25 to 23, and its line in `tools/anvil/complexity-list.json` with it.
