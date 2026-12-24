using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>Contract row Q13 (ENGINE-CAPABILITY-INSTANCES D15) on fixture parts no package matches: snap sockets are a declared list,
/// each with its own kind and capture. The fixture declares joinable sockets <c>a</c> (facing −X at −1 m) and <c>b</c> (facing +X at
/// 1 m) and a third, <c>drain</c> (facing −Y, 1 m below). The tube family's own snapping is <see cref="TubeMouthSnapTests"/>, and a
/// resized Pipe is <see cref="WorkshopPipeLengthTests"/>.</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class SnapSocketTests
{
    private static readonly PartId Placed = new("socket_target");
    private static readonly PartId Moved = new("socket_mover");
    private static readonly Vector3 At = new(0, 3, 0);

    /// <summary>EL-168's capture, 0.20 m, is the fixture's own. failure: the retired global 0.45 m capture → the socket 0.21 m off
    /// snaps; correct: only the one 0.19 m off does, and the mover's <c>a</c> lands on the target's <c>b</c>.</summary>
    [Theory]
    [InlineData(.19f, true)]
    [InlineData(.21f, false)]
    public void AJoinableSocketCapturesWithinItsDeclaredDistance(float offset, bool snaps)
    {
        var part = Sockets(SnapSocketKind.Outlet, .2f, 20f);
        var join = Find(part, part, new(2f + offset, 3f, 0f), Quaternion.Identity);
        Assert.Equal(snaps, join is not null);
        if (join is not { } joined) return;
        Assert.Equal((new GpuBodyId(1), new LocalSnapSocketId("b"), new LocalSnapSocketId("a")), (joined.TargetBody, joined.TargetSocket, joined.MoverSocket));
        // Joined, the mover's centre is 2 m from the target's: within 1 mm, against the 0.19 m of an unapplied join.
        Assert.InRange(joined.Position.DistanceTo(new(2f, 3f, 0f)), 0f, 1e-3f);
    }

    /// <summary>An outlet 0.01 m from a facing joinable socket, on its axis, never snaps, whether it is on the placed part or the moved
    /// one. Control: the same socket declared joinable snaps there. failure: the kind ignored → both snap.</summary>
    [Theory]
    [InlineData(SnapSocketKind.Outlet, true, false)]
    [InlineData(SnapSocketKind.Outlet, false, false)]
    [InlineData(SnapSocketKind.Joinable, true, true)]
    [InlineData(SnapSocketKind.Joinable, false, true)]
    public void AnOutletNeverSnaps(SnapSocketKind drain, bool drainIsPlaced, bool snaps)
    {
        var part = Sockets(drain, .2f, 20f);
        // Placed: the mover's b turns up to face the drain at (0, 2, 0). Moved: the mover's drain turns to −X, facing the placed b at
        // (1, 3, 0).
        var join = drainIsPlaced ? Find(part, part, new(0f, .99f, 0f), About(90f)) : Find(part, part, new(2.01f, 3f, 0f), About(-90f));
        Assert.Equal(snaps, join is not null);
        if (join is { } joined)
            Assert.Equal(new LocalSnapSocketId("drain"), drainIsPlaced ? joined.TargetSocket : joined.MoverSocket);
    }

    /// <summary>A pair captures within the smaller of its two distances and the smaller of its two angles, mover or target alike.
    /// failure: one side's capture alone decides, or the larger → one of the refused rows snaps. Controls: both captures wide enough
    /// snap at the same offset and turn.</summary>
    [Theory]
    [InlineData(.2f, .45f, 20f, 20f, .21f, 0f, false)]
    [InlineData(.45f, .2f, 20f, 20f, .21f, 0f, false)]
    [InlineData(.45f, .45f, 20f, 20f, .21f, 0f, true)]
    [InlineData(.45f, .45f, 10f, 20f, 0f, 15f, false)]
    [InlineData(.45f, .45f, 20f, 10f, 0f, 15f, false)]
    [InlineData(.45f, .45f, 20f, 20f, 0f, 15f, true)]
    public void APairCapturesWithinTheSmallerCapture(float moverDistance, float targetDistance, float moverDegrees, float targetDegrees,
        float offset, float turn, bool snaps)
    {
        var rotation = About(turn);
        // The mover's a socket at the target's b, offset along +X and turned about it.
        var position = new Vector3(1f + offset, 3f, 0f) - rotation * new Vector3(-1f, 0f, 0f);
        Assert.Equal(snaps, Find(Sockets(SnapSocketKind.Outlet, targetDistance, targetDegrees),
            Sockets(SnapSocketKind.Outlet, moverDistance, moverDegrees), position, rotation) is not null);
    }

    /// <summary>Two sockets of one placed part in the same pose tie on distance, angle and part, and the mover has one socket, so only the
    /// target socket's id can decide: the ordinally lower, <c>early</c>, wins whichever is declared first. failure: the tie left to the
    /// declaration order → <c>late</c> wins the row that declares it first.</summary>
    [Theory]
    [InlineData("late", "early")]
    [InlineData("early", "late")]
    public void TiedSocketsOfOnePartAreDecidedByTheLowerSocketId(string first, string second)
    {
        var join = Find(Facing(0f, 1f, first, second), Facing(180f, -1f, "only"), new(2.1f, 3f, 0f), Quaternion.Identity);
        Assert.Equal(new LocalSnapSocketId("early"), join!.Value.TargetSocket);
    }

    private static Quaternion About(float degrees) => new(Vector3.Back, Mathf.DegToRad(degrees));

    private static SocketLocator Locator(LocalSnapSocketId id, System.Numerics.Vector3 at, float facing)
    {
        var turn = About(facing);
        return new(id, at, new(turn.X, turn.Y, turn.Z, turn.W), .1f);
    }

    /// <summary>Joinable 0.20 m, 20° sockets, all in one pose at <paramref name="x"/>.</summary>
    private static SnapSocketPayload Facing(float degrees, float x, params string[] ids) =>
        new([.. ids.Select(id => new SnapSocketDescriptor(new(id), SnapSocketKind.Joinable, .2f, Mathf.DegToRad(20f)))], [])
        { SocketLocators = [.. ids.Select(id => Locator(new(id), new(x, 0f, 0f), degrees))] };

    private static SnapSocketPayload Sockets(SnapSocketKind drain, float distance, float degrees)
    {
        var angle = Mathf.DegToRad(degrees);
        LocalSnapSocketId a = new("a"), b = new("b"), third = new("drain");
        return new([new(a, SnapSocketKind.Joinable, distance, angle), new(b, SnapSocketKind.Joinable, distance, angle), new(third, drain, distance, angle)],
            [])
        { SocketLocators = [Locator(a, new(-1f, 0f, 0f), 180f), Locator(b, new(1f, 0f, 0f), 0f), Locator(third, new(0f, -1f, 0f), -90f)] };
    }

    private static PartDefinition Part(PartId id, SnapSocketPayload sockets)
    {
        var template = TestBundle.Entry(new("funnel"));
        return new(RuntimeTestServices.Bundle, id, id.Value, id.Value, ElementCategory.Motion, Colors.White, "res://elements/Funnel/icon.svg", null,
            template with { Metadata = template.Metadata with { Id = id.Value }, SnapSockets = sockets });
    }

    private static SnapJoin? Find(SnapSocketPayload target, SnapSocketPayload mover, Vector3 position, Quaternion rotation)
    {
        var definitions = new Dictionary<PartId, PartDefinition> { [Placed] = Part(Placed, target), [Moved] = Part(Moved, mover) };
        var (x, y, z) = (WorkshopInput.Position(At.X), WorkshopInput.Position(At.Y), WorkshopInput.Position(At.Z));
        IWorkshopInstance placed = new WorkshopGenericInstance(Placed, new(1), new(x.Cell, y.Cell, z.Cell), new(x.Local, y.Local, z.Local),
            CanonicalRotation.Identity, false) { Parameters = InstanceParameterCollection.Empty };
        return SnapSockets.Find(definitions, [placed], new SnapMover(Moved, new(2), false), position, rotation);
    }
}
