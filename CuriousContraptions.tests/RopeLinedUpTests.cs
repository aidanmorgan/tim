using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>The machines that a player builds first: parts put down at one depth, joined by a rope over a Pulley.</summary>
public sealed class RopeLinedUpTests
{
    private const int FifteenSeconds = 15 * 120;
    private const int ThirtySeconds = 30 * 120;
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

    /// <summary>A heavy Weight goes down and draws the light one up to the wheel, where it stays with its rope. On a wheel without flanks the
    /// light one slipped off the edge after 3 to 14 s and took the rope with it.</summary>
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
        Assert.True(LiesOver(reads[^1]), "The rope is off the wheel.");
        AssertClearOfTheWheel(world, reads);
    }

    /// <summary>A Hook, a Pulley and a Weight that a player puts down by eye, the Hook from a metre lower than the wheel to a metre higher:
    /// the Weight hangs over the wheel. It slid off within seconds. In the first two the straight line between the ends passes over the
    /// wheel without touching it; the rope was laid under the wheel and fell off it with the Weight.</summary>
    [Theory]
    [InlineData(-.3f, 0f)]
    [InlineData(-1f, .5f)]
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

    /// <summary>The player turns the Pulley: the Weight still hangs from the Hook over its wheel, for a wheel is round. A rope that takes its
    /// side from where the turned Pulley has its socket goes straight past under the wheel and falls off it with the Weight.</summary>
    [Theory]
    [InlineData(180f, .5f, 1f)]
    [InlineData(180f, 0f, 0f)]
    [InlineData(180f, 0f, .5f)]
    [InlineData(180f, -.5f, 1f)]
    [InlineData(135f, 0f, .5f)]
    [InlineData(-135f, 0f, .5f)]
    [InlineData(90f, 0f, 1f)]
    [InlineData(-90f, 0f, .5f)]
    public async Task AWeightHangsFromAHookOverATurnedPulley(float degrees, float hookLower, float weightLower)
    {
        var turned = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, degrees * MathF.PI / 180);
        await using var world = await WorkshopIntegrationHarness.Running(WheelRopes.Roped(
            Part("rope_anchor", 1, -2.4f, WheelHeight - hookLower), Pulley(2, 0, WheelHeight, 0, turned), Weight(3, 4, 1.5f, WheelHeight - weightLower)));
        var reads = await world.AdvanceIncludingCurrent(FifteenSeconds);
        Assert.True(LiesOver(reads[^1]), "The rope is off the wheel.");
        AssertClearOfTheWheel(world, reads);
    }

    /// <summary>Two equal Weights, both under the wheel and on the same side of it, or one under the other, hang over it, whichever was tied
    /// first and on either side. A rope that takes the short way between them lies against the wheel's side or misses it, and falls.</summary>
    [Theory]
    [InlineData(.1f, -1f, .2f, -2.5f)]
    [InlineData(-.1f, -1f, -.2f, -2.5f)]
    [InlineData(.1f, -1f, .1f, -2.5f)]
    [InlineData(-.1f, -1f, -.1f, -2.5f)]
    public async Task TwoWeightsOnOneSideHangOverThePulleyInEitherOrder(float upperX, float upperY, float lowerX, float lowerY)
    {
        var (upper, lower) = (new Vector3(upperX, upperY, 0), new Vector3(lowerX, lowerY, 0));
        foreach (var (first, last) in new[] { (upper, lower), (lower, upper) })
        {
            await using var world = await WorkshopIntegrationHarness.Running(WheelRopes.Roped(
                WheelRopes.Weight(1, first, 2), WheelRopes.Pulley(2, default), WheelRopes.Weight(3, last, 2)));
            var reads = await world.AdvanceIncludingCurrent(FifteenSeconds);
            Assert.True(LiesOver(reads[0]), $"Tied first at {first}: the rope is not laid over the wheel.");
            Assert.True(LiesOver(reads[^1]), $"Tied first at {first}: the rope is off the wheel.");
            AssertClearOfTheWheel(world, reads);
        }
    }

    /// <summary>The Hook stands straight above the Pulley and the Weight straight under it, so the rope goes down the side of the wheel.
    /// The Weight swings beside the wheel, sinks no more than the rope is longer for going round it, and gains no energy. Laid the long way,
    /// over the wheel and round it, the rope would be more than a metre longer and would let the Weight down by that.</summary>
    [Theory]
    [InlineData(1.5f)]
    [InlineData(3f)]
    public async Task AWeightHangsBesideAWheelThatStandsInTheWayOfItsRope(float hookHeight)
    {
        var weight = WheelRopes.Weight(3, new(0, -1.5f, 0), 4);
        await using var world = await WorkshopIntegrationHarness.Running(WheelRopes.Roped(
            WheelRopes.Anchor(1, new(0, hookHeight, 0)), WheelRopes.Pulley(2, default), weight));
        var reads = await world.AdvanceIncludingCurrent(FifteenSeconds);
        Assert.True(reads[0].Presentation.Ropes[0].Lay.Sweep > 0f, "The rope is not laid against the wheel.");
        Assert.True(reads.Min(read => WheelRopes.LastEye(read).Y) > -1.6f, "The Weight fell.");
        Assert.True(reads.Max(read => WheelRopes.Worth(read, weight)) < WheelRopes.Worth(reads[0], weight) + .01f, "The Weight gained energy.");
        AssertClearOfTheWheel(world, reads);
    }

    /// <summary>A Hook from .3 m to 1.5 m over the wheel's axis, and a Weight that stands as much as 5 cm to the side of it: the rope lies
    /// in the groove and stays. On a wheel without flanks the offset grows by itself, and the rope is off within seconds from .9 m up.</summary>
    [Theory]
    [InlineData(-1.2f, .3f, .05f)]
    [InlineData(-1.2f, .9f, .05f)]
    [InlineData(-2.4f, 1f, -.05f)]
    [InlineData(-1.2f, 1.5f, .05f)]
    [InlineData(-1.2f, 1f, 0f)]
    public async Task TheGrooveHoldsTheRopeOfAHookAboveTheWheel(float hookX, float above, float aside)
    {
        await using var world = await WorkshopIntegrationHarness.Running(WheelRopes.Roped(
            Part("rope_anchor", 1, hookX, WheelHeight + above), Pulley(2, 0, WheelHeight), Weight(3, 2, 1.2f, WheelHeight, aside)));
        var reads = await world.AdvanceIncludingCurrent(ThirtySeconds);
        Assert.True(LiesOver(reads[^1]), "The rope is off the wheel.");
        AssertClearOfTheWheel(world, reads);
    }

    /// <summary>What a groove does not hold: a wheel that stands across its rope, and a light Weight that a heavy one flings over the wheel
    /// and to its side.</summary>
    public enum Thrown { WheelAcross, FlungFromTheSide }

    /// <summary>The rope comes off, as from a real wheel, and nothing is thrown by it: the machine as a whole gains no energy. A rope that
    /// snaps off its wheel throws the 1 kg Weight at 4 to 6 m/s, which is 8 J or more; half a joule lifts it by 5 cm.</summary>
    [Theory]
    [InlineData(Thrown.WheelAcross)]
    [InlineData(Thrown.FlungFromTheSide)]
    public async Task ARopeThatComesOffTheWheelThrowsNothing(Thrown kind)
    {
        (WorkshopGenericInstance[] Rope, (WorkshopGenericInstance, float)[] Masses) machine;
        switch (kind)
        {
            case Thrown.WheelAcross:
                var hung = Weight(3, 1, 1.5f, WheelHeight);
                machine = ([Part("rope_anchor", 1, -2.4f, WheelHeight), Pulley(2, 0, WheelHeight, 0, Askew(46)), hung], [(hung, 1f)]);
                break;
            case Thrown.FlungFromTheSide:
                var (light, heavy) = (Weight(1, 1, -.6f, 1.2f, 1.2f), Weight(3, 8, 1, 3));
                machine = ([light, Pulley(2, 0, 4.4f), heavy], [(light, 1f), (heavy, 8f)]);
                break;
            default: throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown machine.");
        }
        var roped = WheelRopes.Roped(machine.Rope);
        var spin = WheelRopes.Spin(roped, [.. machine.Masses.Select(load => load.Item1)]);
        await using var world = await WorkshopIntegrationHarness.Running(roped);
        var reads = await world.AdvanceIncludingCurrent(FifteenSeconds);
        Assert.Contains(reads, read => LiesOver(read));
        Assert.False(LiesOver(reads[^1]), "The rope is still on the wheel.");
        var lowest = float.MaxValue;
        foreach (var read in reads)
        {
            var energy = WheelRopes.Energy(read, machine.Masses) + spin(read);
            lowest = MathF.Min(lowest, energy);
            Assert.True(energy < lowest + .5f, $"The machine gained {energy - lowest} J.");
        }
        AssertClearOfTheWheel(world, reads);
    }

    private static Quaternion Askew(float degrees) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, degrees * MathF.PI / 180f);

    public enum Crooked { PulleyTurned, Steep, BalloonInTheWind, WeightOnARamp, TwoWheelsLevel }

    private static (WorkshopGenericInstance[] Rope, WorkshopGenericInstance[] Beside) Machine(Crooked machine) => machine switch
    {
        Crooked.PulleyTurned => ([Part("rope_anchor", 1, -2.4f, WheelHeight), Pulley(2, 0, WheelHeight, 0, Askew(7)),
            Weight(3, 1, 1.5f, WheelHeight)], []),
        Crooked.Steep => ([Part("rope_anchor", 1, 1, 5.3f, -.6f), Pulley(2, 0, WheelHeight), Weight(3, 4, 1, .4f, .5f)], []),
        Crooked.BalloonInTheWind => ([Part("rope_anchor", 1, 3.4f, 3.4f), Pulley(2, 6.4f, 2),
            Part("balloon", 3, 3.4f, Bench + .37f, 0, null, ("mass", .5f), ("radius", .36f), ("bounce", .2f), ("buoyancy", 0), ("drag", .4f))],
            [Part("fan", 90, 1.6f, Bench + .5f, 0, null, ("supply", 0), ("powered", 1), ("force", 20), ("reach", 12), ("width", .85f))]),
        // In line with the wheel, which stands over the upper end of the slope.
        Crooked.WeightOnARamp => ([Part("rope_anchor", 1, 2, 3.2f, 1.2f), Pulley(2, 4, WheelHeight, 1.2f), Weight(3, 4, 5.9f, 2.1f, 1.2f)],
            [Part("ramp", 90, 5.8f, 1.7f, 1.2f, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -35 * MathF.PI / 180))]),
        Crooked.TwoWheelsLevel => ([Weight(1, 1, -3.2f, WheelHeight), Pulley(2, -2, WheelHeight), Pulley(3, 2, WheelHeight), Weight(4, 2, 3.2f, WheelHeight)], []),
        _ => throw new ArgumentOutOfRangeException(nameof(machine), machine, "Unknown machine.")
    };

    /// <summary>Machines that differ from a Weight hanging straight down in one way each, their parts put down at one depth or as crooked
    /// as the row says, keep their rope on every wheel.</summary>
    [Theory]
    [InlineData(Crooked.PulleyTurned)]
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

    /// <summary>A Weight and its partner stand .6 m over the wheel. The bench shows the way on which the Run begins, and the shown length is
    /// its length: over the wheel, straight from one to the other, whatever the partner is. Round under the wheel it would be more than
    /// .3 m longer. Reset shows it again, and a second Run ends like the first.</summary>
    [Theory]
    [InlineData(Partner.Weight)]
    [InlineData(Partner.Hook)]
    [InlineData(Partner.LiftingBalloon)]
    public async Task TheBenchShowsTheSideAndTheLengthThatTheRunBeginsWith(Partner partner)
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
        Assert.False(bench[0].Lay.Sweep > 0f, "The rope is drawn round the wheel, which stands clear below it.");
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

    /// <summary>A lower wheel hangs between a Hook and a higher wheel. The straight line between those two passes over it, yet the rope goes
    /// round under it, for it carries the wheel's load; over the higher wheel it goes down to the Weight.</summary>
    [Fact]
    public async Task ARopeGoesUnderAWheelThatHangsBetweenHigherOnes()
    {
        await using var world = await WorkshopIntegrationHarness.Building(WheelRopes.Roped(
            Part("rope_anchor", 1, 0, 4.2f), Pulley(2, .8f, 1.4f), Pulley(3, 2, 4.2f), Weight(4, 4, 3.4f, 2.6f)));
        var lower = world.Committed.Presentation.Ropes[0].Lay;
        Assert.True(lower.Sweep > 0f && WheelRopes.Side(lower).Y < 0f, "The rope does not go under the lower wheel.");
        Assert.True(LiesOver(world.Committed, 1), "The rope does not go over the higher wheel.");
    }

    /// <summary>What the player drags, and what the other end of the rope is tied to.</summary>
    public enum Drag { WeightAgainstAWeight, WeightAgainstAHook, HookAgainstAWeight }

    private static WorkshopConstruction Dragged(Drag drag, float above)
    {
        var (other, dragged) = drag switch
        {
            Drag.WeightAgainstAWeight => (Weight(1, 2, -1.2f, WheelHeight - .6f), Weight(3, 2, 1.2f, WheelHeight + above)),
            Drag.WeightAgainstAHook => (Part("rope_anchor", 1, -1.2f, WheelHeight), Weight(3, 2, 1.2f, WheelHeight + above)),
            Drag.HookAgainstAWeight => (Weight(1, 2, -1.2f, WheelHeight), Part("rope_anchor", 3, 1.2f, WheelHeight + above)),
            _ => throw new ArgumentOutOfRangeException(nameof(drag), drag, "Unknown drag.")
        };
        return WheelRopes.Roped(other, Pulley(2, 0, WheelHeight), dragged);
    }

    /// <summary>A Weight or a Hook is dragged up past the height of the wheel. No step of a centimetre changes the length of the rope that
    /// the bench draws by more than the step. With the grooves out of line it jumped by .16 m. By the old rule the rope went from over the
    /// wheel to under it, more than .3 m longer at once, as soon as the straight line between its ends was clear of the wheel.</summary>
    [Theory]
    [InlineData(Drag.WeightAgainstAWeight)]
    [InlineData(Drag.WeightAgainstAHook)]
    [InlineData(Drag.HookAgainstAWeight)]
    public async Task TheRopeDoesNotJumpWhileAnEndIsDraggedPastTheHeightOfTheWheel(Drag drag)
    {
        AssertNoJump(above => Dragged(drag, above), -.6f, 1f);
        // Without a jump it stays on the side where it is when the end is level with the wheel.
        await using var world = await WorkshopIntegrationHarness.Building(Dragged(drag, 0f));
        Assert.True(LiesOver(world.Committed), "The rope is not drawn over the wheel.");
    }

    private static void AssertNoJump(Func<float, WorkshopConstruction> machineAt, float from, float to)
    {
        float? before = null;
        for (var at = from; at <= to; at += .01f)
        {
            var length = machineAt(at).Connections.Sum(leg => leg.RopeLength!.Value);
            // The end moves .01 m, so the rope can be no more than that longer or shorter.
            if (before is { } last) Assert.True(MathF.Abs(length - last) < .02f, $"At {at} m the rope went from {last} to {length} m.");
            before = length;
        }
    }

    /// <summary>What the player drags while both ends of the rope are on the same side of the wheel.</summary>
    public enum SameSide { WeightUpPastAHook, HookUpPastAWeight, WeightUpPastAWeight, WeightSidewaysPastAWeight }

    private static WorkshopConstruction DraggedBeside(SameSide drag, float at)
    {
        var (other, dragged) = drag switch
        {
            SameSide.WeightUpPastAHook => (Part("rope_anchor", 1, -2.4f, WheelHeight), Weight(3, 4, -1.2f, WheelHeight + at)),
            SameSide.HookUpPastAWeight => (Weight(1, 4, -1.2f, WheelHeight - .6f), Part("rope_anchor", 3, -2.4f, WheelHeight + at)),
            SameSide.WeightUpPastAWeight => (Weight(1, 2, -1.2f, WheelHeight), Weight(3, 2, -1.3f, WheelHeight + at)),
            SameSide.WeightSidewaysPastAWeight => (Weight(1, 2, -1.2f, WheelHeight), Weight(3, 2, -1.2f + at, WheelHeight - 1)),
            _ => throw new ArgumentOutOfRangeException(nameof(drag), drag, "Unknown drag.")
        };
        return WheelRopes.Roped(other, Pulley(2, 0, WheelHeight), dragged);
    }

    /// <summary>One end is dragged past the other, both on the same side of the wheel. The rope stays round the wheel and no step of a
    /// centimetre changes its length by more than the step. It jumped by 2.7 to 3.9 m, from round the wheel to straight between the ends,
    /// as one end came in front of the other.</summary>
    [Theory]
    [InlineData(SameSide.WeightUpPastAHook)]
    [InlineData(SameSide.HookUpPastAWeight)]
    [InlineData(SameSide.WeightUpPastAWeight)]
    [InlineData(SameSide.WeightSidewaysPastAWeight)]
    public async Task TheRopeStaysRoundTheWheelWhileOneEndIsDraggedPastTheOther(SameSide drag)
    {
        AssertNoJump(at => DraggedBeside(drag, at), -1f, 1f);
        foreach (var at in new[] { -1f, 1f })
        {
            await using var world = await WorkshopIntegrationHarness.Building(DraggedBeside(drag, at));
            Assert.True(world.Committed.Presentation.Ropes[0].Lay.Sweep > 0f, $"At {at} m the rope passes the wheel.");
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
