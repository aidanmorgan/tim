using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>A lesson must not need luck: a player can build its authored answer with the pointer, and that machine wins. Failure
/// excluded: an answer between two grid places, between two turn steps, outside the bench, or refused where the player puts the part
/// down.</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class LessonAnswerPlacementTests
{
    /// <summary>One press of a turn button in the build menu (degrees).</summary>
    private const float TurnStep = 5f;
    /// <summary>How far an authored place or turn may lie from the one the pointer makes: a hundredth of a grid step or a turn step,
    /// far less than a player can see.</summary>
    private const float PlaceTolerance = .001f, TurnTolerance = .05f;

    public static TheoryData<string> Lessons() => new(LaunchLessonSolveTests.Lessons.Select(lesson => lesson.Value));

    [Theory]
    [MemberData(nameof(Lessons))]
    public async Task ThePointerCanBuildTheAuthoredAnswerAndItWins(string lesson)
    {
        var (core, bundle) = (RuntimeTestServices.Core, RuntimeTestServices.Bundle);
        var registry = new PartRegistry(core.Presentation, bundle);
        registry.Load();
        var settings = WorkshopCadenceSettings.Default();
        var answer = PuzzleCatalogue.CreateSolution(core.Supply, bundle, new(lesson), new(2), settings, new(1), new(.45f));
        var bench = PuzzleCatalogue.Create(core.Supply, bundle, new(lesson), new(2), settings, new(1), new(.45f));
        await using var harness = await WorkshopIntegrationHarness.Building(bench);

        async Task Build(WorkshopConstruction next, string step)
        {
            next = next with { Revision = new(bench.Revision.Value + 1) };
            try { Assert.Equal(WorkshopCommandOutcome.Applied, (await harness.Execute(WorkshopCommandKind.Construct, next)).Result.Outcome); }
            catch (WorkshopEditRejectedException refused) { Assert.Fail($"{step} is refused: {refused.Reason}"); }
            bench = next;
        }

        foreach (var part in answer.Instances.Where(instance => !instance.Locked).Cast<WorkshopGenericInstance>().ToArray())
        {
            var (position, rotation) = SnapSockets.Pose(part);
            var spot = position.Snapped(Vector3.One * PlacementPose.Grid);
            var (axis, presses) = Turn(rotation, part.PartId.Value);
            ComposedPlacement Put(Quaternion turn, InstanceParameterCollection? parameters) => RuntimeTestServices.Placement.Compose(
                registry.Definitions, bench.Instances, new(part.PartId, part.Id, false, parameters), spot, turn);
            Task Place(Vector3 at, Quaternion turn, InstanceParameterCollection? parameters, string step) =>
                Build(bench.WithInstance(bundle, WorkshopInput.Generic(bundle, part.PartId, part.Id, at.X, at.Y, at.Z,
                    turn.X, turn.Y, turn.Z, turn.W, parameters)), $"{part.PartId.Value} at {spot}, {step},");

            // Put down as the palette hands it over, then turned one press at a time, sized, and docked where it is let go.
            var dropped = Put(Quaternion.Identity, null);
            Assert.Equal(PlacementRefusal.None, dropped.Refusal);
            await Place(dropped.Position, dropped.Rotation, null, "put down");
            for (var press = 1; press <= Math.Abs(presses); press++)
                await Place(spot, new Quaternion(axis, Mathf.DegToRad(press * TurnStep * Math.Sign(presses))), null, $"turned {press} times");
            var made = Put(new Quaternion(axis, Mathf.DegToRad(presses * TurnStep)), part.Parameters);
            Assert.Equal(PlacementRefusal.None, made.Refusal);
            Assert.True(made.Position.DistanceTo(position) <= PlaceTolerance,
                $"{part.PartId.Value} is authored at {position}; the pointer puts it at {made.Position}");
            await Place(made.Position, made.Rotation, part.Parameters, "finished");
        }
        await Build(bench with { Connections = answer.Connections }, "connecting");

        Assert.True(await Wins(harness, bench), $"{lesson}: the answer the pointer builds does not win");
    }

    /// <summary>A Bumper lesson forgives a sensible miss: of the eight grid places around the answer at least six win. A Bumper
    /// straight under the ball sends it back up and does not win. Failure excluded: an answer that wins alone, so that a player who
    /// follows the hint and lands one place away sees the lesson fail.</summary>
    [Theory]
    [InlineData("bumper_sidekick")]
    [InlineData("bumper_depth")]
    [InlineData("wall_and_bumper")]
    public async Task ABumperOnePlaceAwayMostlyWinsAndOneUnderTheBallDoesNot(string lesson)
    {
        var answer = PuzzleCatalogue.CreateSolution(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new(lesson), new(2),
            WorkshopCadenceSettings.Default(), new(1), new(.45f));
        var bumper = answer.Instances.Single(instance => instance.PartId == new PartId("bumper"));
        var (at, _) = SnapSockets.Pose(bumper);
        var (ball, _) = SnapSockets.Pose(answer.Instances.Single(instance => instance.Id == answer.Puzzle.Goal.Body));
        var aside = ((ball - at) with { Y = 0 }).Normalized();

        async Task<bool> WinsAt(Vector3 place)
        {
            var bench = answer.WithInstance(RuntimeTestServices.Bundle, PlacedParts.Bumper(bumper.Id, place.X, place.Y, place.Z));
            await using var harness = await WorkshopIntegrationHarness.Building(bench);
            return await Wins(harness, bench);
        }

        var wins = 0;
        for (var across = -1; across <= 1; across++)
            for (var up = -1; up <= 1; up++)
                if ((across, up) != (0, 0) && await WinsAt(at + (aside * across + Vector3.Up * up) * PlacementPose.Grid)) wins++;
        Assert.True(wins >= 6, $"{lesson}: only {wins} of the 8 places around the answer win");
        Assert.False(await WinsAt(ball with { Y = at.Y }), $"{lesson}: a Bumper straight under the ball wins");
    }

    /// <summary>Runs the bench for ten seconds, a generous stall guard, or until its goal is reached.</summary>
    private static async Task<bool> Wins(WorkshopIntegrationHarness harness, WorkshopConstruction bench)
    {
        await harness.Run();
        for (var tick = 0; tick < 10 * (int)bench.Settings.SimulationRate.Numerator; tick++)
        {
            await harness.Advance(1);
            if (LaunchLessonSolveTests.Solved(bench, [harness.Committed], harness.Simulation.Scene.Physics)) return true;
        }
        return false;
    }

    /// <summary>The bench axis and signed number of presses that make a turn; a turn no single axis or whole number of presses makes
    /// fails.</summary>
    private static (Vector3 Axis, int Presses) Turn(Quaternion rotation, string part)
    {
        var turns = new Vector3(rotation.X, rotation.Y, rotation.Z);
        var axis = turns.Abs().MaxAxisIndex() switch { Vector3.Axis.X => Vector3.Right, Vector3.Axis.Y => Vector3.Up, _ => Vector3.Back };
        var degrees = Mathf.RadToDeg(2 * MathF.Atan2(turns.Dot(axis), rotation.W));
        var presses = (int)MathF.Round(degrees / TurnStep);
        Assert.True((turns - axis * turns.Dot(axis)).Length() < 1e-4f && MathF.Abs(degrees - presses * TurnStep) <= TurnTolerance,
            $"{part} is turned {degrees} degrees, which {TurnStep} degree presses do not make");
        return (axis, presses);
    }
}
