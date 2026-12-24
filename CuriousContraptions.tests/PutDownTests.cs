using CuriousContraptions.Gpu;
using Godot;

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
    private static readonly PartId Ball = new("ball"), Wall = new("wall");
    private static readonly Vector3 Look = new(-.5f, -.46f, -.73f);

    private static WorkshopGenericInstance Block(ulong id, Vector3 centre, Vector3 size) => WorkshopInput.Generic(RuntimeTestServices.Bundle, Wall,
        new(id), centre.X, centre.Y, centre.Z, 0, 0, 0, 1, WallFixture.Values(size.X, size.Y, size.Z));

    private static ComposedPlacement PutDown(PartId part, Vector3 target, IWorkshopInstance[] placed, float raised = 0f,
        InstanceParameterCollection? parameters = null)
    {
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load();
        var placement = RuntimeTestServices.Placement;
        var mover = new SnapMover(part, new(99), false, parameters);
        var onto = Assert.NotNull(placement.Under(placed, mover.Body, target - Look * 20f, Look));
        return placement.PutDown(registry.Definitions, placed, mover, onto, raised, Quaternion.Identity);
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
        var (onto, held) = RuntimeTestServices.Placement.Held(placed, mover, made.Position, made.Rotation);
        var again = PutDown(Ball, onto, placed, held);
        Assert.InRange(again.Position.DistanceTo(made.Position), 0f, Touching);
    }

    /// <summary>A pointer ray that does not look down meets no bench. failure: a part is put down far behind the player.</summary>
    [Fact]
    public void ALevelRayMeetsNothing() =>
        Assert.Null(RuntimeTestServices.Placement.Under([], new(99), new(0f, 3f, 20f), Vector3.Forward));
}
