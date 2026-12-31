using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using static CuriousContraptions.Tests.Machine;

namespace CuriousContraptions.Tests;

/// <summary>EL-156 Single cam, EL-157 Double cam and EL-158 Hold cam on the production Run, one test per row of their specs (docs/planning/elements/,
/// section 5). A lift is read in metres above the place where the table stands at the start.</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class CamTests(NativeSceneFixture godot, ITestOutputHelper output)
{
    private const ulong Cam = 1, Power = 2, Motor = 3, Reverse = 4, Ball = 5;
    private const string Single = "eccentric_cam", Double = "twin_cam", Hold = "pausing_cam";
    public static readonly TheoryData<string> Cams = [Single, Double, Hold];
    // Contact slop and settling take a few millimetres. A lobe out of its place by a tenth of a turn is 0.04 m out on every one of the flanks.
    private const float Same = .02f;
    private static readonly WorkshopConnection Supplied = Feed(Power, Motor), Driven = Shaft(Motor, Cam);

    private static WorkshopGenericInstance Placed(string cam) => Part(cam, Cam, new(0, Bench + .08f, 0));
    private static WorkshopGenericInstance[] Drive(params (string, float)[] set) => [Part("battery", Power, new(-6, 3, 0)), Part("motor", Motor, new(-4, 2, 0), null, set)];

    private static float Rest(string cam) => cam == Single ? .725f : .68f;
    private static float Peak(string cam) => cam switch { Single => .15f, Double => .12f, _ => .1225f };
    private static int LiftsPerTurn(string cam) => cam == Double ? 2 : 1;
    private static float Lift(Machine machine, string cam) => machine.At(Cam, 1).Y - (Bench + .08f) - Rest(cam);

    /// <summary>How far the shaft stands from its first place, from 0 to a whole turn.</summary>
    private static float Angle(Machine machine)
    {
        var q = machine.Facing(Cam, 2);
        return (2 * MathF.Atan2(q.Z, q.W) + 2 * MathF.Tau) % MathF.Tau;
    }

    /// <summary>The height a flat foot has on the drawn outline, from the discs it is made of: the highest of centre height plus radius.</summary>
    private static float Outline(string cam, float angle)
    {
        var fromTop = MathF.Abs(angle - MathF.PI); // the lobe hangs straight down at the start
        return cam switch
        {
            Single => .3f + .075f * MathF.Cos(fromTop) - .225f,
            Double => .12f * MathF.Abs(MathF.Sin(angle)),
            _ => MathF.Max(0, .24f * MathF.Cos(MathF.Max(0, fromTop - MathF.PI / 4)) + .0625f - .18f)
        };
    }

    // C1, C5. The table goes up once a turn on the single and the hold cam and twice on the double cam, each time by the height of the lobe, in
    // both directions of turning (failure: a lobe too many or too few gives another count in three turns).
    [Theory]
    [InlineData(Single, false)]
    [InlineData(Single, true)]
    [InlineData(Double, false)]
    [InlineData(Double, true)]
    [InlineData(Hold, false)]
    [InlineData(Hold, true)]
    public async Task ItLiftsAsOftenAsItHasLobes(string cam, bool reversed)
    {
        WorkshopConnection[] wires = reversed ? [Supplied, Shaft(Motor, Reverse), Shaft(Reverse, Cam)] : [Supplied, Driven];
        await using var machine = await Start([Placed(cam), .. Drive(("speed", 2f)), .. reversed ? [Part("reverse_transmission", Reverse, new(-2, 2, 0))] : Array.Empty<IWorkshopInstance>()], wires);
        var (turned, peak, up) = (0f, 0f, false);
        var peaks = new List<float>();
        Assert.True(await machine.Until(30 * Hz, () =>
        {
            turned += machine.Spin(Cam, 2).Z / Hz;
            var lift = Lift(machine, cam);
            peak = MathF.Max(peak, lift);
            if (lift > .1f) up = true;
            if (up && lift < .03f) { peaks.Add(peak); (peak, up) = (0, false); }
            return MathF.Abs(turned) > 3 * MathF.Tau;
        }), $"the shaft turned only {turned} rad");
        output.WriteLine($"{cam}: {turned:F1} rad, lifts {string.Join(", ", peaks)}");
        Assert.Equal(reversed, turned < 0);
        Assert.Equal(3 * LiftsPerTurn(cam), peaks.Count);
        Assert.All(peaks, p => Assert.InRange(p, Peak(cam) - Same, Peak(cam) + Same));
    }

    // C2. At every angle of a slow turn the table stands as high as the outline under it, and a shaft that is stopped on the rise keeps it there
    // (failure: a table that goes up by a timer or a command would rise on).
    [Theory]
    [MemberData(nameof(Cams))]
    public async Task TheTableStandsAsHighAsTheOutlineUnderIt(string cam)
    {
        await using var machine = await Start([Placed(cam), .. Drive(("speed", 1f))], Supplied, Driven);
        var worst = 0f;
        await machine.Advance(8 * Hz, () => worst = MathF.Max(worst, MathF.Abs(Lift(machine, cam) - Outline(cam, Angle(machine)))));
        output.WriteLine($"{cam}: at most {worst:F4} m off its outline");
        Assert.InRange(worst, 0f, Same);
        Assert.True(await machine.Until(8 * Hz, () => Lift(machine, cam) < .03f), "the table never came down");
        Assert.True(await machine.Until(8 * Hz, () => Lift(machine, cam) > .06f), "the table never rose again");
        await machine.Run.Require(WorkshopCommandKind.ConfigureRunControl, runControl: machine.Run.RunControl(new(Motor), RunControlLane.RevoluteDriveTarget, RunControlValue.Of(0f)));
        await machine.Advance(Hz);
        var stopped = Lift(machine, cam);
        Assert.InRange(stopped, .04f, Peak(cam) - .01f); // on the flank, not on the top
        await machine.Advance(5 * Hz, () => Assert.InRange(Lift(machine, cam), stopped - .005f, stopped + .005f));
    }

    // C3. Without a belt nothing turns and nothing rises.
    [Theory]
    [MemberData(nameof(Cams))]
    public async Task WithoutABeltItNeverLifts(string cam)
    {
        await using var machine = await Start([Placed(cam), .. Drive()], Supplied);
        await machine.Advance(5 * Hz, () => Assert.InRange(Lift(machine, cam), -.006f, .005f));
    }

    // C2h. Only the hold cam keeps the table up while its shaft turns on: for over a quarter of each turn, against a tenth for the round disc
    // (failure: a hold cam with a pointed lobe is at the top for as short a time as the single one). Twice the speed keeps the share of the turn,
    // and so halves the time (failure: a hold that is timed keeps its seconds, and takes twice the share).
    [Fact]
    public async Task TheHoldCamKeepsItsTableUpForAQuarterTurn()
    {
        var hold = await ShareOfATurnAtTheTop(Hold, 2f);
        var faster = await ShareOfATurnAtTheTop(Hold, 4f);
        var single = await ShareOfATurnAtTheTop(Single, 2f);
        output.WriteLine($"at the top for {hold:F2} of a turn, {faster:F2} at twice the speed, the single cam for {single:F2}");
        Assert.InRange(hold, .25f, .37f);
        Assert.InRange(faster, .25f, .37f);
        Assert.True(single < .15f);
    }

    private static async Task<float> ShareOfATurnAtTheTop(string cam, float speed)
    {
        await using var machine = await Start([Placed(cam), .. Drive(("speed", speed))], Supplied, Driven);
        var (turned, top) = (0f, 0f);
        Assert.True(await machine.Until(10 * Hz, () =>
        {
            var step = machine.Spin(Cam, 2).Z / Hz;
            turned += step;
            if (Lift(machine, cam) > Peak(cam) - .005f) top += step;
            return turned > 2 * MathF.Tau;
        }));
        return top / turned;
    }

    // C4. The table follows its lobe up to the speed that the part's text names, and far above it jumps clear of it.
    [Theory]
    [InlineData(Single, 12f)]
    [InlineData(Double, 6f)]
    [InlineData(Hold, 6f)]
    public async Task ItFollowsItsLobeUpToTheSpeedItTells(string cam, float told)
    {
        var following = await FarthestFromTheOutline(cam, told);
        var jumping = await FarthestFromTheOutline(cam, 20f);
        output.WriteLine($"{cam}: {following:F3} m off the lobe at {told} rad/s, {jumping:F3} m at 20 rad/s");
        Assert.InRange(following, 0f, Same);
        Assert.True(jumping > 2 * Same);
    }

    private static async Task<float> FarthestFromTheOutline(string cam, float speed)
    {
        await using var machine = await Start([Placed(cam), .. Drive(("speed", speed))], Supplied, Driven);
        var worst = 0f;
        await machine.Advance(6 * Hz, () => worst = MathF.Max(worst, MathF.Abs(Lift(machine, cam) - Outline(cam, Angle(machine)))));
        return worst;
    }

    // C7. At the Motor's own setting, about one turn a second, a light ball and the heaviest one go up and down as far as the lobe is high, and stay
    // aboard for ten seconds.
    [Theory]
    [InlineData(Single, "tennis", .25f)]
    [InlineData(Single, "bowling", .28f)]
    [InlineData(Double, "tennis", .25f)]
    [InlineData(Double, "bowling", .28f)]
    [InlineData(Hold, "tennis", .25f)]
    [InlineData(Hold, "bowling", .28f)]
    public async Task ItCarriesABallAtOneTurnASecond(string cam, string ball, float radius)
    {
        await using var machine = await Start([Placed(cam), .. Drive(), Part(ball, Ball, new(0, Bench + .08f + Rest(cam) + .52f + radius + .01f, 0))], Supplied, Driven);
        await machine.Advance(Hz / 4);
        var (low, high) = (float.MaxValue, float.MinValue);
        await machine.Advance(10 * Hz, () =>
        {
            low = MathF.Min(low, machine.At(Ball).Y);
            high = MathF.Max(high, machine.At(Ball).Y);
            var aside = machine.At(Ball) - machine.At(Cam, 1);
            Assert.True(MathF.Abs(aside.X) < .3f && MathF.Abs(aside.Z) < .25f && aside.Y > .5f, $"the ball left the table, {aside} from its foot");
        });
        output.WriteLine($"{cam}: the {ball} ball goes up and down by {high - low:F3} m");
        Assert.True(high - low > .8f * Peak(cam), $"the ball rose only {high - low} m");
    }

    // C4. Even at the Motor's fastest the jumping table stays between its guides.
    [Theory]
    [MemberData(nameof(Cams))]
    public async Task AtTheFastestTheTableStaysBetweenItsGuides(string cam)
    {
        await using var machine = await Start([Placed(cam), .. Drive(("speed", 20f))], Supplied, Driven);
        var highest = 0f;
        await machine.Advance(10 * Hz, () =>
        {
            var lift = Lift(machine, cam);
            highest = MathF.Max(highest, lift);
            Assert.InRange(lift, -.02f, .22f);
        });
        output.WriteLine($"{cam}: {machine.Spin(Cam, 2).Z:F1} rad/s, highest {highest:F3} m");
        Assert.True(highest > .1f);
    }

    // C11. On its side the table still comes back to the lobe after each lift; upside down it hangs at the far end of its guides, clear of the lobe.
    [Theory]
    [InlineData(Single, 90f, true)]
    [InlineData(Single, 180f, false)]
    [InlineData(Double, 90f, true)]
    [InlineData(Double, 180f, false)]
    [InlineData(Hold, 90f, true)]
    [InlineData(Hold, 180f, false)]
    public async Task ItWorksOnItsSideButNotUpsideDown(string cam, float turned, bool follows)
    {
        var turn = Turn(Vector3.UnitZ, turned);
        var place = new Vector3(0, 3, 0);
        await using var machine = await Start([Part(cam, Cam, place, turn), .. Drive()], Supplied, Driven);
        await machine.Advance(2 * Hz);
        var (low, high) = (float.MaxValue, float.MinValue);
        await machine.Advance(5 * Hz, () =>
        {
            var lift = Vector3.Dot(machine.At(Cam, 1) - place, Vector3.Transform(Vector3.UnitY, turn)) - Rest(cam);
            (low, high) = (MathF.Min(low, lift), MathF.Max(high, lift));
        });
        output.WriteLine($"{cam} turned {turned} degrees: from {low:F3} to {high:F3} m");
        if (follows) { Assert.InRange(low, -Same, Same); Assert.InRange(high, Peak(cam) - Same, Peak(cam) + Same); }
        else Assert.True(low > Peak(cam) + Same, $"the table came down to {low} m");
    }

    // C6. A Motor too weak for the load stops on the rise: the lift costs work.
    [Theory]
    [MemberData(nameof(Cams))]
    public async Task AMotorTooWeakToLiftStopsOnTheRise(string cam)
    {
        await using var machine = await Start([Placed(cam), .. Drive(("torque", .1f))], Supplied, Driven);
        await machine.Advance(20 * Hz, () => Assert.True(Lift(machine, cam) < .1f, "the weak motor lifted the table"));
        Assert.InRange(machine.Spin(Cam, 2).Length(), 0f, .1f);
    }

    // C8. Reset brings lobe and table home; a saved cam keeps its belt and lifts again.
    [Theory]
    [MemberData(nameof(Cams))]
    public async Task ResetAndASaveKeepTheMachine(string cam)
    {
        var authored = Scene([Placed(cam), .. Drive()], Supplied, Driven);
        Assert.Equal(authored, Reloaded(authored));
        await using var machine = await Start(Reloaded(authored));
        for (var run = 0; run < 2; run++)
        {
            Assert.True(await machine.Until(3 * Hz, () => Lift(machine, cam) > .1f), $"run {run}: no lift");
            await machine.Run.Reset();
            Assert.InRange(Lift(machine, cam), -.001f, .001f);
            Assert.InRange(MathF.Abs(MathF.Sin(Angle(machine) / 2)), 0f, .001f);
            await machine.Run.Run();
        }
    }

    // C9. Its shaft takes a belt, no cord.
    [Theory]
    [MemberData(nameof(Cams))]
    public void ACordIntoTheShaftIsRefused(string cam) => RefusesConnection([Placed(cam), .. Drive()], Feed(Power, Cam, input: "DriveIn"));

    // C10. The gold mark stands at the tip of the lobe: when the table is highest, the drawn mark is straight above the axle, and at the start, with
    // the table down, straight below it or level with it. Lobe and table are drawn on the two bodies that move them.
    [Theory]
    [InlineData(Single, "Visual/Cam/LobeMark")]
    [InlineData(Double, "Visual/Cam/LobeMarkA")]
    [InlineData(Hold, "Visual/Cam/LobeMark")]
    public async Task TheMarkedTipIsUnderTheTableWhenItIsHighest(string cam, string mark)
    {
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load();
        var node = registry.Create(new PartId(cam));
        Vector3 tip;
        try
        {
            godot.Tree.Root.AddChild(node);
            node.EnsureConstructed();
            var at = node.GetNode<Godot.Node3D>(mark).Position;
            tip = Vector3.Normalize(new(at.X, at.Y, at.Z));
        }
        finally { node.GetParent()?.RemoveChild(node); node.Free(); }
        Assert.Equal<PresentationBodyBinding>([new("Visual/Follower", new(1), Vector3.Zero), new("Visual/Cam", new(2), Vector3.Zero)],
            DeclaredPhysics.Of(new PartId(cam)).Presentation.Bodies);

        await using var machine = await Start([Placed(cam), .. Drive(("speed", 1f))], Supplied, Driven);
        Assert.InRange(tip.Y, -1.001f, .001f);
        var (highest, above) = (0f, 0f);
        // The hold cam's top is a quarter turn wide, so its mark is judged there as an average.
        var (sum, count) = (0f, 0);
        Assert.True(await machine.Until(8 * Hz, () =>
        {
            var now = Vector3.Transform(tip, machine.Facing(Cam, 2)).Y;
            if (Lift(machine, cam) > highest) (highest, above) = (Lift(machine, cam), now);
            if (Lift(machine, cam) > Peak(cam) - .003f) { sum += now; count++; }
            return highest > .1f && Lift(machine, cam) < .03f;
        }), "no whole lift");
        output.WriteLine($"{cam}: highest {highest:F3} m with the tip {above:F3} up, {sum / count:F3} on average at the top");
        Assert.InRange(sum / count, .8f, 1.001f);
    }
}
