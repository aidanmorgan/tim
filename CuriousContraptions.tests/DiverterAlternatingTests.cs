using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using static CuriousContraptions.Tests.Machine;

namespace CuriousContraptions.Tests;

/// <summary>EL-164 Alternating diverter on the production Run, one test per row of its spec (docs/planning/elements/EL-164-alternating-ball-diverter.md §5).</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class DiverterAlternatingTests(NativeSceneFixture godot, ITestOutputHelper output)
{
    private const ulong Tray = 1, Power = 2, Shuttle = 3, Sender = 4, First = 5, Second = 6, Third = 7, GoldEye = 8, BlueEye = 9, GoldTally = 10, BlueTally = 11, Both = 12, Motor = 13, Stop = 14;
    private const float End = 28.5f, Same = 1f; // the blade's two end angles, and angles that read as the same (degrees)
    private static readonly Quaternion Tilt = Turn(Vector3.UnitZ, -8);
    private static readonly WorkshopConnection Supplied = Feed(Power, Tray);

    private static WorkshopGenericInstance Placed => Part("diverter_alternating", Tray, new(0, 2, 0));
    private static WorkshopGenericInstance Battery(ulong id = Power, bool on = true) => Part("battery", id, new(-6, 1 + id, 6), null, ("enabled", on ? 1f : 0f));
    private static Vector3 On(float along, float above, float across) => new Vector3(0, 2, 0) + Vector3.Transform(new(along, above, across), Tilt);

    /// <summary>The blade's angle from the middle (degrees): -28.5 while it closes the blue lane, 28.5 while it closes the gold one.</summary>
    private static float Angle(Machine machine)
    {
        var tip = Vector3.Transform(-Vector3.UnitX, Quaternion.Inverse(Tilt) * machine.Facing(Tray, 2));
        return MathF.Atan2(tip.Z, -tip.X) * 180f / MathF.PI;
    }

    /// <summary>A Reload shuttle that hands three waiting Cannonballs to the tray, one about every three seconds.</summary>
    private static IWorkshopInstance[] Source(int balls) =>
    [
        Part("reload_shuttle", Shuttle, new(-4.62f, 3.62f, 0)), Battery(Sender),
        .. new[]
        {
            Part("cannonball", First, new(-4.99f, 3.95f, .07f)), Part("cannonball", Second, new(-4.85f, 4.57f, -.07f)), Part("cannonball", Third, new(-5.1f, 5.11f, .18f))
        }.Take(balls)
    ];
    private static readonly WorkshopConnection[] Fed = [Feed(Sender, Shuttle), Feed(Sender, Shuttle, input: "AdvanceIn"), Feed(Sender, Shuttle, input: "ReturnedIn")];

    private static async Task<int> Lane(Machine machine, ulong ball)
    {
        Assert.True(await machine.Until(12 * Hz, () => machine.At(ball).X > 1.1f), $"ball {ball} is still at {machine.At(ball)}, the blade at {Angle(machine)}");
        return MathF.Sign(machine.At(ball).Z);
    }

    // A1, A3. A Reload shuttle feeds three balls: they take the gold, the blue and the gold lane. Without power all three take the gold one.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BallsTakeTheLanesInTurn(bool powered)
    {
        await using var machine = await Start([Placed, Battery(on: powered), .. Source(3)], [Supplied, .. Fed]);
        Assert.Equal(1, await Lane(machine, First));
        Assert.Equal(powered ? -1 : 1, await Lane(machine, Second));
        Assert.Equal(1, await Lane(machine, Third));
    }

    // A2. One ball asks for one swing, however long it lies in the lane beyond the line.
    [Fact]
    public async Task ABallParkedInItsLaneAsksForOneSwing()
    {
        await using var machine = await Start([Placed, Battery(), Part("ball", First, On(-1.4f, .35f, 0)), Part("wall", Stop, On(1.4f, .3f, .6f), Turn(Vector3.UnitY, 90))], Supplied);
        Assert.InRange(Angle(machine), -End - Same, -End + Same);
        Assert.True(await machine.Until(5 * Hz, () => Angle(machine) > End - Same), $"the blade stands at {Angle(machine)}");
        await machine.Advance(5 * Hz, () => Assert.InRange(Angle(machine), End - Same, End + Same));
        Assert.True(machine.At(First).X < 1.1f, $"the ball left to {machine.At(First)}");
    }

    // A4b. Parked, the blade's end stands behind the line of the inlet's walls, 0.48 m from the middle, so that no ball can rest against it
    // (failure: 4 cm inside that line, it holds a Pool ball in the corner for good when a Cannonball lies beside it).
    [Fact]
    public async Task TheParkedBladeLeavesTheInletClear()
    {
        await using var machine = await Start([Placed]);
        await machine.Advance(Hz / 4);
        var end = Vector3.Transform(new(-1.08f, 0, .03f), Quaternion.Inverse(Tilt) * machine.Facing(Tray, 2));
        Assert.True(end.Z < -.48f, $"the blade's end stands {-end.Z} m from the middle");
    }

    // A4. A ball that meets the blade while the ball before it still makes it swing stays outside the blade and leaves by a lane. The first ball
    // takes the gold lane. The second, 0.7 m behind, shares it, for the blade has hardly begun to turn; 1.6 m behind, it finds the swing done and
    // takes the blue one. At 1.1 m the blade meets it half way over, and either lane is right.
    [Theory]
    [InlineData(.7f, 1)]
    [InlineData(1.1f, null)]
    [InlineData(1.6f, -1)]
    public async Task ABallThatFollowsCloselyMeetsASolidBlade(float space, int? lane)
    {
        var end = On(-2.05f, .08f, 0);
        await using var machine = await Start([Placed, Battery(), Slope(Stop, end, 5, 4), Part("cannonball", First, OnSlope(end, 5, .4f, .32f)),
            Part("cannonball", Second, OnSlope(end, 5, .4f + space, .32f))], Supplied);
        var closest = float.MaxValue;
        Assert.True(await machine.Until(12 * Hz, () =>
        {
            var at = Vector3.Transform(machine.At(Second) - new Vector3(0, 2, 0), Quaternion.Inverse(machine.Facing(Tray, 2)));
            if (at.X is > -1.08f and < -.04f && at.Y is > 0 and < .41f) closest = MathF.Min(closest, MathF.Abs(at.Z));
            return machine.At(Second).X > 1.1f;
        }), $"the second ball is still at {machine.At(Second)}");
        output.WriteLine($"{space}: closest {closest:F3}, out at {machine.At(Second)}");
        Assert.True(closest > .32f + .03f - .02f, $"the ball's centre came {closest} m from the blade's middle");
        Assert.Equal(1, await Lane(machine, First));
        var took = await Lane(machine, Second);
        if (lane is { } right) Assert.Equal(right, took);
    }

    // A4c. The largest balls that the description promises take both lanes in turn and pass clear under the drum
    // (failure: a drum so low or so wide that a ball lifts against it or stops at it).
    [Fact]
    public async Task TheLargestBallsPassUnderTheDrum()
    {
        const float radius = .4f;
        var end = On(-2.05f, .08f, 0);
        await using var machine = await Start([Placed, Battery(), Slope(Stop, end, 5, 4), Part("tennis", First, OnSlope(end, 5, .5f, radius), null, ("radius", radius)),
            Part("tennis", Second, OnSlope(end, 5, 3.5f, radius), null, ("radius", radius))], Supplied);
        var scene = Godot.ResourceLoader.Load<Godot.PackedScene>("res://elements/DiverterAlternating/diverter_alternating.tscn").Instantiate();
        var (underside, rim) = (0f, 0f);
        try
        {
            var drum = scene.GetNode<Godot.MeshInstance3D>("Visual/Tray/Drum");
            var solid = Assert.IsType<Godot.CylinderMesh>(drum.Mesh);
            (underside, rim) = (drum.Position.Y - solid.Height / 2, solid.BottomRadius);
            Assert.Equal(.22f, drum.Position.X, 3);
        }
        finally { scene.Free(); }
        var under = new HashSet<ulong>();
        void Clear()
        {
            foreach (var ball in new[] { First, Second })
            {
                var at = Vector3.Transform(machine.At(ball) - new Vector3(0, 2, 0), Quaternion.Inverse(Tilt));
                if (new Vector2(at.X - .22f, at.Z).Length() > rim + radius) continue;
                under.Add(ball);
                Assert.True(at.Y + radius < underside, $"ball {ball} reaches {at.Y + radius} m, the drum starts at {underside} m");
            }
        }
        Assert.True(await machine.Until(12 * Hz, () => { Clear(); return machine.At(Second).X > 1.1f; }), $"the second ball is still at {machine.At(Second)}");
        Assert.Equal(1, MathF.Sign(machine.At(First).Z));
        Assert.Equal(-1, MathF.Sign(machine.At(Second).Z));
        Assert.Equal(2, under.Count);
    }

    // A5. A small machine that sorts and counts: a Ball detector behind each lane counts into its own Counter, and both Counters together
    // start the Motor. It runs after three balls, two gold and one blue, and not after two.
    [Theory]
    [InlineData(3, true)]
    [InlineData(2, false)]
    public async Task TwoCountersWaitForTheirShares(int balls, bool runs)
    {
        await using var machine = await Start([Placed, Battery(), .. Source(balls), Part("ball_detector", GoldEye, On(1.6f, .3f, .85f)), Part("ball_detector", BlueEye, On(1.6f, .3f, -.85f)),
            Part("counter", GoldTally, new(-5, 7, 6), null, ("target_count", 2f)), Part("counter", BlueTally, new(-5, 9, 6), null, ("target_count", 1f)),
            Part("both_gate", Both, new(-2, 8, 6)), Part("motor", Motor, new(1, 8, 6))],
            [Supplied, .. Fed, Signal(GoldEye, GoldTally), Signal(BlueEye, BlueTally), Feed(Sender, GoldTally), Feed(Sender, BlueTally), Feed(Sender, Both),
             Feed(GoldTally, Both, input: "FirstIn"), Feed(BlueTally, Both, input: "SecondIn"), Feed(Both, Motor)]);
        Assert.Equal(runs, await machine.Until(18 * Hz, () => machine.Spin(Motor, 1).Length() > 1f));
        Assert.All(Enumerable.Range(0, balls), i => Assert.True(machine.At(First + (ulong)i).X > 1.1f, $"ball {i} is at {machine.At(First + (ulong)i)}"));
    }

    // A6. Reset puts the blade back so that the gold lane is first again, with no ball remembered; the saved machine repeats it.
    [Fact]
    public async Task ResetAndASaveStartWithTheGoldLane()
    {
        var authored = Scene([Placed, Battery(), Part("ball", First, On(-1.4f, .35f, 0))], Supplied);
        Assert.Equal(authored, Reloaded(authored));
        await using var machine = await Start(Reloaded(authored));
        for (var run = 0; run < 2; run++)
        {
            Assert.Equal(1, await Lane(machine, First));
            Assert.True(await machine.Until(3 * Hz, () => Angle(machine) > End - Same), $"run {run}: the blade stands at {Angle(machine)}");
            await machine.Run.Reset();
            Assert.InRange(Angle(machine), -End - .1f, -End + .1f);
            await machine.Run.Run();
        }
    }

    // A7. A signal cannot power it.
    [Fact]
    public void ASignalIsRefusedAtThePowerSocket() => RefusesConnection([Placed, Part("switch", Stop, new(-4, 3, 0))], Signal(Stop, Tray, input: "PowerIn"));

    // The bar slides down the tray through 57 degrees of its 0.08 m gear.
    [Fact]
    public void ItsSliderIsTheAuthoredOne()
    {
        var along = Turn(Vector3.UnitZ, -90);
        AssertSlider("diverter_alternating", 0f, 57f * MathF.PI / 180f * .08f, 0f, 0f, new(.6532f, .69586f, 0), Tilt * along, along);
    }

    // The lamp is printed on the gearbox, the lane colours and the dotted lines on the floor, and both colours again on the drum's lid.
    [Fact]
    public void TheMarkingsArePrinted()
    {
        var up = Vector3.Transform(Vector3.UnitY, Tilt);
        var lid = 1.08f * up;
        AssertPrinted(godot, "diverter_alternating", [("Visual/Tray/Lamp", new(0, 0, .12f), Vector3.UnitZ), ("Visual/Tray/GoldLid", lid, up), ("Visual/Tray/BlueLid", lid, up), ("Visual/Tray/GoldStripe", Vector3.Zero, up),
            ("Visual/Tray/BlueStripe", Vector3.Zero, up), .. Enumerable.Range(0, 10).Select(i => ($"Visual/Tray/Dash{i}", Vector3.Zero, up))]);
    }
}
