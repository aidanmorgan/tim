using CuriousContraptions.Gpu;
using Godot;
using ParameterId = CuriousContraptions.Abstractions.ParameterId;

namespace CuriousContraptions.Tests;

/// <summary>In the angled view a part is put down on what lies under the pointer (<see cref="PlacementPose.Under"/> and
/// <see cref="PlacementPose.PutDown"/>). The pointer's ray looks down from the front right, as the opening camera does. Heights come
/// from the bench top at y -0.46, a Basketball of radius 0.34 and the size given to each Wall.</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class PutDownTests
{
    private const float Bench = -.46f, Radius = .34f;
    /// <summary>A gap or overlap a player cannot see, and too small to start a Run with a push (m).</summary>
    private const float Touching = .002f;
    /// <summary>The most a part may stand above the point it is put down at (m), as the design states.</summary>
    private const float LargestLift = .25f;
    private static readonly PartId Ball = new("ball"), Wall = new("wall");
    private static readonly Vector3 Look = new(-.5f, -.46f, -.73f);

    private static WorkshopGenericInstance Block(ulong id, Vector3 centre, Vector3 size) => WorkshopInput.Generic(RuntimeTestServices.Bundle, Wall,
        new(id), centre.X, centre.Y, centre.Z, 0, 0, 0, 1, WallFixture.Values(size.X, size.Y, size.Z));

    private static PartRegistry Registry()
    {
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load();
        return registry;
    }

    private static PointedSurface Pointed(Vector3 target, IWorkshopInstance[] placed) =>
        Assert.NotNull(RuntimeTestServices.Placement.Under(placed, new(99), target - Look * 20f, Look));

    private static ComposedPlacement PutDown(PartId part, Vector3 target, IWorkshopInstance[] placed, float raised = 0f,
        InstanceParameterCollection? parameters = null, PartRegistry? registry = null) =>
        RuntimeTestServices.Placement.PutDown((registry ?? Registry()).Definitions, placed, new(part, new(99), false, parameters),
            Pointed(target, placed), raised, Quaternion.Identity);

    private static WorkshopGenericInstance Placed(PartId part, ulong id, ComposedPlacement at) => WorkshopInput.Generic(RuntimeTestServices.Bundle, part,
        new(id), at.Position.X, at.Position.Y, at.Position.Z, at.Rotation.X, at.Rotation.Y, at.Rotation.Z, at.Rotation.W);

    /// <summary>The words with which the game refuses a construction, or null when it takes it.</summary>
    private static string? Refusal(params IWorkshopInstance[] parts)
    {
        try
        {
            WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle,
                new(new(1), WorkshopCadenceSettings.Default(), new(parts)), new(1, 2));
            return null;
        }
        catch (WorkshopEditRejectedException refused) { return refused.Message; }
    }

    /// <summary>failure: the ball is left at the height of a plane in the air, sinks into the Wall, or lands where the pointer is not.</summary>
    [Fact]
    public void APartStandsOnTheTopUnderThePointer()
    {
        const float top = 2f;
        var made = PutDown(Ball, new(1f, top, .5f), [Block(1, new(1f, top / 2f, .5f), new(2f, top, 2f))]);
        Assert.Equal(PlacementRefusal.None, made.Refusal);
        Assert.InRange(made.Position.DistanceTo(new(1f, top + Radius, .5f)), 0f, Touching);
    }

    /// <summary>Beside a tall Wall the pointer is on the bench, and so is the ball: moved aside as far as it must, not lifted over the
    /// Wall. failure: the ball jumps onto a top the pointer is not on, or starts inside the Wall.</summary>
    [Fact]
    public void APartBesideATallOneStaysOnTheBench()
    {
        var tall = Block(1, new(0f, Bench + 3f, 0f), new(1f, 6f, 1f));
        var made = PutDown(Ball, new(0f, Bench, .6f), [tall]);
        Assert.Equal(PlacementRefusal.None, made.Refusal);
        Assert.InRange(made.Position.Y, Bench + Radius - Touching, Bench + Radius + Touching);
        // The Wall's front is at z 0.5; the ball's centre stands a radius away, within one 0.1 m grid step.
        Assert.InRange(made.Position.Z, .5f + Radius - Touching, .5f + Radius + .1f + Touching);
    }

    /// <summary>A Wall's front is no place to stand: the ball goes to its foot. failure: it hangs in the air at the pointer's height or
    /// lands on the 6 m top.</summary>
    [Fact]
    public void APointerOnASidePutsThePartAtItsFoot()
    {
        var tall = Block(1, new(0f, Bench + 3f, 0f), new(4f, 6f, 1f));
        var made = PutDown(Ball, new(0f, 2f, .5f), [tall]);
        Assert.InRange(made.Position.Y, Bench + Radius - Touching, Bench + Radius + Touching);
        Assert.InRange(made.Position.Z, .5f + Radius - Touching, .5f + Radius + .2f);
    }

    /// <summary>A Wall 3 m wide put down at the bench's right edge moves in until it fits. failure: a wide part is refused wherever the
    /// pointer is near an edge, or stands over it.</summary>
    [Fact]
    public void AWidePartNearTheEdgeMovesInside()
    {
        var made = PutDown(Wall, new(6.9f, Bench, 0f), [], parameters: WallFixture.Values(3f, 2f, .25f));
        Assert.Equal(PlacementRefusal.None, made.Refusal);
        Assert.InRange(made.Position.DistanceTo(new(7f - 1.5f, Bench + 1f, 0f)), 0f, .001f);
    }

    /// <summary>The height control holds a part above its standing place at a grid height, and the place is given back by
    /// <see cref="PlacementPose.Held"/>, so a drag that ends where it began moves nothing. failure: a lifted part drops when it is
    /// dragged, or a standing one rises.</summary>
    [Theory]
    [InlineData(0f)]
    [InlineData(1.5f)]
    public void ALiftedPartKeepsItsHeightWhenItIsPutDownAgain(float raised)
    {
        IWorkshopInstance[] placed = [Block(1, new(0f, .5f, 0f), new(2f, 1f, 2f))];
        var made = PutDown(Ball, new(0f, 1f, 0f), placed, raised);
        Assert.InRange(made.Position.Y, 1f + Radius + raised - Touching, 1f + Radius + raised + .1f);
        var mover = new SnapMover(Ball, new(99), false);
        var (below, held) = RuntimeTestServices.Placement.Held(placed, mover, made.Position, made.Rotation);
        var again = PutDown(Ball, below.Point, placed, held);
        Assert.InRange(again.Position.DistanceTo(made.Position), 0f, Touching);
    }

    /// <summary>A Basketball lifted 1.5 m keeps that height over the middle of a Wall and over its very edge, where its centre is past the
    /// top: a drag to the free bench ends as high above the ball's standing height there. failure: over an edge the ball counts from the
    /// bench below, and the drag lifts it by the Wall's height.</summary>
    [Theory]
    [InlineData(0f)]
    [InlineData(1f)]
    [InlineData(1.05f)]
    public void ALiftedPartKeepsItsHeightAlsoOverAnEdge(float aside)
    {
        const float lifted = 1.5f;
        var place = RuntimeTestServices.Placement;
        var ball = Placed(Ball, 2, new(new(aside, 1f + Radius + lifted, 0f), Quaternion.Identity, null, PlacementRefusal.None));
        IWorkshopInstance[] bench = [Block(1, new(0f, Bench + .73f, 0f), new(2f, 1.46f, 2f)), ball];
        var mover = new SnapMover(Ball, new(2), false);
        var (below, raised) = place.Held(bench, mover, SnapSockets.Pose(ball).Position, Quaternion.Identity);
        Assert.Equal(new GpuBodyId(1), below.Owner);
        // 0.05 m past the edge the round ball comes 4 mm lower before it touches; the height control adds up to one grid step.
        Assert.InRange(raised, lifted - Touching, lifted + .004f + Touching);
        Assert.InRange(FarOnTheBench(Registry(), bench, ball).Position.Y, Bench + Radius + lifted - Touching, Bench + Radius + lifted + .11f);
    }

    /// <summary>What a drag to the free bench, far from the middle, makes of a part.</summary>
    private static ComposedPlacement FarOnTheBench(PartRegistry registry, IWorkshopInstance[] placed, WorkshopGenericInstance part)
    {
        var place = RuntimeTestServices.Placement;
        var mover = new SnapMover(part.PartId, part.Id, false);
        var (at, turn) = SnapSockets.Pose(part);
        var (below, raised) = place.Held(placed, mover, at, turn);
        var grabbed = place.Grab(placed, part.Id, below.Point - Look * 20f, below);
        var pointed = Assert.NotNull(place.Under(placed, part.Id, new Vector3(4.5f, Bench, 2.5f) - Look * 20f, Look, grabbed, far: true));
        Assert.Equal(default, pointed.Owner);
        return place.PutDown(registry.Definitions, placed, mover, pointed, raised, turn);
    }

    /// <summary>What is put down on a part, at every place of its tops that the player sees, rims, edges and slopes included, stands there:
    /// dragged from there to the free bench it stands on the bench. failure: a ball at the end of a Wall or on the rim of a Basket counts
    /// as lifted by as much as lies below its middle, and floats that high over the bench for the rest of the drag.</summary>
    [Theory]
    [InlineData("ball")]
    [InlineData("domino")]
    [InlineData("pipe")]
    [InlineData("funnel")]
    [InlineData("basket")]
    [InlineData("conveyor")]
    public void WhatIsPutDownAtAnEdgeStandsThereAndComesDownToTheBench(string dragged)
    {
        var registry = Registry();
        var place = RuntimeTestServices.Placement;
        var part = new PartId(dragged);
        var mover = new SnapMover(part, new(2), false);
        var footing = place.Footing(mover, Quaternion.Identity);
        var right = Look.Cross(Vector3.Up).Normalized();
        var up = right.Cross(Look).Normalized();
        var (wrong, tried) = (new List<string>(), 0);
        foreach (var turn in new[] { 0f, MathF.PI / 6f })
            foreach (var id in registry.Definitions.Keys)
            {
                var stand = Placed(id, 1, place.PutDown(registry.Definitions, [], new(id, new(99), false), Pointed(new(0f, Bench, 0f), []), 0f,
                    new Quaternion(Vector3.Up, turn)));
                var seen = new HashSet<Vector3>();
                for (var across = -3f; across < 3.01f; across += .15f)
                    for (var along = -2f; along < 3.01f; along += .15f)
                    {
                        var pointed = Pointed(right * across + up * along, [stand]);
                        if (pointed.Face != PointedFace.Top || pointed.Owner == default) continue;
                        var made = place.PutDown(registry.Definitions, [stand], mover, pointed, 0f, Quaternion.Identity);
                        if (made.Refusal != PlacementRefusal.None || made.Snap is not null || !seen.Add(made.Position)) continue;
                        tried++;
                        var set = Placed(part, 2, made);
                        var raised = place.Held([stand, set], mover, made.Position, Quaternion.Identity).Raised;
                        var bench = FarOnTheBench(registry, [stand, set], set);
                        if (raised != 0f || bench.Snap is null && MathF.Abs(bench.Position.Y - footing) > Touching)
                            wrong.Add($"{id} turned {turn:0.0}: put down at {made.Position}, held {raised:0.00}, on the bench {bench.Position.Y - footing:0.00} too high");
                    }
            }
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {tried}\n{string.Join("\n", wrong)}");
        Assert.True(tried > 500, $"{tried} places tried");
    }

    /// <summary>Beside every part, a ball goes where the pointer is, and the game takes it there: on the bench when the pointer is on the
    /// bench or on a side, and at the pointer's height or a little above it on a top. Every part stands on the bench's middle in turn,
    /// with its plates, arms, wheels and doors as they are at the start of a Run. failure: the preview shows a place that the click then
    /// refuses, or the ball climbs onto a part that the pointer is not on (a Basketball beside a 1 m part stands 1 m too high).</summary>
    [Fact]
    public void BesideEveryPartTheBallGoesWhereThePointerIsAndIsAccepted()
    {
        var registry = Registry();
        var wrong = new List<string>();
        foreach (var id in registry.Definitions.Keys)
        {
            var other = Placed(id, 1, PutDown(id, new(0f, Bench, 0f), [], registry: registry));
            // Every 0.1 m, so that a narrow lip is met too; the game is asked at every third place each way.
            for (var column = -21; column <= 21; column++)
                for (var row = -21; row <= 21; row++)
                {
                    var (x, z) = (column * .1f, row * .1f);
                    var pointed = Pointed(new(x, Bench, z), [other]);
                    var made = PutDown(Ball, new(x, Bench, z), [other], registry: registry);
                    var foot = made.Position.Y - Radius;
                    var onBench = MathF.Abs(foot - Bench) <= Touching;
                    if (made.Refusal != PlacementRefusal.None) wrong.Add($"{id} at {x}, {z}: {made.Refusal}");
                    // On the grid the ball's centre may be half a cell's diagonal, 0.07 m, past an edge: it touches that edge 8 mm lower.
                    else if (!onBench && (pointed.Owner == default || pointed.Face == PointedFace.Side || foot < pointed.Point.Y - .008f - Touching ||
                        foot > pointed.Point.Y + LargestLift + Touching))
                        wrong.Add($"{id} at {x}, {z}: pointer at {pointed.Point}, ball at {made.Position}");
                    else if (column % 3 == 0 && row % 3 == 0 && Refusal(other, Placed(Ball, 2, made)) is { } words)
                        wrong.Add($"{id} at {x}, {z}: {words}");
                }
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    /// <summary>Every part put down with the pointer on the middle of every other part gets a place, and the game takes it. failure: a
    /// part in hand, or its moving piece, is shown inside the other and refused by the click.</summary>
    [Fact]
    public void EveryPartFindsAnAcceptedPlaceAtEveryOther()
    {
        var registry = Registry();
        var wrong = new List<string>();
        foreach (var support in registry.Definitions.Keys)
        {
            var other = Placed(support, 1, PutDown(support, new(0f, Bench, 0f), [], registry: registry));
            var middle = SnapSockets.Pose(other).Position;
            foreach (var id in registry.Definitions.Keys)
            {
                var made = PutDown(id, middle, [other], registry: registry);
                var foot = Bench + made.Position.Y - RuntimeTestServices.Placement.Footing(new(id, new(99), false), Quaternion.Identity);
                if (made.Refusal != PlacementRefusal.None) wrong.Add($"{id} at {support}: {made.Refusal}");
                else if (made.Snap is null && foot > Bench + Touching && foot > Pointed(middle, [other]).Point.Y + LargestLift + Touching)
                    wrong.Add($"{id} at {support}: its foot is at {foot}");
                else if (Refusal(other, Placed(id, 2, made)) is { } words) wrong.Add($"{id} at {support}, {made.Position}: {words}");
            }
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    /// <summary>With the pointer on the bare bench a part stays on the bench: beside a Bumper, beside a Pipe that lies there, and in a
    /// 0.5 m slot between two walls 4 m high, too narrow for a ball of 0.68 m. failure: it stands on the Bumper, the Pipe or a wall.
    /// The input wheel of a 6 by 2 m Conveyor stands 2.85 m along and 1.18 m aside, in the way of a ball pointed there; beside one of the
    /// default 3 by 1.2 m that place is free (the control). failure: the put-down reads the roller's hinge or its wheel at the default
    /// size, leaves the ball in the wheel, and the game refuses it.</summary>
    [Fact]
    public void APartPointedAtTheBareBenchNeverClimbs()
    {
        var registry = Registry();
        WorkshopGenericInstance Other(string id) => Placed(new(id), 1, PutDown(new(id), new(0f, Bench, 0f), [], registry: registry));
        var walls = new IWorkshopInstance[]
        {
            Block(1, new(-.35f, Bench + 2f, 0f), new(.4f, 4f, 1f)), // Its inner side is at x -0.15,
            Block(2, new(.75f, Bench + 2f, 0f), new(.8f, 4f, 1f))   // and this one's at x 0.35.
        };
        var conveyor = new PartId("conveyor");
        WorkshopGenericInstance Belt(float length, float width)
        {
            var size = new InstanceParameterCollection([new(new ParameterId("length"), length), new(new ParameterId("width"), width),
                new(new ParameterId("surface_per_radian"), .6666667f)]);
            var at = PutDown(conveyor, new(0f, Bench, 0f), [], parameters: size, registry: registry).Position;
            return WorkshopInput.Generic(RuntimeTestServices.Bundle, conveyor, new(1), at.X, at.Y, at.Z, 0, 0, 0, 1, size);
        }
        var byTheWheel = new Vector3(-2.8f, Bench, 1.5f);
        foreach (var (part, target, placed, inTheWay) in new[]
        {
            (Ball, new Vector3(0f, Bench, .33f), new IWorkshopInstance[] { Other("bumper") }, true),
            (conveyor, new Vector3(0f, Bench, .8f), [Other("pipe")], true),
            (Ball, new Vector3(.1f, Bench, .3f), walls, true),
            (Ball, byTheWheel, [Belt(6f, 2f)], true),
            (Ball, byTheWheel, [Belt(3f, 1.2f)], false)
        })
        {
            // The place is asked for at the bench itself, as if the player saw it past what stands there.
            var bare = new PointedSurface(target, default, PointedFace.Top, Vector3.Back);
            ComposedPlacement At(IWorkshopInstance[] bench) => RuntimeTestServices.Placement.PutDown(registry.Definitions, bench,
                new(part, new(99), false), bare, 0f, Quaternion.Identity);
            var (made, alone) = (At(placed), At([]));
            Assert.Equal(PlacementRefusal.None, made.Refusal);
            Assert.InRange(made.Position.Y, alone.Position.Y - Touching, alone.Position.Y + Touching);
            // The way out is at most half the part and half the thing in its way.
            Assert.InRange(made.Position.DistanceTo(alone.Position), 0f, 1.5f);
            Assert.Equal(inTheWay, made.Position.DistanceTo(alone.Position) > Touching);
            Assert.Null(Refusal([.. placed, Placed(part, 99, made)]));
        }
    }

    /// <summary>A Clear pipe 1 m long, lying along the bench, stands under the arch of a 90 degree bend. The arch's wall begins 1.62 m from
    /// its middle, which is 0.09 m above the bench, and the pipe's highest corner is 0.5 m aside and 1.56 m up: 1.55 m from that middle.
    /// 1.5 m further along the wall itself is in the way. failure: the bend counts as the solid box around it, and the pipe is pushed out
    /// from under the arch; or it is put down through the wall.</summary>
    [Fact]
    public void APipeStandsUnderTheArchOfABend()
    {
        var registry = Registry();
        var bend = Placed(new("pipe_bend_90"), 1, PutDown(new("pipe_bend_90"), new(0f, Bench, 0f), [], registry: registry));
        var pipe = new SnapMover(new("pipe"), new(99), false, new InstanceParameterCollection([new(new ParameterId("length"), 1f)]));
        ComposedPlacement At(float x, params IWorkshopInstance[] placed) => RuntimeTestServices.Placement.PutDown(registry.Definitions, placed, pipe,
            new(new(x, Bench, 0f), default, PointedFace.Top, Vector3.Back), 0f, Quaternion.Identity);
        var middle = SnapSockets.Pose(bend).Position.X - 1.7f;
        Assert.InRange(At(middle, bend).Position.DistanceTo(At(middle).Position), 0f, Touching);
        Assert.InRange(At(middle + 1.5f, bend).Position.DistanceTo(At(middle + 1.5f).Position), .1f, float.PositiveInfinity);
    }

    /// <summary>A hollow part that already stands close to another one, or through it, as the game allows for two fixed parts, moves one
    /// grid step with the pointer or stays. failure: a small drag throws it out of the other part, metres aside.</summary>
    [Fact]
    public void ASmallDragOutOfACloseFitThrowsNothingAside()
    {
        var registry = Registry();
        var (wrong, fitted) = (new List<string>(), 0);
        foreach (var (part, beside) in new[]
        {
            ("pipe", "ball_detector"), ("funnel", "pipe"), ("pipe", "funnel"), ("pipe_bend_45", "pipe"), ("pipe_bend_90", "ball_detector"), ("pipe", "basket")
        })
        {
            var other = Placed(new(beside), 1, PutDown(new(beside), new(0f, Bench, 0f), [], registry: registry));
            for (var x = -1.8f; x <= 1.8f; x += .3f)
                for (var z = -1.8f; z <= 1.8f; z += .3f)
                {
                    ComposedPlacement At(Vector3 point, params IWorkshopInstance[] placed) => RuntimeTestServices.Placement.PutDown(registry.Definitions, placed,
                        new(new(part), new(99), false), new(point, default, PointedFace.Top, Vector3.Back), 0f, Quaternion.Identity);
                    var alone = At(new(x, Bench, z));
                    var standing = Placed(new(part), 99, alone);
                    if (Refusal(other, standing) is not null) continue;
                    fitted++;
                    foreach (var step in new[] { Vector3.Left, Vector3.Right, Vector3.Forward, Vector3.Back })
                    {
                        var dragged = At(new Vector3(x, Bench, z) + step * .1f, other, standing);
                        if (dragged.Snap is null && dragged.Position.DistanceTo(alone.Position) > .15f)
                            wrong.Add($"{part} by {beside} from {alone.Position}: thrown to {dragged.Position}");
                    }
                }
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        Assert.True(fitted > 100, $"{fitted} places fitted");
    }

    /// <summary>A drag as the game takes it: the pointer begins at the part's foot. The opening view shows 16.6 m on 900 pixels, so 8 pixels are
    /// 0.15 m in the picture, and a drag of 24 pixels or more is no nudge any more. <paramref name="page"/> is how many pixels of that
    /// view one pixel of the page shows.</summary>
    private static ComposedPlacement Dragged(PartRegistry registry, IWorkshopInstance[] placed, IWorkshopInstance part, Vector3 picture, float page = 1f)
    {
        var place = RuntimeTestServices.Placement;
        var mover = new SnapMover(part.PartId, part.Id, false);
        var (at, turn) = SnapSockets.Pose(part);
        var (below, raised) = place.Held(placed, mover, at, turn);
        var grabbed = place.Grab(placed, part.Id, below.Point - Look * 20f, below);
        var pointed = Assert.NotNull(place.Under(placed, part.Id, below.Point + picture - Look * 20f, Look, grabbed,
            far: picture.Length() >= 24f * page * 16.6f / 900f));
        return place.PutDown(registry.Definitions, placed, mover, pointed, raised, turn);
    }

    /// <summary>The highest place of a part's top, seen straight from above, nearest to the bench's middle.</summary>
    private static PointedSurface Highest(IWorkshopInstance stand) =>
        (from x in Enumerable.Range(-20, 41)
         from z in Enumerable.Range(-20, 41)
         let seen = RuntimeTestServices.Placement.Under([stand], new(99), new(x * .1f, 20f, z * .1f), Vector3.Down)!.Value
         where seen.Face == PointedFace.Top
         orderby -MathF.Round(seen.Point.Y, 2), x * x + z * z
         select seen).First();

    private static Vector3[] SmallDrags()
    {
        var right = Look.Cross(Vector3.Up).Normalized();
        var up = right.Cross(Look).Normalized();
        return [right * .15f, right * -.15f, up * .15f, up * -.15f];
    }

    /// <summary>A part in the middle of a narrow, a small or a round top, nudged by 8 pixels to each side, up, down and across: past the edge of
    /// the top the pointer is over the bench, but the part stays on the top. A clear drag off it takes the part down to the bench.
    /// failure: a small correction throws a ball 2 m down from a Wall, or a part on a Wall can never be taken off it.</summary>
    [Theory]
    [InlineData("wall", "ball")]
    [InlineData("wall", "domino")]
    [InlineData("domino", "ball")]
    [InlineData("domino", "domino")]
    [InlineData("pipe_bend_45", "ball")]
    [InlineData("pipe_bend_45", "domino")]
    public void ASmallDragNeverTakesAPartOffItsTop(string below, string above)
    {
        var registry = Registry();
        var (place, id, wrong) = (RuntimeTestServices.Placement, new PartId(above), new List<string>());
        var stand = Placed(new(below), 1, PutDown(new(below), new(0f, Bench, 0f), [], registry: registry));
        var top = Highest(stand);
        var made = place.PutDown(registry.Definitions, [stand], new(id, new(99), false), top, 0f, Quaternion.Identity);
        Assert.Equal(PlacementRefusal.None, made.Refusal);
        Assert.True(made.Position.Y > Bench + .5f, $"{above} on {below} stands at {made.Position}");
        var part = Placed(id, 2, made);

        var small = SmallDrags();
        foreach (var drag in small.Concat([.. from side in small.Take(2) from way in small.Skip(2) select (side + way) * .7071f]))
        {
            var nudged = Dragged(registry, [stand, part], part, drag);
            if (nudged.Refusal != PlacementRefusal.None || MathF.Abs(nudged.Position.Y - made.Position.Y) > .15f ||
                nudged.Position.DistanceTo(made.Position) > .5f) wrong.Add($"nudged by {drag}: {nudged.Position} {nudged.Refusal}, from {made.Position}");
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));

        var off = Dragged(registry, [stand, part], part, new Vector3(0f, Bench, 3f) - top.Point);
        var foot = PutDown(id, new(0f, Bench, 3f), [stand], registry: registry);
        Assert.InRange(off.Position.DistanceTo(foot.Position), 0f, .3f);
    }

    public enum TopShape { NarrowWall, WideWall, TurnedWall, Ramp, Bend45, Bend90, Funnel, Pusher }

    private static WorkshopGenericInstance Stand(TopShape shape, PartRegistry registry)
    {
        static WorkshopGenericInstance Standing(float depth, float turn) => WorkshopInput.Generic(RuntimeTestServices.Bundle, Wall, new(1),
            0f, Bench + 1f, 0f, 0f, MathF.Sin(turn * .5f), 0f, MathF.Cos(turn * .5f), WallFixture.Values(3f, 2f, depth));
        WorkshopGenericInstance Of(string part) => Placed(new(part), 1, PutDown(new(part), new(0f, Bench, 0f), [], registry: registry));
        return shape switch
        {
            TopShape.NarrowWall => Standing(.25f, 0f),
            TopShape.WideWall => Standing(2f, 0f),
            TopShape.TurnedWall => Standing(.25f, MathF.PI / 6f),
            TopShape.Ramp => Of("ramp"),
            TopShape.Bend45 => Of("pipe_bend_45"),
            TopShape.Bend90 => Of("pipe_bend_90"),
            TopShape.Funnel => Of("funnel"),
            TopShape.Pusher => Of("linear_pusher"),
            _ => throw new ArgumentOutOfRangeException(nameof(shape), shape, "Unknown top.")
        };
    }

    /// <summary>A part on a top is dragged slowly by up to 23 pixels of an upright phone's page, 412 wide for a picture 1440 wide: 1.45 m in
    /// the picture and 3.2 m on the level of its foot, far past the edge of every top here. It stays at the height of its place and
    /// follows the pointer along the edge. One step of the pointer is at most 0.11 m on that level, so the part, on its grid and round a
    /// corner, never moves more than half a metre at once. failure: it slides along the top and jumps back to its start, as a Motor
    /// did, which stands lifted over the pusher's barrel.</summary>
    [Theory]
    [InlineData(TopShape.NarrowWall, "ball")]
    [InlineData(TopShape.WideWall, "ball")]
    [InlineData(TopShape.TurnedWall, "ball")]
    [InlineData(TopShape.Ramp, "ball")]
    [InlineData(TopShape.Bend45, "ball")]
    [InlineData(TopShape.Bend90, "ball")]
    [InlineData(TopShape.Funnel, "ball")]
    [InlineData(TopShape.Pusher, "motor")]
    public void ASlowNudgeOnASmallPageNeverJumps(TopShape shape, string above)
    {
        var registry = Registry();
        var stand = Stand(shape, registry);
        var made = RuntimeTestServices.Placement.PutDown(registry.Definitions, [stand], new(new(above), new(99), false), Highest(stand), 0f, Quaternion.Identity);
        Assert.Equal(PlacementRefusal.None, made.Refusal);
        var part = Placed(new(above), 2, made);
        var right = Look.Cross(Vector3.Up).Normalized();
        var up = right.Cross(Look).Normalized();
        var wrong = new List<string>();
        for (var way = 0; way < 16; way++)
        {
            var (sin, cos) = MathF.SinCos(way * MathF.PI / 8f);
            var last = made.Position;
            for (var length = .05f; length < 1.46f; length += .05f)
            {
                var picture = (right * cos + up * sin) * length;
                var now = Dragged(registry, [stand, part], part, picture, page: 1440f / 412f);
                if (now.Refusal != PlacementRefusal.None || MathF.Abs(now.Position.Y - made.Position.Y) > LargestLift ||
                    now.Position.DistanceTo(last) > .5f) wrong.Add($"way {way} at {length:0.00}: {last} to {now.Position} {now.Refusal}");
                last = now.Position;
            }
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    /// <summary>A ball on the top of every part, straight and turned, is nudged by up to 23 pixels of an upright phone's page in 16 directions.
    /// Of all places on that top it takes the one at which it is nearest to the pointer as the player sees it, that is to the line of
    /// sight, to within one grid cell: a step along each axis, 0.14 m. The places come from a search of their own: a new ball is put down at every grid place seen
    /// straight from above. failure: over a Conveyor, a Cannon or a Wound spring the ball jumps up to 1.2 m along the top, past free
    /// places nearer to the pointer, because the part's foot or a collar beside the top was nearer still.</summary>
    [Fact]
    public void ANudgeTakesTheFreePlaceNearestToThePointerOnEveryPart()
    {
        var registry = Registry();
        var place = RuntimeTestServices.Placement;
        var sight = Look.Normalized();
        var right = Look.Cross(Vector3.Up).Normalized();
        var up = right.Cross(Look).Normalized();
        var (wrong, tops, fell) = (new List<string>(), 0, new HashSet<PartId>());
        foreach (var turn in new[] { 0f, MathF.PI / 6f })
            foreach (var id in registry.Definitions.Keys)
            {
                var stand = Placed(id, 1, place.PutDown(registry.Definitions, [], new(id, new(99), false), Pointed(new(0f, Bench, 0f), []), 0f,
                    new Quaternion(Vector3.Up, turn)));
                var highest = Highest(stand);
                var owner = highest.Owner;
                if (owner == default) continue;
                var made = place.PutDown(registry.Definitions, [stand], new(Ball, new(99), false), highest, 0f, Quaternion.Identity);
                if (made.Refusal != PlacementRefusal.None || made.Snap is not null) continue;
                var ball = Placed(Ball, 2, made);
                var below = place.Held([stand, ball], new(Ball, new(2), false), made.Position, Quaternion.Identity).Below;
                if (below.Owner != owner) { fell.Add(id); continue; }
                var foot = below.Point;
                var free = (from x in Enumerable.Range(-30, 61)
                            from z in Enumerable.Range(-30, 61)
                            let seen = place.Under([stand], new(99), new(x * .1f, 20f, z * .1f), Vector3.Down)!.Value
                            where seen.Face == PointedFace.Top && seen.Owner == owner && MathF.Abs(seen.Point.Y - foot.Y) <= .15f
                            let put = place.PutDown(registry.Definitions, [stand], new(Ball, new(99), false), seen, 0f, Quaternion.Identity)
                            where put.Refusal == PlacementRefusal.None && new Vector2(put.Position.X - seen.Point.X, put.Position.Z - seen.Point.Z).Length() < Touching
                            select seen.Point).Append(foot).ToArray();
                // Exactly on the edge of a step, as at a Weight tray's rim, a ray from far above and one from near by may see two heights.
                bool OnStep(Vector3 point) => Array.Exists([new Vector3(1f, 0f, 1f), new(1f, 0f, -1f), new(-1f, 0f, 1f), new(-1f, 0f, -1f)],
                    aside => MathF.Abs(place.Under([stand], new(99), new Vector3(point.X, 20f, point.Z) + aside * .01f, Vector3.Down)!.Value.Point.Y -
                        point.Y) > .05f);
                tops++;
                for (var way = 0; way < 16; way++)
                {
                    var (sin, cos) = MathF.SinCos(way * MathF.PI / 8f);
                    for (var length = .1f; length < 1.46f; length += .15f)
                    {
                        var picture = (right * cos + up * sin) * length;
                        float Away(Vector3 point) => (point - foot - picture).Cross(sight).Length();
                        var now = Dragged(registry, [stand, ball], ball, picture, page: 1440f / 412f);
                        if (now.Snap is not null) continue;
                        // On the very edge a ray from straight above may meet the side, so the ball may be a grid cell beside the places found.
                        float Beside(Vector3 point) => new Vector2(point.X - now.Position.X, point.Z - now.Position.Z).Length();
                        var beside = free.MinBy(Beside);
                        var under = beside with { X = now.Position.X, Z = now.Position.Z };
                        var best = free.MinBy(Away);
                        if (now.Refusal != PlacementRefusal.None || Beside(beside) > .1f * MathF.Sqrt(2f) + Touching)
                            wrong.Add($"{id} turned {turn}, way {way} at {length:0.00}: {now.Position} {now.Refusal} is no place on the top");
                        // At the edge of a step the grid places on either side of it are as good.
                        else if (Away(under) > Away(best) + .1f * MathF.Sqrt(2f) + Touching && !(OnStep(best) && Beside(best) <= .1f * MathF.Sqrt(2f) + Touching))
                            wrong.Add($"{id} turned {turn}, way {way} at {length:0.00}: {under} is {Away(under):0.00} away, {best} only {Away(best):0.00}");
                    }
                }
            }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        Assert.True(tops > 60, $"{tops} tops tried");
        // Only a Capture cradle's highest floor lies at its wall, where a ball has no room and goes to the bench.
        Assert.Equal([Cradle], fell);
    }

    private static readonly PartId Cradle = new("cradle");

    /// <summary>A player who points at the middle of a Capture cradle's floor, or up to 10 cm beside it, where the walls do not hide the floor,
    /// puts the ball into the cradle: it stands on the cradle and not on the bench. failure: the ball goes to the bench beside the cradle, which is there to hold it.</summary>
    [Theory]
    [InlineData(0f)]
    [InlineData(MathF.PI / 6f)]
    public void ABallPointedAtACradlesSeatGoesIntoTheCradle(float turn)
    {
        var place = RuntimeTestServices.Placement;
        var definitions = Registry().Definitions;
        var cradle = Placed(Cradle, 1, place.PutDown(definitions, [], new(Cradle, new(99), false), Pointed(new(0f, Bench, 0f), []), 0f,
            new Quaternion(Vector3.Up, turn)));
        var middle = Assert.NotNull(place.Under([cradle], new(99), new(0f, 20f, 0f), Vector3.Down)).Point;
        foreach (var aside in new[] { Vector3.Zero, new(-.1f, 0f, 0f), new(0f, 0f, .05f), new(-.05f, 0f, -.05f) })
        {
            var made = PutDown(Ball, middle + aside, [cradle]);
            Assert.Equal(PlacementRefusal.None, made.Refusal);
            var below = place.Held([cradle, Placed(Ball, 2, made)], new(Ball, new(2), false), made.Position, Quaternion.Identity).Below;
            Assert.True(below.Owner == cradle.Id, $"pointed {aside} beside the middle, the ball stands at {made.Position}");
        }
    }

    /// <summary>A Domino dragged clearly away from its place and back near it, at a part it stood on or lay in: every place the game offers is one
    /// it then accepts. The scoop's box takes the place beside the start on the bench below; the turned Funnel's wall is a hair from the
    /// lifted Domino. failure: the player lets go and reads "A part would start inside a moving part or a hollow wall".</summary>
    [Theory]
    [InlineData("passive_impact_scoop", 0f, -.3f, .8f, 0f, true)]
    [InlineData("funnel", .5235988f, .2f, 20f, .2f, false)]
    public void ADraggedPartIsNeverOfferedAPlaceTheGameRefuses(string part, float turn, float x, float from, float z, bool left)
    {
        var registry = Registry();
        var place = RuntimeTestServices.Placement;
        var domino = new PartId("domino");
        var stand = Placed(new(part), 1, place.PutDown(registry.Definitions, [], new(new(part), new(99), false), Pointed(new(0f, Bench, 0f), []), 0f,
            new Quaternion(Vector3.Up, turn)));
        var below = Assert.NotNull(place.Under([stand], new(99), new(x, from, z), Vector3.Down));
        var made = place.PutDown(registry.Definitions, [stand], new(domino, new(99), false), below, 0f, Quaternion.Identity);
        IWorkshopInstance[] bench = [stand, Placed(domino, 2, made)];
        var mover = new SnapMover(domino, new(2), false);
        var (foot, raised) = place.Held(bench, mover, made.Position, Quaternion.Identity);
        var (wrong, moved) = (new List<string>(), 0);
        for (var aside = -.3f; aside <= .31f; aside += .1f)
            for (var away = -.3f; away <= .31f; away += .1f)
            {
                var grabbed = place.Grab(bench, new(2), foot.Point - Look * 20f, foot);
                // First far enough to end the nudge, with the pointer still over the part, then near the start.
                if (left) place.Under(bench, new(2), foot.Point + Vector3.Left * .4f - Look * 20f, Look, grabbed, far: true);
                var pointed = Assert.NotNull(place.Under(bench, new(2), foot.Point + new Vector3(aside, 0f, away) - Look * 20f, Look, grabbed));
                var offered = place.PutDown(registry.Definitions, bench, mover, pointed, raised, Quaternion.Identity);
                if (offered.Refusal != PlacementRefusal.None || offered.Position == made.Position) continue;
                moved++;
                if (Refusal(stand, Placed(domino, 2, offered)) is { } refused) wrong.Add($"by ({aside:0.0}, {away:0.0}) to {offered.Position}: {refused}");
            }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        Assert.True(moved > 5, $"{moved} places offered");
    }

    /// <summary>A long Wall's top is full of balls round the place pointed at, for more than the 2.5 m of one search. The ball in hand goes to the
    /// free end nearer to it. failure: it goes past that place back to its start.</summary>
    [Fact]
    public void ANudgeOnACrowdedTopStopsAtTheFreePlaceNearestToThePointer()
    {
        const float top = Bench + 1f;
        var registry = Registry();
        // Balls from x -4 to 1.6, the one in hand at 3.5: free from about 2.3 on.
        IWorkshopInstance[] bench = [Block(1, new(0f, Bench + .5f, 0f), new(8f, 1f, .3f)),
            .. Enumerable.Range(0, 9).Select(i => Placed(Ball, (ulong)i + 10, new(new(-4f + i * .7f, top + Radius, 0f), Quaternion.Identity, null, PlacementRefusal.None)))];
        var part = Placed(Ball, 2, new(new(3.5f, top + Radius, 0f), Quaternion.Identity, null, PlacementRefusal.None));
        // To x -2 on the level, as on a page drawn very small.
        var made = Dragged(registry, [.. bench, part], part, new(-5.5f, 0f, 0f), page: 100f);
        Assert.Equal(PlacementRefusal.None, made.Refusal);
        Assert.InRange(made.Position.Y, top + Radius - Touching, top + Radius + Touching);
        Assert.InRange(made.Position.X, 1.6f + Radius * 2f - .1f, 1.6f + Radius * 2f + .11f);
    }

    /// <summary>A Basketball stands on the bench behind every part in turn, from hidden to half in sight. A small drag moves it a
    /// little on the bench: 0.15 m up the picture is 0.3 m away from the player, and one grid step more. failure: the ball jumps 2 or 3 m
    /// to the front of the part, as behind a Pipe, whose far wall counted as the place pointed at.</summary>
    [Fact]
    public void ASmallDragBehindAnyPartMovesTheBallALittle()
    {
        var registry = Registry();
        var wrong = new List<string>();
        foreach (var id in registry.Definitions.Keys)
        {
            var before = Placed(id, 1, PutDown(id, new(.4f, Bench, .3f), [], registry: registry));
            for (var x = -.8f; x <= .8f; x += .2f)
            {
                var ball = Placed(Ball, 2, new(new(x, Bench + Radius, -1.4f), Quaternion.Identity, null, PlacementRefusal.None));
                foreach (var drag in SmallDrags())
                    if (Dragged(registry, [before, ball], ball, drag) is var made && (made.Refusal != PlacementRefusal.None ||
                        made.Position.DistanceTo(new(x, Bench + Radius, -1.4f)) > .45f))
                        wrong.Add($"behind {id} from x {x}, dragged {drag}: {made.Position} {made.Refusal}");
            }
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    /// <summary>A new part has no foot to be near: 0.2 m in the picture from the foot of a ball, on the edge of a low block before it, a new
    /// ball goes onto the block. failure: the rule for a small drag holds new parts back too.</summary>
    [Fact]
    public void ANewPartNearAnotherOnesFootGoesWhereThePointerIs()
    {
        const float top = Bench + .4f;
        var standing = Placed(Ball, 2, new(new(0f, Bench + Radius, 0f), Quaternion.Identity, null, PlacementRefusal.None));
        var made = PutDown(Ball, new(.4f, top, .9f), [Block(1, new(.4f, Bench + .2f, 1.15f), new(1.6f, .4f, .8f)), standing]);
        Assert.InRange(made.Position.DistanceTo(new(.4f, top + Radius, .9f)), 0f, Touching);
    }

    /// <summary>On a bench with some 25 different parts close together, no part moves while the pointer stays where it grabbed the part,
    /// held above its place or not. failure: a click that selects a part throws it aside.</summary>
    [Fact]
    public void OnACrowdedBenchAPartStaysWhereItIsGrabbed()
    {
        var registry = Registry();
        IWorkshopInstance[] machine = [];
        foreach (var id in registry.Definitions.Keys)
        {
            var next = machine.Length + 1;
            var made = PutDown(id, new(-6f + next % 7 * 2f, Bench, -3f + next % 5 * 1.5f), machine, next % 4 == 0 ? 1.5f : 0f, registry: registry);
            if (made.Refusal == PlacementRefusal.None) machine = [.. machine, Placed(id, (ulong)next, made)];
        }
        Assert.True(machine.Length >= 25, $"{machine.Length} parts on the bench");
        var wrong = machine.Select(part => (part.PartId, From: SnapSockets.Pose(part).Position, Made: Dragged(registry, machine, part, Vector3.Zero)))
            .Where(part => part.Made.Refusal != PlacementRefusal.None || part.Made.Position.DistanceTo(part.From) > .1f + Touching);
        Assert.True(!wrong.Any(), string.Join("\n", wrong));
    }

    /// <summary>A search that pauses after every step ends with the answer of one that does not, over a crowded bench and where there is
    /// no room. A search left for another place begins anew when the pointer comes back. failure: the preview shows another place than
    /// the click takes.</summary>
    [Fact]
    public void ASearchInPortionsGivesTheAnswerOfTheClick()
    {
        var registry = Registry();
        var portions = new PlacementPose(RuntimeTestServices.Core.Geometry, RuntimeTestServices.Bundle);
        IWorkshopInstance[] machine = [];
        foreach (var id in registry.Definitions.Keys.Take(30))
        {
            var next = machine.Length + 1;
            var made = PutDown(id, new(-6f + next % 7 * 2f, Bench, -3f + next % 5 * 1.5f), machine, registry: registry);
            if (made.Refusal == PlacementRefusal.None) machine = [.. machine, Placed(id, (ulong)next, made)];
        }
        // Two posts leave no room on the lower one, as in the test of the refusal above.
        IWorkshopInstance[] posts = [Block(1, new(0f, Bench + .5f, 0f), new(1.2f, 1f, 1.2f)), Block(2, new(0f, Bench + 1.5f, 0f), new(1f, 1f, 1f))];
        var (paused, refusedLate) = (0, 0);
        ComposedPlacement? Portion(PartId id, Vector3 target, IWorkshopInstance[] placed) => portions.PutDown(registry.Definitions, placed,
            new(id, new(99), false), Pointed(target, placed), 0f, Quaternion.Identity, TimeSpan.Zero);
        void Same(PartId id, Vector3 target, IWorkshopInstance[] placed)
        {
            var steps = 1;
            Portion(id, target, placed);
            Portion(id, new(6f, Bench, 3.5f), []); // The pointer leaves in the middle of the search and comes back.
            ComposedPlacement? answer;
            while ((answer = Portion(id, target, placed)) is null) steps++;
            Assert.Equal(PutDown(id, target, placed, registry: registry), answer);
            if (steps <= 20) return; // Not many more than for a free place under the pointer.
            paused++;
            if (answer.Value.Refusal == PlacementRefusal.NoRoom) refusedLate++;
        }
        foreach (var id in new[] { "ball", "pipe", "pipe_bend_90", "funnel" })
            for (var x = -6f; x <= 6f; x += 2f)
                for (var z = -3f; z <= 3f; z += 1.5f) Same(new(id), new(x, Bench, z), machine);
        Same(Ball, new(0f, Bench + 1f, .55f), posts);
        Assert.True(paused > 20 && refusedLate > 0, $"{paused} searches paused, {refusedLate} refused at the end");
    }

    /// <summary>What a search has learned about places is kept for the next pointer. A part that followed the pointer over a crowded bench, was
    /// turned there, or found the bench changed, gets the same place as one taken in hand just now. failure: the preview shows a place that
    /// was free for the part as it was turned before, or before another part stood there.</summary>
    [Fact]
    public void WhereThePointerCameFromDoesNotChangeThePlace()
    {
        var registry = Registry();
        IWorkshopInstance[] machine = [];
        foreach (var id in registry.Definitions.Keys.Take(30))
        {
            var next = machine.Length + 1;
            var made = PutDown(id, new(-6f + next % 7 * 2f, Bench, -3f + next % 5 * 1.5f), machine, registry: registry);
            if (made.Refusal == PlacementRefusal.None) machine = [.. machine, Placed(id, (ulong)next, made)];
        }
        IWorkshopInstance[] fewer = machine[..^5];
        var followed = new PlacementPose(RuntimeTestServices.Core.Geometry, RuntimeTestServices.Bundle);
        foreach (var name in new[] { "pipe", "funnel" })
            foreach (var (turn, bench) in new[] { (0f, machine), (45f, machine), (45f, fewer), (0f, machine) })
            {
                var rotation = new Quaternion(Vector3.Up, Mathf.DegToRad(turn));
                for (var step = 0; step <= 40; step++)
                {
                    var target = new Vector3(-6f, Bench, -2f).Lerp(new(6f, Bench, 1f), step / 40f);
                    ComposedPlacement Ask(PlacementPose placement) => placement.PutDown(registry.Definitions, bench, new(new(name), new(99), false),
                        Pointed(target, bench), 0f, rotation);
                    Assert.Equal(Ask(new PlacementPose(RuntimeTestServices.Core.Geometry, RuntimeTestServices.Bundle)), Ask(followed));
                }
            }
    }

    /// <summary>The only room for a Pipe 1 m long is under the arch of a bend: walls fill the bench around it. Pointed at the arch's leg, the
    /// Pipe goes there. failure: "There is no room here", with a free place 1 m aside, because the bend counted as a
    /// solid box.</summary>
    [Fact]
    public void AnOnlyPlaceUnderAnArchIsFound()
    {
        var registry = Registry();
        var bend = Placed(new("pipe_bend_90"), 1, PutDown(new("pipe_bend_90"), new(0f, Bench, 0f), [], registry: registry));
        var right = SnapSockets.Pose(bend).Position.X;
        var middle = right - 1.7f;
        IWorkshopInstance[] placed =
        [
            bend, Block(2, new(middle, Bench + 1f, -1.95f), new(8f, 2f, 2f)), Block(3, new(middle, Bench + 1f, 1.95f), new(8f, 2f, 2f)),
            Block(4, new(middle - 1.7f, Bench + 1f, 0f), new(2f, 2f, 1.8f)), Block(5, new(right + 1.3f, Bench + 1f, 0f), new(2f, 2f, 1.8f))
        ];
        var pipe = new SnapMover(new("pipe"), new(99), false, new InstanceParameterCollection([new(new ParameterId("length"), 1f)]));
        var made = RuntimeTestServices.Placement.PutDown(registry.Definitions, placed, pipe,
            new(new(middle + 1.2f, Bench, 0f), default, PointedFace.Top, Vector3.Back), 0f, Quaternion.Identity);
        Assert.Equal(PlacementRefusal.None, made.Refusal);
        Assert.InRange(made.Position.X, middle - .5f, middle + 1.1f);
        Assert.InRange(made.Position.Y, Bench, Bench + 1f);
    }

    /// <summary>Pointed at a Basket's floor or at the inside of its back wall, a ball stands on that floor: the opening is 1.38 m wide,
    /// twice the ball. failure: the ball lands on the bench in front of the Basket.</summary>
    [Fact]
    public void ABallPointedIntoABasketStandsInIt()
    {
        var registry = Registry();
        var basket = Placed(new("basket"), 1, PutDown(new("basket"), new(0f, Bench, 0f), [], registry: registry));
        // Further right, the near wall, 1 m high, hides the inside: the pointer is then on the Basket's outside.
        foreach (var target in new Vector3[]
        {
            new(-.6f, Bench + .15f, -.4f), new(-.45f, Bench + .15f, -.4f), new(-.3f, Bench + .15f, -.4f),
            new(-.6f, Bench + .4f, -.69f), new(-.3f, Bench + .4f, -.69f), new(-.1f, Bench + .4f, -.69f)
        })
        {
            var made = PutDown(Ball, target, [basket], registry: registry);
            Assert.Equal(PlacementRefusal.None, made.Refusal);
            Assert.InRange(made.Position.X, -.36f, .36f);
            Assert.InRange(made.Position.Z, -.36f, .36f);
            Assert.InRange(made.Position.Y, Bench + Radius, Bench + Radius + .25f);
        }
    }

    /// <summary>Clicked anywhere on the shoulder of a Weight, straight or turned, a part with a hollow in it stands there, over the handle
    /// where that is below it, and the game takes it. Pointed at the shoulder below the middle of the handle, it goes to the foot, and the
    /// game takes that too. failure: it is put 7 to 15 cm into the handle, and the Run is refused, or it goes to the bench 1.1 m away
    /// although it has room where the player points.</summary>
    [Theory]
    [InlineData("pipe_bend_45", 0f)]
    [InlineData("pipe_bend_45", 30f)]
    [InlineData("pipe_bend_90", 0f)]
    [InlineData("pipe_bend_90", 30f)]
    [InlineData("ball_detector", 0f)]
    [InlineData("ball_detector", 30f)]
    [InlineData("powered_gate", 0f)]
    [InlineData("powered_gate", 30f)]
    public void APartClickedOntoAWeightsShoulderStandsThere(string part, float turned)
    {
        var registry = Registry();
        var weight = Placed(new("weight"), 1, new(new(0f, Bench, 0f), new(Vector3.Up, Mathf.DegToRad(turned)), null, PlacementRefusal.None));
        for (var x = -8; x <= 8; x++)
            for (var z = -8; z <= 8; z++)
            {
                var target = new Vector3(x * .04f - .002f, .099f, z * .04f - .007f);
                var pointed = Pointed(target, [weight]);
                var spot = pointed.Point with { Y = 0f };
                var made = PutDown(new(part), target, [weight], registry: registry);
                Assert.Equal(PlacementRefusal.None, made.Refusal);
                Assert.True(Refusal(weight, Placed(new(part), 2, made)) is null, $"{part} at {target}: put at {made.Position}, which the game refuses");
                if (pointed.Face == PointedFace.Side || pointed.Point.Y < .05f || spot.Length() < .1f) continue;
                Assert.True((made.Position with { Y = 0f }).DistanceTo(spot) < .1f, $"{part} pointed at {pointed.Point} goes to {made.Position}");
            }
    }

    /// <summary>Put down at each other, both ways round and turned by every 5 degrees, two parts share no material. Every pair of their
    /// colliders is looked through at points 2 cm apart, closer than the 5 cm wall of a Pipe is thick. failure: a Pipe turned 65 degrees
    /// stands through a Wall with 55 litres of it inside, because no corner, edge or rim of the one is in the other, and the Run starts.</summary>
    [Theory]
    [InlineData("pipe", "wall")]
    [InlineData("wall", "pipe")]
    [InlineData("pipe_bend_45", "wall")]
    [InlineData("trampoline", "pipe")]
    [InlineData("conveyor", "funnel")]
    [InlineData("ramp", "ball_detector")]
    [InlineData("ball_detector", "ramp")]
    [InlineData("spring", "ball_detector")]
    [InlineData("conveyor", "ball_detector")]
    public void NoPartStandsInTheMaterialOfAnother(string part, string at)
    {
        var registry = Registry();
        var stand = Placed(new(at), 1, PutDown(new(at), new(0f, Bench, 0f), [], registry: registry));
        var shared = new List<string>();
        // Several of the points put the part down in the same place, which is looked through once.
        var seen = new HashSet<(Vector3, Quaternion)>();
        for (var turn = 0; turn < 360; turn += 5)
            foreach (var target in from x in new[] { -.9f, -.45f, 0f, .45f, .9f } from y in new[] { Bench, .2f, .88f } select new Vector3(x, y, .2f))
            {
                var made = RuntimeTestServices.Placement.PutDown(registry.Definitions, [stand], new(new(part), new(99), false), Pointed(target, [stand]), 0f,
                    new Quaternion(Vector3.Up, Mathf.DegToRad(turn)));
                if (made.Refusal == PlacementRefusal.None && seen.Add((made.Position, made.Rotation)) && Shared(stand, Placed(new(part), 2, made)) is { } point)
                    shared.Add($"{part} turned {turn} pointed at {target} stands at {made.Position}: {point} is in both");
            }
        Assert.Empty(shared);
    }

    /// <summary>A point more than 2 mm deep in the material of both parts, or none.</summary>
    private static System.Numerics.Vector3? Shared(IWorkshopInstance one, IWorkshopInstance other)
    {
        const float apart = .02f, deep = -.002f;
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle,
            new(new(1), WorkshopCadenceSettings.Default(), new([one, other])), new(1, 2));
        var bodies = scene.Bodies.ToArray().ToDictionary(body => body.Id);
        HollowPartner[] Of(ulong owner) => [.. scene.Colliders.ToArray().Where(collider => bodies[collider.Body].Owner.Value == owner &&
            collider.Participation == CuriousContraptions.Abstractions.CollisionParticipation.Enabled).Select(collider =>
            {
                var body = bodies[collider.Body];
                return CuriousContraptions.Simulation.WorkshopCollisionKernels.Partner(InitialOverlapAdmission.Pose(new CuriousContraptions.Simulation.SimBody
                {
                    Id = body.Id.Value, Motion = body.Motion, Px = (body.Cell.X + body.Local.X) / 16f, Py = (body.Cell.Y + body.Local.Y) / 16f,
                    Pz = (body.Cell.Z + body.Local.Z) / 16f, Qx = body.Rotation.X, Qy = body.Rotation.Y, Qz = body.Rotation.Z, Qw = body.Rotation.W
                }, collider));
            })];
        static System.Numerics.Vector3 End(HollowPartner shape, float way) => new(MaterialSupport.Point(shape, way * System.Numerics.Vector3.UnitX).X,
            MaterialSupport.Point(shape, way * System.Numerics.Vector3.UnitY).Y, MaterialSupport.Point(shape, way * System.Numerics.Vector3.UnitZ).Z);
        var others = Of(2);
        foreach (var a in Of(1))
            foreach (var b in others)
            {
                var (low, high) = (System.Numerics.Vector3.Max(End(a, -1f), End(b, -1f)), System.Numerics.Vector3.Min(End(a, 1f), End(b, 1f)));
                for (var x = low.X; x <= high.X; x += apart)
                    for (var y = low.Y; y <= high.Y; y += apart)
                        for (var z = low.Z; z <= high.Z; z += apart)
                            if (HollowContactQuery.SurfaceDistance(a, new(x, y, z), out _, out _) < deep &&
                                HollowContactQuery.SurfaceDistance(b, new(x, y, z), out _, out _) < deep) return new(x, y, z);
            }
        return null;
    }

    /// <summary>Pointed at any corner of the bench, every part, turned by any 5 degree step, is moved inside and accepted. failure: a Ramp
    /// turned 55 degrees reaches a hair past the edge, and up to 1.3 m from there the player reads that it is outside the bench.</summary>
    [Fact]
    public void AtTheBenchsCornersEveryPartIsMovedInside()
    {
        var registry = Registry();
        var refused = new List<string>();
        foreach (var part in registry.Definitions.Keys)
            for (var turn = 0; turn < 360; turn += 5)
                foreach (var corner in new Vector3[] { new(-6.99f, Bench, -3.99f), new(6.99f, Bench, -3.99f), new(-6.99f, Bench, 3.99f), new(6.99f, Bench, 3.99f) })
                {
                    var made = RuntimeTestServices.Placement.PutDown(registry.Definitions, [], new(part, new(99), false), Pointed(corner, []), 0f,
                        new Quaternion(Vector3.Up, Mathf.DegToRad(turn)));
                    if (made.Refusal != PlacementRefusal.None) refused.Add($"{part} turned {turn} at {corner}: {made.Refusal}");
                }
        Assert.Empty(refused);
    }

    /// <summary>A 1 m post on a 1.2 m wide block leaves a rim 0.1 m wide. Pointed at the rim, a ball has no room on the block, and says
    /// so. failure: it stands on the post, which the pointer is not on, or half inside it.</summary>
    [Fact]
    public void APartWithNoRoomOnTheTopPointedAtIsRefused()
    {
        var placed = new IWorkshopInstance[]
        {
            Block(1, new(0f, Bench + .5f, 0f), new(1.2f, 1f, 1.2f)), Block(2, new(0f, Bench + 1.5f, 0f), new(1f, 1f, 1f))
        };
        Assert.Equal(PlacementRefusal.NoRoom, PutDown(Ball, new(0f, Bench + 1f, .55f), placed).Refusal);
    }

    /// <summary>The quick check that stands before the exact one for two hollow shapes never contradicts it: over 2,700 poses of a pipe's
    /// wall, a Funnel's cone and a bend's arc against each other, from far apart to deep inside each other. It leaves a close case open,
    /// and settles more than half. failure: a part is put down through a thin wall and the game refuses it, or a free place counts as taken.</summary>
    [Fact]
    public void TheQuickCheckNeverContradictsTheExactOne()
    {
        var (geometry, placement) = (RuntimeTestServices.Core.Geometry, RuntimeTestServices.Placement);
        var (x, y, z) = (System.Numerics.Vector3.UnitX, System.Numerics.Vector3.UnitY, System.Numerics.Vector3.UnitZ);
        HollowPartner[] shapes =
        [
            new(ColliderShapeKind.Tube, default, x, y, z, .7f, .65f, 1.89f, 0f), new(ColliderShapeKind.Frustum, default, x, y, z, 1.35f, .05f, .9f, .7f),
            new(ColliderShapeKind.Torus, default, x, y, z, 2.4f, .65f, .7f, MathF.PI / 4f)
        ];
        float[] reaches = [2.1f, 1.7f, 3.2f];
        var random = new Random(24);
        System.Numerics.Vector3 Any(float most) => new System.Numerics.Vector3(random.NextSingle() - .5f, random.NextSingle() - .5f, random.NextSingle() - .5f) * 2f * most;
        var (wrong, apart, joined, open) = (new List<string>(), 0, 0, 0);
        for (var hollow = 0; hollow < shapes.Length; hollow++)
            for (var other = 0; other < shapes.Length; other++)
                for (var i = 0; i < 300; i++)
                {
                    var turn = System.Numerics.Quaternion.Normalize(new(Any(1f), random.NextSingle() + .1f));
                    System.Numerics.Vector3 Turned(System.Numerics.Vector3 axis) => System.Numerics.Vector3.Transform(axis, turn);
                    var solid = shapes[hollow];
                    var moved = shapes[other] with { Position = Any(reaches[hollow] * .8f), U0 = Turned(x), U1 = Turned(y), U2 = Turned(z) };
                    var at = new Vector3(moved.Position.X, moved.Position.Y, moved.Position.Z);
                    var (low, high) = ((at - Vector3.One * reaches[other]).Max(-Vector3.One * reaches[hollow]), (at + Vector3.One * reaches[other]).Min(Vector3.One * reaches[hollow]));
                    var exact = geometry.HollowOverlaps(moved, new(solid.Shape, solid.Position, solid.U0, solid.U1, solid.U2, solid.Radius, solid.Hx, solid.Hy, solid.Hz),
                        placement.ContactSlop * .5f);
                    switch (placement.SurelyApart(moved, solid, low, high))
                    {
                        case null: open++; break;
                        case true: apart++; if (exact) wrong.Add($"{moved} is said to be apart from {solid.Shape}"); break;
                        case false: joined++; if (!exact) wrong.Add($"{moved} is said to be in {solid.Shape}"); break;
                    }
                }
        Assert.True(wrong.Count == 0, $"{wrong.Count} wrong\n{string.Join("\n", wrong.Take(20))}");
        Assert.True(apart > 100 && joined > 100 && open < apart + joined, $"{apart} apart, {joined} joined, {open} open");
    }

    /// <summary>With the pointer on the side of a Wall and every place before that side taken, a ball goes to the free bench behind the
    /// Wall, 0.6 m from its foot. failure: "There is no room here", with free bench close by.</summary>
    [Fact]
    public void APartGoesBehindWhenTheSidePointedAtIsFull()
    {
        var placed = new IWorkshopInstance[]
        {
            // Before the Wall, a block fills the bench up to its front edge.
            Block(1, new(0f, Bench + 1f, 2f), new(6f, 2f, .2f)), Block(2, new(0f, Bench + .2f, 3.2f), new(8f, .4f, 2f))
        };
        var made = PutDown(Ball, new(0f, Bench + 1.5f, 2.1f), placed);
        Assert.Equal(PlacementRefusal.None, made.Refusal);
        Assert.InRange(made.Position.Y, Bench + Radius - Touching, Bench + Radius + Touching);
        Assert.InRange(made.Position.DistanceTo(new(0f, Bench + Radius, 2f)), 0f, 1f);
    }

    /// <summary>The preview asks for a place on every frame. Architecture guard (spec-lesson-goal-hotfix section 9): among 30 parts one
    /// place costs at most 100 exact tests of a solid against a hollow shape, whatever part is in hand, and at most 21 of two hollow shapes:
    /// 12, one for each pair at the place pointed at, and 9 for the way down to what is below it, which looks 0.05 m down and halves that
    /// seven times. An unchanged pointer, part and bench cost none at all. The count does not bound the longest frame, because the search
    /// pauses only between tests. Native Debug, one test with a solid: 0.002 ms in the middle, 0.17 ms for 99 of 100, 3 ms at most; of two
    /// hollow shapes: 0.010, 2.3 and 104 ms.
    /// failure: a held Pipe costs hundreds of them on every frame, and the page stands still.</summary>
    [Fact]
    public void AHeldPartCostsFewHollowTestsAmongThirtyParts()
    {
        var registry = Registry();
        var geometry = new CountingGeometry(RuntimeTestServices.Core.Geometry);
        var placement = new PlacementPose(geometry, RuntimeTestServices.Bundle);
        IWorkshopInstance[] machine = [];
        foreach (var id in registry.Definitions.Keys.Take(30))
        {
            var next = machine.Length + 1;
            var made = PutDown(id, new(-6f + next % 7 * 2f, Bench, -3f + next % 5 * 1.5f), machine, registry: registry);
            if (made.Refusal == PlacementRefusal.None) machine = [.. machine, Placed(id, (ulong)next, made)];
        }
        Assert.True(machine.Length >= 25, $"{machine.Length} parts on the bench");
        var dearest = (Tests: 0, Where: "");
        foreach (var id in new[] { "pipe", "pipe_bend_45", "pipe_bend_90", "funnel", "cannon", "ball" })
            for (var x = -6f; x <= 6f; x += .5f)
                for (var z = -3f; z <= 3f; z += .5f)
                {
                    var target = new Vector3(x, Bench, z);
                    geometry.CountAgain();
                    var pointed = Assert.NotNull(placement.Under(machine, new(99), target - Look * 20f, Look));
                    var mover = new SnapMover(new(id), new(99), false);
                    var made = placement.PutDown(registry.Definitions, machine, mover, pointed, 0f, Quaternion.Identity);
                    if (geometry.HollowTests > dearest.Tests) dearest = (geometry.HollowTests, $"{id} at {target}");
                    Assert.True(geometry.HollowPairs <= 21, $"{id} at {target}: {geometry.HollowPairs} hollow pairs");
                    geometry.CountAgain();
                    Assert.Equal(made, placement.PutDown(registry.Definitions, machine, mover, pointed, 0f, Quaternion.Identity));
                    Assert.Equal(0, geometry.HollowTests);
                }
        Assert.True(dearest.Tests <= 100, $"{dearest.Where}: {dearest.Tests} hollow tests");
    }

    /// <summary>A bend is nudged on top of a bend, where the lift is looked for between two hollow parts. Architecture guard
    /// (spec-lesson-goal-hotfix section 9): the search pauses often enough that no portion of it makes more than 4 hollow tests, or more than
    /// one of two hollow shapes. Here one takes up to about 2 ms, and the search has 8 ms in a frame. failure: one call makes 17 of them
    /// and holds the page for 37 ms.</summary>
    [Fact]
    public void ANudgeOfABendOnABendPausesBetweenItsHollowTests()
    {
        var registry = Registry();
        var geometry = new CountingGeometry(RuntimeTestServices.Core.Geometry);
        var place = new PlacementPose(geometry, RuntimeTestServices.Bundle);
        var bend = new PartId("pipe_bend_90");
        var stand = Placed(bend, 1, PutDown(bend, new(0f, Bench, 0f), [], registry: registry));
        var made = place.PutDown(registry.Definitions, [stand], new(bend, new(99), false), Highest(stand), 0f, Quaternion.Identity);
        IWorkshopInstance[] bench = [stand, Placed(bend, 2, made)];
        var mover = new SnapMover(bend, new(2), false);
        var (foot, raised) = place.Held(bench, mover, made.Position, Quaternion.Identity);
        var (tests, pairs, moved) = (0, 0, 0);
        for (var way = 0; way < 16; way++)
            for (var length = .1f; length < 1.5f; length += .2f)
            {
                var (sin, cos) = MathF.SinCos(way * MathF.PI / 8f);
                var pointed = Assert.NotNull(place.Under(bench, new(2), foot.Point + new Vector3(cos, 0f, sin) * length - Look * 20f, Look,
                    place.Grab(bench, new(2), foot.Point - Look * 20f, foot)));
                ComposedPlacement? answer = null;
                while (answer is null)
                {
                    geometry.CountAgain();
                    answer = place.PutDown(registry.Definitions, bench, mover, pointed, raised, Quaternion.Identity, TimeSpan.Zero);
                    (tests, pairs) = (Math.Max(tests, geometry.HollowTests), Math.Max(pairs, geometry.HollowPairs));
                }
                if (answer.Value.Position != made.Position) moved++;
            }
        Assert.True(moved > 20, $"{moved} nudges moved the bend");
        Assert.True(tests <= 4 && pairs <= 1, $"one portion: {tests} hollow tests, {pairs} of two hollow shapes");
    }

    /// <summary>The production geometry, with its dearest question counted.</summary>
    private sealed class CountingGeometry(ICoreGeometry real) : ICoreGeometry
    {
        public int HollowTests { get; private set; }
        /// <summary>Those between two hollow shapes.</summary>
        public int HollowPairs { get; private set; }
        public void CountAgain() => (HollowTests, HollowPairs) = (0, 0);
        public float PlacementSlop => real.PlacementSlop;
        public float HollowReach(HollowSolidDeclaration declaration) => real.HollowReach(declaration);
        public System.Numerics.Vector3 HollowSupportNear(HollowSolidDeclaration declaration, System.Numerics.Vector3 direction, System.Numerics.Vector3 near) =>
            real.HollowSupportNear(declaration, direction, near);
        public bool HollowOverlaps(HollowPartner partner, HollowSolidDeclaration declaration, float slop)
        {
            HollowTests++;
            if (partner.Shape is ColliderShapeKind.Tube or ColliderShapeKind.Torus or ColliderShapeKind.Frustum) HollowPairs++;
            return real.HollowOverlaps(partner, declaration, slop);
        }
        public EvaluatedRopeRoute EvaluateRopeRoute(System.Numerics.Vector3 from, System.Numerics.Vector3 destination, ReadOnlySpan<RouteGuide> guides,
            ReadOnlySpan<System.Numerics.Vector3> marks, FallingEnds falling) => real.EvaluateRopeRoute(from, destination, guides, marks, falling);
        public float SurfaceDistance(HollowPartner partner, System.Numerics.Vector3 point, out System.Numerics.Vector3 surface,
            out System.Numerics.Vector3 outward) => real.SurfaceDistance(partner, point, out surface, out outward);
        public System.Numerics.Vector3[] DrawRope(RopeSpanRead span) => real.DrawRope(span);
    }

    /// <summary>A pointer ray that does not look down meets no bench. failure: a part is put down far behind the player.</summary>
    [Fact]
    public void ALevelRayMeetsNothing() =>
        Assert.Null(RuntimeTestServices.Placement.Under([], new(99), new(0f, 3f, 20f), Vector3.Forward));
}
