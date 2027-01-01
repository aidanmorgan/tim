using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>The machines that a player builds first: parts put down at one depth, joined by a rope over a Pulley.</summary>
public sealed class RopeLinedUpTests
{
    private const int FifteenSeconds = 15 * 120;
    private const float WheelHeight = 3.4f;
    private const float Bench = -.46f;
    private static readonly PortId Tie = new("Tie");
    private static readonly PartId PulleyPart = new("pulley");

    private static WorkshopGenericInstance Part(string part, ulong id, float x, float y, float z = 0, Quaternion? turned = null, params (string Name, float Value)[] settings)
    {
        var q = turned ?? Quaternion.Identity;
        return WorkshopInput.Generic(RuntimeTestServices.Bundle, new(part), new(id), x, y, z, q.X, q.Y, q.Z, q.W,
            settings.Length == 0 ? null : new([.. settings.Select(set => new KeyValuePair<ParameterId, float>(new(set.Name), set.Value))]));
    }
    private static WorkshopGenericInstance Weight(ulong id, float mass, float x, float y, float z = 0) => WeightTests.Placed(id, x, y, z, mass);
    private static WorkshopGenericInstance Pulley(ulong id, float x, float y, float z = 0, Quaternion? turned = null) => Part("pulley", id, x, y, z, turned);

    /// <summary>Two Weights, 1.2 m to each side of a Pulley, their middles <paramref name="above"/> metres over its axis.</summary>
    private static WorkshopConstruction Lift(float left, float right, float above) => WheelRopes.Roped(
        Weight(1, left, -1.2f, WheelHeight + above), Pulley(2, 0, WheelHeight), Weight(3, right, 1.2f, WheelHeight + above));

    private static bool LiesOver(WorkshopRead read, int wheel = 0) =>
        read.Presentation.Ropes[wheel].Lay is { Sweep: > 0f } lay && WheelRopes.Side(lay).Y > 0f;

    /// <summary>Every kind of part that takes a rope, put down in front of the player at one depth and roped to a Weight, or over it between
    /// two, pulls in that depth: the rope and the wheel's turning do not leave it. An eye or a groove .12 or .18 m in front of its part, as
    /// they were, fails. The Hanging bucket's second tie is at its rim on purpose: a rope there tips the bucket.</summary>
    [Fact]
    public async Task PartsPutDownAtOneDepthAreRopedInOnePlane()
    {
        (string Part, PortId Port)[] ties = [.. from part in ConnectionBench.Delivered
            from port in DeclaredPorts.Current.Of(new PartId(part)).ToArray()
            where port.Domain == WorkshopConnectionDomain.Rope && (part, port.Id) != ("hanging_bucket", new PortId("TipTie"))
            select (part, port.Id)];
        Assert.NotEmpty(ties);
        foreach (var (part, port) in ties)
        {
            WorkshopGenericInstance tied = Part(part, 1, 0, WheelHeight), weight = Weight(2, 2, 3, WheelHeight), other = Weight(3, 2, -3, WheelHeight);
            var guides = DeclaredPorts.Current.Attachment(tied.PartId, port).Role == RopeAttachmentRole.Guide;
            WorkshopConnection[] links = [new(tied.Id, port, weight.Id, Tie, WorkshopConnectionDomain.Rope, 9f),
                .. guides ? new WorkshopConnection[] { new(other.Id, Tie, tied.Id, port, WorkshopConnectionDomain.Rope, 9f) } : []];
            await using var world = await WorkshopIntegrationHarness.Building(new(new(2), WorkshopCadenceSettings.Default(),
                new([tied, weight, other]), Connections: new(links)));
            foreach (var rope in world.Committed.Presentation.Ropes.ToArray())
            {
                // A tenth of the thickness of the rope: an offset that nobody sees and that moves no load sideways.
                Assert.True(MathF.Abs(rope.AttachmentA.Z) < .01f && MathF.Abs(rope.AttachmentB.Z) < .01f,
                    $"The rope of {part} {port} runs from depth {rope.AttachmentA.Z} to {rope.AttachmentB.Z}.");
                if (rope.Lay.Sweep > 0f)
                    Assert.True(MathF.Abs(rope.Lay.Centre.Z) < .01f && MathF.Abs(rope.Lay.Axis.Z) > .999f, $"{part} turns the rope out of its depth.");
            }
        }
    }

    /// <summary>Two equal Weights end over the wheel wherever they were put down, from .6 m under its axis to .6 m over it. The rope never
    /// passes through the wheel, and the Weights gain no energy. The rope slid off sideways within a second, or lay under the wheel and
    /// fell with its loads.</summary>
    [Theory]
    [InlineData(-.6f)]
    [InlineData(-.1f)]
    [InlineData(0f)]
    [InlineData(.1f)]
    [InlineData(.6f)]
    public async Task TwoEqualWeightsHangOverThePulley(float above)
    {
        await using var world = await WorkshopIntegrationHarness.Running(Lift(2, 2, above));
        var reads = await world.AdvanceIncludingCurrent(FifteenSeconds);
        Assert.True(LiesOver(reads[^1]), $"The rope is off the wheel; its ends are at {reads[^1].Presentation.Ropes[0].AttachmentA} and {WheelRopes.LastEye(reads[^1])}.");
        AssertClearOfTheWheel(world, reads);
        float Spent(WorkshopRead read) => WheelRopes.Energy(read,
            [.. world.Construction.Instances.OfType<WorkshopGenericInstance>().Where(part => part.PartId != PulleyPart).Select(part => (part, 2f))]);
        // A tenth of a joule lifts one Weight by 5 mm.
        Assert.True(reads.Max(Spent) < Spent(reads[0]) + .1f, "The Weights gained energy.");
    }

    /// <summary>A heavy Weight goes down and draws the light one up. The light one comes to the wheel and may knock the rope off; before
    /// that the rope stays over the wheel. A rope that slides off by itself lets go while both Weights are still more than a metre away.</summary>
    [Theory]
    [InlineData(-.6f)]
    [InlineData(-.1f)]
    [InlineData(0f)]
    [InlineData(.6f)]
    public async Task AHeavyWeightDrawsALightOneUpToThePulley(float above)
    {
        await using var world = await WorkshopIntegrationHarness.Running(Lift(1, 3, above));
        var reads = await world.AdvanceIncludingCurrent(FifteenSeconds);
        var axis = new Vector3(0, WheelHeight, 0);
        // The light Weight's eye stands .44 m from the axis when its top lies against the rope in the groove.
        var drawnUp = reads.FindIndex(read => Vector3.Distance(read.Presentation.Ropes[0].AttachmentA, axis) < .6f);
        Assert.True(drawnUp > 0, "The light Weight never came up to the wheel.");
        var lifted = reads[drawnUp].Presentation.Ropes;
        Assert.True(lifted[^1].AttachmentB.Y < lifted[0].AttachmentA.Y, "The heavy Weight did not go down.");
        Assert.True(LiesOver(reads[drawnUp]), "The rope was off the wheel before the light Weight came to it.");
        AssertClearOfTheWheel(world, reads);
    }

    /// <summary>A Hook, a Pulley and a Weight that a player puts down by eye, the Hook and the Weight up to half a metre lower than the
    /// wheel: the Weight hangs over the wheel. It slid off within seconds.</summary>
    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(0f, .1f)]
    [InlineData(0f, .5f)]
    [InlineData(.25f, .25f)]
    [InlineData(1f, 1f)]
    public async Task AWeightHangsFromAHookOverThePulley(float hookLower, float weightLower)
    {
        var machine = WheelRopes.Roped(Part("rope_anchor", 1, -2.4f, WheelHeight - hookLower), Pulley(2, 0, WheelHeight), Weight(3, 4, 1.5f, WheelHeight - weightLower));
        await using var world = await WorkshopIntegrationHarness.Running(machine);
        var reads = await world.AdvanceIncludingCurrent(FifteenSeconds);
        Assert.True(LiesOver(reads[^1]), "The rope is off the wheel.");
        AssertClearOfTheWheel(world, reads);
    }

    public enum Crooked { PulleyTurned, DrawnUpFromTheSide, Steep, BalloonInTheWind, WeightOnARamp, TwoWheelsLevel }

    private static (WorkshopGenericInstance[] Rope, WorkshopGenericInstance[] Beside) Machine(Crooked machine) => machine switch
    {
        Crooked.PulleyTurned => ([Part("rope_anchor", 1, -2.4f, WheelHeight), Pulley(2, 0, WheelHeight, 0, Quaternion.CreateFromAxisAngle(Vector3.UnitY, .8f)),
            Weight(3, 1, 1.5f, WheelHeight)], []),
        Crooked.DrawnUpFromTheSide => ([Weight(1, 1, -.6f, 1.2f, 1.2f), Pulley(2, 0, 4.4f), Weight(3, 8, 1, 3)], []),
        Crooked.Steep => ([Part("rope_anchor", 1, 1, 5.3f, -.6f), Pulley(2, 0, WheelHeight), Weight(3, 4, 1, .4f, .5f)], []),
        Crooked.BalloonInTheWind => ([Part("rope_anchor", 1, 3.4f, 3.4f), Pulley(2, 6.4f, 2),
            Part("balloon", 3, 3.4f, Bench + .37f, 0, null, ("mass", .5f), ("radius", .36f), ("bounce", .2f), ("buoyancy", 0), ("drag", .4f))],
            [Part("fan", 90, 1.6f, Bench + .5f, 0, null, ("supply", 0), ("powered", 1), ("force", 20), ("reach", 12), ("width", .85f))]),
        Crooked.WeightOnARamp => ([Part("rope_anchor", 1, 4.2f, 2.6f, -1.4f), Pulley(2, 7, 1.4f, -1.4f), Weight(3, 4, 5.2f, 3, 1.2f)],
            [Part("ramp", 90, 5.8f, 1.7f, 1.2f, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -35 * MathF.PI / 180))]),
        Crooked.TwoWheelsLevel => ([Weight(1, 1, -3.2f, WheelHeight), Pulley(2, -2, WheelHeight), Pulley(3, 2, WheelHeight), Weight(4, 2, 3.2f, WheelHeight)], []),
        _ => throw new ArgumentOutOfRangeException(nameof(machine), machine, "Unknown machine.")
    };

    /// <summary>Machines that are out of line in one way each keep their rope on every wheel, as they did before the parts were lined up;
    /// two level wheels lost it then.</summary>
    [Theory]
    [InlineData(Crooked.PulleyTurned)]
    [InlineData(Crooked.DrawnUpFromTheSide)]
    [InlineData(Crooked.Steep)]
    [InlineData(Crooked.BalloonInTheWind)]
    [InlineData(Crooked.WeightOnARamp)]
    [InlineData(Crooked.TwoWheelsLevel)]
    public async Task AMachineOutOfLineKeepsItsRopeOverTheWheels(Crooked kind)
    {
        var (rope, beside) = Machine(kind);
        var machine = WheelRopes.Roped(rope);
        await using var world = await WorkshopIntegrationHarness.Running(machine with { Instances = new([.. rope, .. beside]) });
        var reads = await world.AdvanceIncludingCurrent(FifteenSeconds);
        for (var wheel = 0; wheel + 2 < rope.Length; wheel++) Assert.True(LiesOver(reads[^1], wheel), $"The rope is off wheel {wheel + 1}.");
        AssertClearOfTheWheel(world, reads);
    }

    /// <summary>What is tied to the other end of the rope.</summary>
    public enum Partner { Weight, Hook, LiftingBalloon }

    /// <summary>Both ends stand .6 m over the wheel. The bench shows the side on which the Run begins, and the shown length is the length
    /// of that way. Two Weights will hang, so their rope runs over the wheel, straight from one to the other; a Hook holds and a balloon
    /// pulls up, so theirs goes round under it, which is more than .3 m longer. Reset shows it again, and a second Run ends like the
    /// first.</summary>
    [Theory]
    [InlineData(Partner.Weight, false)]
    [InlineData(Partner.Hook, true)]
    [InlineData(Partner.LiftingBalloon, true)]
    public async Task TheBenchShowsTheSideAndTheLengthThatTheRunBeginsWith(Partner partner, bool under)
    {
        const float high = WheelHeight + .6f;
        var left = partner switch
        {
            Partner.Weight => Weight(1, 2, -1.2f, high),
            Partner.Hook => Part("rope_anchor", 1, -1.2f, high),
            Partner.LiftingBalloon => Part("balloon", 1, -1.2f, high, 0, null, ("mass", .5f), ("radius", .36f), ("bounce", .2f), ("buoyancy", 16), ("drag", .4f)),
            _ => throw new ArgumentOutOfRangeException(nameof(partner), partner, "Unknown partner.")
        };
        var machine = WheelRopes.Roped(left, Pulley(2, 0, WheelHeight), Weight(3, 2, 1.2f, high));
        await using var world = await WorkshopIntegrationHarness.Building(machine);
        var bench = world.Committed.Presentation.Ropes.ToArray();
        Assert.Equal(under, bench[0].Lay.Sweep > 0f && WheelRopes.Side(bench[0].Lay).Y < 0f);
        var way = bench.Sum(rope => rope.Lay.Length + .4f * rope.Lay.Sweep);
        Assert.InRange(machine.Connections.Sum(leg => leg.RopeLength!.Value), way - .01f, way + .01f);
        await world.Run();
        Assert.Equal(bench, world.Committed.Presentation.Ropes.ToArray());
        var ended = LiesOver((await world.Advance(240))[^1]);
        await world.Reset();
        Assert.Equal(bench, world.Committed.Presentation.Ropes.ToArray());
        await world.Run();
        Assert.Equal(ended, LiesOver((await world.Advance(240))[^1]));
    }

    /// <summary>A Weight is dragged up past the height of the wheel, the other one hanging below. The rope that the bench draws follows
    /// it: no step of a centimetre changes its length at once by more than the step, and it stays over the wheel. With the grooves out of
    /// line its length jumped by .16 m. By the old rule it went from over the wheel to under it, .47 m longer at once, when the Weight was
    /// about .67 m over the wheel.</summary>
    [Fact]
    public async Task TheRopeDoesNotJumpWhileAWeightIsDraggedPastTheHeightOfTheWheel()
    {
        static WorkshopConstruction Dragged(float above) => WheelRopes.Roped(
            Weight(1, 2, -1.2f, WheelHeight - .6f), Pulley(2, 0, WheelHeight), Weight(3, 2, 1.2f, WheelHeight + above));
        float? before = null;
        for (var above = -.6f; above <= 1f; above += .01f)
        {
            var length = Dragged(above).Connections.Sum(leg => leg.RopeLength!.Value);
            // The end moves .01 m, so the rope can be no more than that longer or shorter.
            if (before is { } last) Assert.True(MathF.Abs(length - last) < .02f, $"{above} m over the wheel the rope went from {last} to {length} m.");
            before = length;
        }
        // The ties stand .42 m over the middles of the Weights and the wheel's radius is .4 m: from .67 m up the straight line between the
        // ties passes over the wheel without touching it.
        foreach (var above in (float[])[0f, .55f, .65f])
        {
            await using var world = await WorkshopIntegrationHarness.Building(Dragged(above));
            Assert.True(LiesOver(world.Committed), $"With the Weight {above} m over the wheel the rope is not drawn over it.");
        }
    }

    /// <summary>The line of the rope stays out of every wheel: nowhere is it nearer to the axis than the wheel's own radius while it is
    /// between the wheel's faces. 2 cm is two fifths of the thickness of the rope: less than that looks like lying on the wheel.</summary>
    private static void AssertClearOfTheWheel(WorkshopIntegrationHarness world, IReadOnlyList<WorkshopRead> reads)
    {
        foreach (var read in reads)
        {
            var ropes = read.Presentation.Ropes.ToArray();
            var spans = ropes.Select(RuntimeTestServices.Core.Geometry.DrawRope).ToArray();
            foreach (var wheel in ropes[..^1])
            {
                var part = Assert.Single(world.Construction.Instances.OfType<WorkshopGenericInstance>(), part => part.Id == wheel.BodyB);
                var (centre, back) = (new Vector3(part.Cell.X + part.Local.X, part.Cell.Y + part.Local.Y, part.Cell.Z + part.Local.Z) / 16f,
                    Quaternion.Conjugate(new(part.Rotation.X, part.Rotation.Y, part.Rotation.Z, part.Rotation.W)));
                foreach (var span in spans)
                    for (var i = 0; i + 1 < span.Length; i++)
                        Assert.True(Inside(Vector3.Transform(span[i] - centre, back), Vector3.Transform(span[i + 1] - centre, back)) < .02f,
                            "The rope passes through the wheel.");
            }
        }
    }

    /// <summary>How deep the piece from <paramref name="a"/> to <paramref name="b"/> runs into the drawn wheel, .285 m in radius and .17 m
    /// thick, whose axis is Z.</summary>
    private static float Inside(Vector3 a, Vector3 b)
    {
        var deep = 0f;
        // Every 2 cm, so that no more than the allowed depth can be missed.
        var steps = (int)(Vector3.Distance(a, b) / .02f) + 1;
        for (var i = 0; i <= steps; i++)
        {
            var at = Vector3.Lerp(a, b, i / (float)steps);
            deep = MathF.Max(deep, MathF.Min(.285f - new Vector2(at.X, at.Y).Length(), .085f - MathF.Abs(at.Z)));
        }
        return deep;
    }
}
