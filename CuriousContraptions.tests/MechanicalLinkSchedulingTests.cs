using System;
using System.Linq;
using System.Threading.Tasks;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Xunit;

namespace CuriousContraptions.Tests;

public sealed partial class MechanicalLinkPresentationTests
{
    /// <summary>A frame that falls between two ticks draws the wheels between their two angles, and the belt with them. Defect excluded: the
    /// belt keeps the earlier tick's angle, so it slips over wheels that turn smoothly.</summary>
    [Theory]
    [InlineData(0f)]
    [InlineData(.25f)]
    [InlineData(.75f)]
    [InlineData(1f)]
    public async Task ABeltDrawnBetweenTwoTicksHasTurnedPartOfTheWay(float part)
    {
        await using var h = await WorkshopIntegrationHarness.Running(Construction(Quaternion.Identity, new(0f, 4f, 0f)));
        await h.Advance(60);
        var earlier = h.Committed;
        var from = Assert.Single(h.CommittedLinks());
        await h.Advance(1);
        var later = h.Committed;
        var to = Assert.Single(h.CommittedLinks());
        var bodies = new PresentedBodySet(Enumerable.Range(0, earlier.Bodies.Count).Select(index => earlier.Bodies[index])
            .Select(body => new PresentedBody(body.Body.Id, body.Body.Cell, body.Body.Local, body.Rotation)).ToArray());
        var drawn = new WorkshopPresentationSample(earlier.Epoch, bodies, new(earlier.Tick.Value * 4, part), Presentation: earlier.Presentation, Following: later.Presentation, Part: part);

        var belt = Assert.Single(RuntimeTestServices.Core.Presentation.Links(h.Simulation.Scene, drawn));

        Assert.Equal(drawn.Moment, belt.Moment);
        var step = Vector3.Distance(from.SourceMarker, to.SourceMarker);
        const float visible = .001f;
        Assert.True(step > visible, "precondition: the belt moves by more than a millimetre in a tick");
        // The marker lies on a straight part of the belt here, so its way grows evenly with the angle; a tenth of a tick cannot be seen.
        Assert.InRange(Vector3.Distance(from.SourceMarker, belt.SourceMarker) / step, part - .1f, part + .1f);
    }

    /// <summary>A belt is there from its installation's first frame, at the same committed state as its wheels, and a disconnected belt goes
    /// at once. Defect excluded: an installation starts without belts, so every edit, Run, Pause, Step, Resume, completion and Reset
    /// makes them blink.</summary>
    [Fact]
    public async Task EveryInstallationStartsWithItsOwnBelts()
    {
        await using var session = await WorkshopActivationAnimationTests.NativeClient.CreateAsync();
        ulong Tick(MechanicalLinkGeometry belt) => belt.Moment.Ordinal / session.Schedule.Settings.PhysicalStepsPerCommit;
        MechanicalLinkGeometry Belt()
        {
            var belt = Assert.Single(session.Client.MechanicalFrames(default));
            // The picture goes on to the tick of a Pause, a Step or the end of a Run; everywhere else it stands there at once.
            while (session.Frame()) belt = Assert.Single(session.Client.MechanicalFrames(default));
            Assert.Equal(session.Committed.Tick.Value, Tick(belt));
            return belt;
        }
        async Task<MechanicalLinkGeometry> After(WorkshopCommandKind kind)
        {
            Assert.Equal(WorkshopCommandOutcome.Applied, (await session.Client.Execute(kind)).Response.Result.Outcome);
            return Belt();
        }
        var bench = Construction(Quaternion.Identity, new(0f, 4f, 0f));
        await session.Construct(bench);
        var built = Belt();

        session.HoldPreparation = true;
        var edit = session.Construct(Construction(Quaternion.Identity, new(1f, 4f, 0f)));
        Assert.False(edit.IsCompleted);
        session.Frame();
        var waiting = session.Client.MechanicalFrames(default).ToArray();
        session.HoldPreparation = false;
        session.CompletePreparation();
        await edit;
        Assert.Equal(built.TargetMarker, Assert.Single(waiting).TargetMarker);
        Assert.True(Belt().TargetMarker.X > built.TargetMarker.X + .5f, "The belt must follow the part that moved by 1 m.");

        await session.Construct(bench);
        Assert.Equal(built.SourceMarker, (await After(WorkshopCommandKind.Run)).SourceMarker);
        await session.Advance(60);
        var paused = await After(WorkshopCommandKind.Pause);
        Assert.NotEqual(built.SourceMarker, paused.SourceMarker);
        var refused = await session.Client.Execute(WorkshopCommandKind.Construct, Construction(Quaternion.Identity, new(1f, 4f, 0f)) with
            { Revision = new(session.InstalledScene.Revision.Value + 1) });
        Assert.Equal(WorkshopCommandOutcome.Rejected, refused.Response.Result.Outcome);
        Assert.Equal(paused.TargetMarker, Belt().TargetMarker);
        for (ulong step = 1; step <= 3; step++)
            Assert.Equal(Tick(paused) + step, Tick(await After(WorkshopCommandKind.Step)));
        Assert.Equal(Tick(paused) + 3, Tick(await After(WorkshopCommandKind.Resume)));
        var limit = session.Schedule.Settings.RunTickLimit;
        await session.Advance(checked((int)(limit - session.Committed.Tick.Value)));
        await session.CompleteRun();
        Assert.Equal(limit, Tick(Belt()));
        Assert.Equal(built.SourceMarker, (await After(WorkshopCommandKind.Reset)).SourceMarker);

        await session.Construct(bench with { Connections = new(ReverseTransmissionTests.Power(2)) });
        Assert.Empty(session.Client.MechanicalFrames(default));
    }

    [Theory]
    [InlineData(16f, float.MaxValue, float.MaxValue, 11f, 9f)]
    [InlineData(16f, -float.MaxValue, float.MaxValue, 11f, 2f)]
    [InlineData(16f, float.MaxValue, 0f, 11f, 0f)]
    [InlineData(.0625f, float.Epsilon, float.Epsilon, 1f, 0f)]
    [InlineData(.0625f, -float.Epsilon, float.Epsilon, 1f, 0f)]
    [InlineData(.5f, 3f, 5f, 2f, 1.5f)]
    [InlineData(.5f, -3f, 5f, 2f, .5f)]
    [InlineData(1f, 2f, 3f, 3f, 0f)]
    [InlineData(1f, 1f, float.Epsilon, 1f, float.Epsilon)]
    public void PeriodicTravelReducesTheExactBinaryProduct(float radius, float scale, float coordinate, float length, float expected)
    {
        // Exact mathematical interface cases: MaxValue ≡9 (mod11), 16*9² ≡9; sign complement is2.
        Assert.Equal(expected, MechanicalLinkTravel.Distance(radius, scale, coordinate, length));
    }
}
