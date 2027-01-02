---
title: 'C# holds what it makes for Godot until the call has returned'
type: 'bugfix'
created: '2027-01-02'
status: 'in-review'
baseline_commit: '6d17d89f'
review_tier: 'engine'
---

# Contract

The test program of `CuriousContraptions.tests` ended with code 139 in two runs, each time while the page put a new style on a button. The cause is removed everywhere in `ui/` and `engine/`, under one rule:

**What C# makes for Godot, C# holds until the call that hands it over has returned.** A field holds what is exchanged while playing, and `using var` holds the rest. There is no helper for it.

The page and the parts look exactly as before.

# The cause

A resource of Godot (style, mesh, material, font, texture, environment) lives as long as something counts it. An object made in C# is counted by its C# wrapper alone until Godot has taken it. The binding reads the wrapper's pointer and then calls Godot. During that call nothing in C# needs the wrapper any more, so the garbage collector may finalize it on its own thread. The resource is then freed before Godot has counted it.

For a style or an icon Godot ends up with an empty reference and calls a method on it, which reads address 0 (`Resource::connect_changed`).

**Proof.** A small program with the same binding hands over new objects while a second thread collects. Without an owner it ended with code 139 for a style, an icon and a font. Its frames, `libgodot-debug.dylib+42357912` and `+21570752`, are those of the two reports:

| Report | Test that ran |
|---|---|
| `CuriousContraptions.tests-2027-01-01-145742.ips` | `AStrandStaysOnAnEditedPart(Power, first: True, StepUp)` |
| `CuriousContraptions.tests-2027-01-02-125939.ips` | `ARefusalStaysReadableUntilTheNextPress` |

With an owner, all eight kinds ran 30 s each without a fault, for example 1,705,569 styles over 86,377 collections.

For a mesh, a material and a texture the same gap is there by reading, but the program lost none in 15 s each (430,668 to 1,062,113 hand-overs). They get the same owner, because the rule has no exception.

**In the browser** this was read and not tested. The page has one thread. Mono's `mono_gc_finalize_notify` only puts the finalizers in line for a later turn of the browser's loop. The one case to look at was native code that calls back into C# during the hand-over, where C# can allocate and collect. There too the finalizers wait until the whole call has ended. So players are not known to have met this fault; the tests and a desktop build can.

**A third crash**, 1 January 2027, 17:23, has another cause and is not repaired here: [deferred work](deferred-work.md#string-name-release-crash).

# The sweep

| Place | Decision |
|---|---|
| `ConnectionToolBar.Show` | Five styles in fields, put on again at each press. Before, each press made up to twelve new ones |
| `RotationGizmo.Follow` | The cone and the cube in two fields, exchanged at each change between Move and Resize |
| `RotationGizmo._Ready` | `using var` for the shaft's shape and for both materials of each axis |
| `WorkshopArtwork.Box`, `Sphere`, `Cylinder`, `Ring`, `Mesh` | `using var` for the shape and the material |
| `MachinePart.PickRadius`, `Workshop.ShowSnap` | `using var` for the new ring. It changes only with the size of a part or an opening |
| `Workshop.MakeStage` | `using var` for the environment and the three pale materials |
| `Workshop.Dressed`, `Panel`, `MakeInterface`, `BesideRun` | `using var` for the styles and the font of the title |
| `NumberPad`, `PlacementShadows._Ready` | `using var` |
| `WorkshopButton.Wanted` | The kept styles stay in their field until Godot has taken them back |
| `SwipeList.Follow`, `SwipeList.Lift` | `using var` for the lift of the finger that the list makes itself. In `Lift` it is made after the press was handed over, because reading the press there is what holds the press |
| `BenchDrawing` (the words on the bench), `WorkshopIcons.Rasterise` (the image) | Already held by `using` |
| `InputMap.ActionEraseEvent` in `WorkshopKeys` | The map itself holds the event that it is asked to erase |
| `WorkshopNumbers`, `WorkshopIcons`, `PaleMaterials.TwinOf`, `PartOpacity`, the lines of `PlacementShadows` | Already held by a field or a cache |
| `ListLook`, `SwitchedOff`, `WorkshopResources`, `WorkshopArtwork.AddSurface` | Already held until after the call |
| The material copies of `MachinePart` | Already held: the list of copies is read after the last hand-over |
| Nodes | Not counted, so a collected wrapper frees nothing |

The six such places in the tests are repaired too, so that the lint rule holds for all C#.

# The check

`tools/lint/rules/no-unheld-godot-resource.yml` refuses a resource or an input event that is made inside the call, the assignment or the initializer that hands it over, also behind `?.`, `? :` and `??`. It has no exception and finds nothing in the tree. It works without types and knows a hand-over by the name of Godot's property or method. So it does not see a target-typed `new()`, a receiver that it does not list, or a method of ours that makes the object, as `SwipeList.Lifted` and the styles of `ConnectionToolBar` did. An earlier form guessed about such methods and refused correct code; a false refusal is worse than a miss.

The rule for the writer is in `.claude/rules/csharp.md`.

# Capability probe

No solver, wire, schema or shared presentation capability is needed or changed.

# Acceptance

| Row | Test |
|---|---|
| Taking tools again makes no new styles | `PalettePlacementTests.TakingToolsAgainMakesNoNewStyles` |
| Move, Resize and Move again show cones, blocks and cones | `PalettePlacementTests.TheArrowsHaveConesToMoveAndBlocksToResize` |
| The handles keep their place and size | the gizmo tests of `PresentationRouteTests`, `PalettePlacementTests.TheHandlesAreDrawnWhereAClickTakesHoldOfThem` |
| A finger still taps, scrolls and takes a slider in a list | the swipe tests in `PlayClearTests`, `SmallWindowTests`, `NumberRowTests` and `DrawOnChangeTests`, all part of `PalettePlacementTests` |
| Buttons, panels, lists, tools and the number keys look as before | the page classes, `PalettePlacementTests` and its partial files |
| Artwork, rings and shadows as before | `VisibleSolidColliderTests`, `PartRegistryTests`, `PresentationRouteTests` |
| A new hand-over without an owner is refused | `no-unheld-godot-resource-test.yml` |

The crash itself has no test in the suite: it depends on the moment of a collection, and a test that sometimes ends the program proves nothing when it passes.

# Out of scope

- A newer binding. 2dog repaired the cause for its 4.8 line on 15 December 2026 (pull requests 129 and 130, first release 4.8.0.241). Its 4.7 line seems to lack it. This is a slice of its own.
- A report to the makers of the binding. A draft exists and was not sent; that is the user's decision.

The steps and results are in the [run log](run-logs/spec-godot-owner.md).
