using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using static CuriousContraptions.Tests.Machine;

namespace CuriousContraptions.Tests;

/// <summary>EL-053 Screw slide on the production Run, one test per row of its spec (docs/planning/elements/EL-053-rotary-to-linear-converter.md §5).</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class ScrewSlideTests(NativeSceneFixture godot, ITestOutputHelper output)
{
    private const ulong Slide = 1, Power = 2, Motor = 3, Reverse = 4, Ball = 5, Beside = 6, Stop = 7;
    private const float Travel = 1f, Same = .01f;
    private static readonly WorkshopConnection Supplied = Feed(Power, Motor), Driven = Shaft(Motor, Slide);

    private static WorkshopGenericInstance Placed(float lead = .05f) => Part("screw_slide", Slide, new(0, Bench + .3f, 0), null, ("lead", lead));
    private static WorkshopGenericInstance[] Drive(params (string, float)[] set) => [Part("battery", Power, new(-6, 3, 0)), Part("motor", Motor, new(-4, 2, 0), null, set)];

    /// <summary>How far the block has slid along the bed, from its start at the wheel's end; the slide lies level, or is turned about (0, 4, 0).</summary>
    private static float Along(Machine machine, Quaternion? turn = null) => turn is { } q
        ? Vector3.Dot(machine.At(Slide, 1) - new Vector3(0, 4, 0), Vector3.Transform(Vector3.UnitX, q)) + .5f : machine.At(Slide, 1).X + .5f;

    // A1. Under way, the block goes the set slide for each radian its wheel turns, at the shortest, the default and the longest setting. The
    // same slide without a belt stays where it is.
    [Theory]
    [InlineData(.025f, .06f, 2f)]
    [InlineData(.05f, .1f, 2f)]
    [InlineData(.2f, .3f, .5f)]
    public async Task TheBlockFollowsTheWheel(float lead, float tolerance, float seconds)
    {
        await using var machine = await Start([Placed(lead), .. Drive(), Part("screw_slide", Beside, new(0, Bench + .3f, 4))], Supplied, Driven);
        var (turned, before) = (0f, 0f);
        await machine.Advance((int)(seconds * Hz), () => turned += machine.Spin(Slide, 2).Z / Hz);
        before = Along(machine);
        output.WriteLine($"{lead}: {turned:F2} rad, {before:F3} m");
        Assert.True(turned > 2f, $"the wheel turned only {turned} rad");
        Assert.InRange(before / (lead * turned), 1 - tolerance, 1 + tolerance); // the other two settings would be off by half at least
        Assert.InRange(machine.At(Beside, 1).X + .5f, -Same, Same);
    }

    // A4. It pushes a load along: a Basketball and a Bowling ball that lie on the rails before the block are taken at least
    // half a metre.
    [Theory]
    [InlineData("ball", .34f)]
    [InlineData("bowling", .28f)]
    public async Task ItPushesALoadAlong(string ball, float radius)
    {
        await using var machine = await Start([Placed(), .. Drive(), Part(ball, Ball, new(-.24f + radius, Bench + .451f + radius, 0))], Supplied, Driven);
        var start = machine.At(Ball).X;
        Assert.True(await machine.Until(5 * Hz, () => machine.At(Ball).X > start + .5f), $"the ball is at {machine.At(Ball)}, the block at {Along(machine)}");
    }

    // A5. The block stops at the end of the bed and the wheel with it, also under the strongest Motor at the slowest screw; through a Reverse
    // gear it is held at the wheel's end instead.
    [Theory]
    [InlineData(.2f, 20f, false)]
    [InlineData(.025f, 100f, false)]
    [InlineData(.05f, 20f, true)]
    public async Task ItStopsAtTheEndsOfTheBed(float lead, float torque, bool reversed)
    {
        WorkshopConnection[] wires = reversed ? [Supplied, Shaft(Motor, Reverse), Shaft(Reverse, Slide)] : [Supplied, Driven];
        await using var machine = await Start([Placed(lead), .. Drive(("speed", 12f), ("torque", torque)), .. reversed ? [Part("reverse_transmission", Reverse, new(-2, 2, 0))] : Array.Empty<IWorkshopInstance>()], wires);
        await machine.Advance(5 * Hz, () => Assert.InRange(Along(machine), -Same, Travel + Same));
        Assert.InRange(Along(machine), (reversed ? 0 : Travel) - Same, (reversed ? 0 : Travel) + Same);
        Assert.InRange(machine.Spin(Slide, 2).Length(), 0f, .05f);
    }

    // A3. A Wall across the bed stops the block, and the wheel and the Motor with it; no energy is lost while they stand.
    [Fact]
    public async Task ABlockedSlideStallsItsMotor()
    {
        await using var machine = await Start([Placed(), .. Drive(), Part("wall", Stop, new(.05f + .125f, Bench + 1.5f, 0), Turn(Vector3.UnitY, 90))], Supplied, Driven);
        await machine.Advance(3 * Hz, () => Assert.True(Along(machine) < .3f + .02f, $"the block is {Along(machine) - .3f} m inside the wall"));
        Assert.InRange(Along(machine), .28f, .32f);
        Assert.InRange(machine.Spin(Motor, 1).Length(), 0f, .1f);
        var paid = machine.Paid(Power);
        await machine.Advance(Hz);
        Assert.InRange(machine.Paid(Power), paid, paid + 4f);
    }

    // A2, A6. Stood on end it lifts its block while the Motor runs. When the power goes the block comes down again and turns the wheel back:
    // it is no lock. The wheel goes along: the block sinks the set slide for each radian that the wheel turns back.
    [Fact]
    public async Task StoodOnEndItLiftsAndSinksAgain()
    {
        var up = Turn(Vector3.UnitZ, 90);
        await using var machine = await Start([Part("screw_slide", Slide, new(0, 4, 0), up), .. Drive()], Supplied, Driven);
        Assert.True(await machine.Until(5 * Hz, () => Along(machine, up) > .9f), $"the block is only {Along(machine, up)} m up");
        await machine.Enable(Power, false);
        await machine.Advance(Hz / 2); // the Motor and its belt let go
        var turnedBack = 0;
        Assert.True(await machine.Until(10 * Hz, () =>
        {
            // Under way, up is positive for the block, and so is the turn that lifts it for the wheel. A wheel that slips, stands or turns
            // on gives another slide for a radian, or the wrong sign.
            var (sinks, turns) = (machine.Velocity(Slide, 1).Y, machine.Spin(Slide, 2).Z);
            if (sinks < -.1f && Along(machine, up) > .05f)
            {
                turnedBack++;
                Assert.True(turns < 0, $"the block sinks at {sinks} m/s and the wheel turns at {turns} rad/s");
                Assert.InRange(sinks / turns, .05f * .9f, .05f * 1.1f);
            }
            return Along(machine, up) < .02f;
        }), $"the block hangs at {Along(machine, up)}");
        Assert.True(turnedBack > Hz / 10, $"the block sank for only {turnedBack} ticks");
    }

    // A13. The drawn thread carries the block: after a small turn its crests have moved to the side the block has moved to, both while the Motor
    // lifts the block and while the block sinks (failure: plates wound the other way, whose crests run against the block).
    [Fact]
    public async Task TheThreadTravelsWithTheBlock()
    {
        var up = Turn(Vector3.UnitZ, 90);
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load();
        var node = registry.Create(new PartId("screw_slide"));
        await using var machine = await Start([Part("screw_slide", Slide, new(0, 4, 0), up), .. Drive()], Supplied, Driven);
        try
        {
            godot.Tree.Root.AddChild(node);
            node.EnsureConstructed();
            var thread = node.GetNode<Godot.Node3D>("Visual/ScrewAxis/Thread");
            var plates = thread.GetChildren().OfType<Godot.Node3D>().OrderBy(plate => plate.GlobalPosition.X).ToArray();

            float Turned() => Assert.Single(machine.Run.CommittedChannels(), sample => sample.Owner == new GpuBodyId(Slide)).Value.Number;
            // How upright each plate stands when the thread has turned so far, from the wheel's end to the other.
            float[] Upright(float angle)
            {
                thread.Rotation = new(0, 0, angle);
                return [.. plates.Select(plate => MathF.Abs(plate.GlobalTransform.Basis.Y.Normalized().Y))];
            }
            async Task Compare(int side)
            {
                var (from, before) = (Along(machine, up), Upright(Turned()));
                await machine.Advance(1);
                var (to, after) = (Along(machine, up), Upright(Turned()));
                Assert.Equal(side, MathF.Sign(to - from));
                var crest = Enumerable.Range(1, plates.Length - 2).MaxBy(i => before[i]);
                // The crest moves towards the neighbour that rises.
                Assert.Equal(side, MathF.Sign(after[crest + 1] - before[crest + 1]));
                Assert.Equal(-side, MathF.Sign(after[crest - 1] - before[crest - 1]));
            }

            Assert.True(await machine.Until(5 * Hz, () => Along(machine, up) > .8f), $"the block is only {Along(machine, up)} m up");
            await Compare(1);
            await machine.Enable(Power, false);
            await machine.Advance(Hz / 2);
            await Compare(-1);
        }
        finally { node.GetParent()?.RemoveChild(node); node.Free(); }
    }

    // A6. Hung over the other way, with no belt, it sinks: the 1 kg block and the wheel share the weight's work, so at 0.05 m per radian it
    // gathers speed at a fifth of free fall, less the axle's friction. A level one beside it stays.
    [Fact]
    public async Task ItsOwnWeightTurnsTheWheel()
    {
        var down = Turn(Vector3.UnitZ, -90);
        await using var machine = await Start([Part("screw_slide", Slide, new(0, 4, 0), down), Part("screw_slide", Beside, new(4, Bench + .3f, 0))]);
        await machine.Advance(Hz * 3 / 4);
        var (gone, speed) = (Along(machine, down), machine.Velocity(Slide, 1).Length());
        output.WriteLine($"{gone:F3} m, {speed:F3} m/s");
        const float share = 1f / (1f + .25f * .28f * .28f / 2 / (.05f * .05f)); // block mass over block mass and wheel inertia over lead²
        Assert.InRange(speed * speed / (2 * gone), .7f * share * 9.81f, 1.05f * share * 9.81f);
        Assert.InRange(machine.At(Beside, 1).X - 4 + .5f, -Same, Same);
    }

    // A7, A8. Reset takes the block home; a save keeps the setting and the belt, and the machine runs again.
    [Fact]
    public async Task ResetAndASaveKeepTheMachine()
    {
        var authored = Scene([Placed(.1f), .. Drive()], Supplied, Driven);
        Assert.Equal(authored, Reloaded(authored));
        await using var machine = await Start(Reloaded(authored));
        for (var run = 0; run < 2; run++)
        {
            Assert.True(await machine.Until(3 * Hz, () => Along(machine) > .5f), $"run {run}: the block is at {Along(machine)}");
            await machine.Run.Reset();
            Assert.InRange(Along(machine), -.001f, .001f);
            await machine.Run.Run();
        }
    }

    // A9, A10. A setting outside its range, an electrical wire and a second belt are refused.
    [Fact]
    public void WrongConnectionsAndSettingsAreRefused()
    {
        RefusesValue("screw_slide", "lead", .02f);
        RefusesValue("screw_slide", "lead", .21f);
        IWorkshopInstance[] parts = [Placed(), .. Drive()];
        RefusesConnection(parts, Feed(Power, Slide, input: "DriveIn"));
        Assert.ThrowsAny<ArgumentException>(() => new WorkshopConnections(Driven, Shaft(Beside, Slide))
            .Validate(RuntimeTestServices.Core.Supply, new([.. parts, Part("motor", Beside, new(-4, 5, 0))])));
    }

    [Fact]
    public void ItsSliderIsTheAuthoredOne() =>
        AssertSlider("screw_slide", 0f, 1f, 0f, 0f, new(-.5f, .3f, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2f));

    // The thread is wound on the rod and the arrow lies on the block's side.
    [Fact]
    public void TheMarkingsArePrinted() => AssertPrinted(godot, "screw_slide", ("Visual/Block/Arrow", new(0, 0, .25f), Vector3.UnitZ));
}
