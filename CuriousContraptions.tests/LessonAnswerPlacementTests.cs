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
    /// <summary>The height of the bench top (m).</summary>
    private const float Bench = -.46f;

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

    /// <summary>A Bumper lesson forgives a sensible miss: on the bench every place up to two grid steps from the answer wins, in each
    /// direction and in two at once, and so does the place one step above it. A Bumper beside the ball's way, and none at all, do not
    /// win. Failure excluded: an answer that wins alone, so that a player who follows the hint and lands a place away sees the lesson
    /// fail.</summary>
    [Theory]
    [InlineData("bumper_sidekick")]
    [InlineData("bumper_depth")]
    [InlineData("wall_and_bumper")]
    public async Task ABumperUpToTwoPlacesAwayWinsAndOneBesideTheWayDoesNot(string lesson)
    {
        var answer = PuzzleCatalogue.CreateSolution(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new(lesson), new(2),
            WorkshopCadenceSettings.Default(), new(1), new(.45f));
        var bumper = answer.Instances.Single(instance => instance.PartId == new PartId("bumper"));
        var (at, _) = SnapSockets.Pose(bumper);
        var (ball, _) = SnapSockets.Pose(answer.Instances.Single(instance => instance.Id == answer.Puzzle.Goal.Body));
        var way = ((ball - at) with { Y = 0 }).Normalized();
        var aside = way.Cross(Vector3.Up);

        async Task<bool> WinsWith(WorkshopConstruction bench)
        {
            await using var harness = await WorkshopIntegrationHarness.Building(bench);
            return await Wins(harness, bench);
        }
        Task<bool> WinsAt(Vector3 place) =>
            WinsWith(answer.WithInstance(RuntimeTestServices.Bundle, PlacedParts.Bumper(bumper.Id, place.X, place.Y, place.Z)));

        foreach (var (along, across, up) in new[] { (-2, 0, 0), (2, 0, 0), (0, -2, 0), (0, 2, 0), (-2, 2, 0), (2, 2, 0), (1, -1, 0), (0, 0, 1) })
            Assert.True(await WinsAt(at + (way * along + aside * across + Vector3.Up * up) * PlacementPose.Grid),
                $"{lesson}: a Bumper {along} steps along, {across} across and {up} up from the answer does not win");
        Assert.False(await WinsAt(at + aside * 1.5f), $"{lesson}: a Bumper beside the ball's way wins");
        Assert.False(await WinsWith(answer.WithoutInstance(bumper.Id)), $"{lesson}: no Bumper is needed");
    }

    /// <summary>A Bumper lesson is won by clicking in the opening view on the bench where the answer's parts stand, and up to two grid
    /// steps beside the Bumper's place. The view looks from the front right, 0.6 rad round and 0.48 rad up. Failure excluded: the slope
    /// hides the place at its own foot, so the click meets the slope and the Bumper goes in front of it, beside the ball's way.</summary>
    [Theory]
    [InlineData("bumper_sidekick", 0, 0)]
    [InlineData("bumper_sidekick", 2, 2)]
    [InlineData("bumper_sidekick", -2, -2)]
    [InlineData("bumper_depth", 0, 0)]
    [InlineData("bumper_depth", 2, 2)]
    [InlineData("bumper_depth", -2, -2)]
    [InlineData("wall_and_bumper", 0, 0)]
    [InlineData("wall_and_bumper", 2, 2)]
    [InlineData("wall_and_bumper", -2, -2)]
    public async Task ABumperLessonIsWonByClicksWhereItsPartsStand(string lesson, int right, int near)
    {
        var (core, bundle, placement) = (RuntimeTestServices.Core, RuntimeTestServices.Bundle, RuntimeTestServices.Placement);
        var registry = new PartRegistry(core.Presentation, bundle);
        registry.Load();
        var look = -new Vector3(MathF.Sin(.6f) * MathF.Cos(.48f), MathF.Sin(.48f), MathF.Cos(.6f) * MathF.Cos(.48f));
        var answer = PuzzleCatalogue.CreateSolution(core.Supply, bundle, new(lesson), new(2), WorkshopCadenceSettings.Default(), new(1), new(.45f));
        var parts = answer.Instances.Where(instance => !instance.Locked).Cast<WorkshopGenericInstance>().ToArray();
        var bench = parts.Aggregate(answer, (left, part) => left.WithoutInstance(part.Id));
        foreach (var part in parts)
        {
            var aside = part.PartId == new PartId("bumper") ? new Vector3(right, 0f, near) * PlacementPose.Grid : Vector3.Zero;
            var foot = (SnapSockets.Pose(part).Position + aside) with { Y = Bench };
            var mover = new SnapMover(part.PartId, part.Id, false, part.Parameters);
            var pointed = Assert.NotNull(placement.Under(bench.Instances, part.Id, foot - look * 20f, look));
            var made = placement.PutDown(registry.Definitions, bench.Instances, mover, pointed, 0f, Quaternion.Identity);
            Assert.Equal(PlacementRefusal.None, made.Refusal);
            bench = bench.WithInstance(bundle, WorkshopInput.Generic(bundle, part.PartId, part.Id, made.Position.X, made.Position.Y,
                made.Position.Z, 0, 0, 0, 1, part.Parameters));
        }
        await using var harness = await WorkshopIntegrationHarness.Building(bench);
        Assert.True(await Wins(harness, bench), $"{lesson}: clicks where the parts stand, the Bumper's {right} right and {near} near, do not win");
    }

    /// <summary>The Wall of "Build the rebound" forgives as much: two grid steps nearer, further or across, on the bench or a step
    /// above it. Failure excluded: a player who builds the right machine loses because the Wall is a step off.</summary>
    [Theory]
    [InlineData(-2, 0, 0)]
    [InlineData(2, 0, 0)]
    [InlineData(0, 0, 2)]
    [InlineData(2, 0, -2)]
    [InlineData(0, 1, 0)]
    public async Task AWallUpToTwoPlacesAwayWins(int along, int up, int across)
    {
        var answer = PuzzleCatalogue.CreateSolution(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new("wall_and_bumper"), new(2),
            WorkshopCadenceSettings.Default(), new(1), new(.45f));
        var wall = answer.Instances.Single(instance => instance.PartId == new PartId("wall"));
        var at = SnapSockets.Pose(wall).Position + new Vector3(along, up, across) * PlacementPose.Grid;
        var bench = answer.WithInstance(RuntimeTestServices.Bundle, WorkshopInput.Generic(RuntimeTestServices.Bundle, wall.PartId, wall.Id,
            at.X, at.Y, at.Z, 0, 0, 0, 1, ((WorkshopGenericInstance)wall).Parameters));
        await using var harness = await WorkshopIntegrationHarness.Building(bench);
        Assert.True(await Wins(harness, bench));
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
