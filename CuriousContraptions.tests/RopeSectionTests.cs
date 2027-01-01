using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>How long the way of a rope is over its wheels. Every end hangs straight below the side of a wheel, so each way is a straight
/// height and a part of a circle of 0.4 m, the wheel's groove.</summary>
public sealed class RopeSectionTests
{
    private static readonly PortId Tie = new("Tie");
    private const float Groove = .4f, WheelHeight = 5f;
    /// <summary>1 cm, half a unit of the page in the opening view: a load pulled in by that is not seen to move. The straight distance to the top of the wheel is 0.2 m shorter for each leg.</summary>
    private const float Seen = .01f;

    private static WorkshopGenericInstance Part(string id, ulong body, float x, float y, float z) =>
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new(id), new(body), x, y, z, 0, 0, 0, 1);
    /// <summary>An anchor by the place of its eye.</summary>
    private static WorkshopGenericInstance Eye(ulong body, float x, float y, float z = 0) => Part("rope_anchor", body, x, y, z);
    private static WorkshopGenericInstance Wheel(ulong body, float x) => Part("pulley", body, x, WheelHeight, 0);
    private static WorkshopConnection Link(ulong source, ulong target, float length = 1f) =>
        new(new(source), Tie, new(target), Tie, WorkshopConnectionDomain.Rope, length);

    private static float[] Ways(WorkshopInstances parts, params WorkshopConnection[] links) => RopeSections.Ways(RuntimeTestServices.Core.Geometry,
        new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), parts, Connections: new(links)),
        Assert.Single(RopeTopology.Compile(links, end => DeclaredPorts.Current.Attachment(parts.Single(part => part.Id == end.Body).PartId, end.Socket))));

    private static void AssertWays(float[] expected, float[] actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++) Assert.InRange(actual[i], expected[i] - Seen, expected[i] + Seen);
    }

    /// <summary>The rope runs half round the wheel, and each leg has half of that arc. The order in which the legs are stored, and which
    /// end of a leg comes first, do not matter; nor does the length that they are stored with.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheWayOverAWheelIsItsStraightPiecesAndItsArc(bool turned)
    {
        var parts = new WorkshopInstances(Eye(1, -Groove, 2), Wheel(2, 0), Eye(3, Groove, 3));
        var ways = turned ? Ways(parts, Link(3, 2, 9f), Link(2, 1, 7f)) : Ways(parts, Link(1, 2), Link(2, 3));
        AssertWays([3 + MathF.PI * Groove / 2, 2 + MathF.PI * Groove / 2], ways);
    }

    /// <summary>A quarter turn on each of two wheels: the leg between them has half a quarter of both.</summary>
    [Fact]
    public void ALegBetweenTwoWheelsHasItsShareOfBothArcs()
    {
        var parts = new WorkshopInstances(Eye(1, -Groove, 2), Wheel(2, 0), Wheel(3, 3), Eye(4, 3 + Groove, 3));
        const float half = MathF.PI * Groove / 4;
        AssertWays([3 + half, 3 + 2 * half, 2 + half], Ways(parts, Link(1, 2), Link(2, 3), Link(3, 4)));
    }

    /// <summary>An end 2 m before the wheel: its straight piece is the slope of 3 m down and 2 m forward. The rope lies in the slanted plane
    /// through both ends and the wheel's centre. There it goes round the full turn, less the angle between the ends as seen from the centre
    /// and less what each straight piece covers. In the wheel's own flat plane it would be half a turn, 7 cm more for each leg.</summary>
    [Fact]
    public void AnEndBeforeTheWheelHasALongerWay()
    {
        var parts = new WorkshopInstances(Eye(1, -Groove, 2, 2), Wheel(2, 0), Eye(3, Groove, 3));
        Vector3 before = new(-Groove, -3, 2), beside = new(Groove, -2, 0);
        var between = MathF.Acos(Vector3.Dot(before, beside) / (before.Length() * beside.Length()));
        var arc = Groove * (MathF.Tau - between - MathF.Acos(Groove / before.Length()) - MathF.Acos(Groove / beside.Length()));
        AssertWays([MathF.Sqrt(13) + arc / 2, 2 + arc / 2], Ways(parts, Link(1, 2), Link(2, 3)));
    }

    /// <summary>A rope that ends at a wheel has no second side, so nothing says yet how it lies round it: it goes straight to the mark on
    /// the wheel's top.</summary>
    [Fact]
    public void AnUnfinishedRopeGoesStraightToTheWheelsMark()
    {
        var parts = new WorkshopInstances(Eye(1, -Groove, 2), Wheel(2, 0), Eye(3, Groove, 3));
        AssertWays([Vector2.Distance(new(-Groove, 2), new(0, WheelHeight + Groove))], Ways(parts, Link(1, 2)));
    }
}
