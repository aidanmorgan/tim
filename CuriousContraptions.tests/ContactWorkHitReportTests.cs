using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>What a <c>ContactWork</c> hit reports (Multi-Domain §1, contact work): the solid that was hit and the speed it was hit at
/// belong to one contact, one that arrived at the admission speed or faster. A ball often touches two solids of one part at once: it
/// rests on, or leaves, one of them and arrives at the other. Failure excluded: the hit named the contact with the most load, which can
/// be the one the ball is leaving, so its speed was negative, the read refused it and the Run stopped.</summary>
public sealed class ContactWorkHitReportTests
{
    /// <summary>The admission speed of the work here, the shipped Bumper's (m/s, CAT-015 §8).</summary>
    private const float Admission = .05f;
    private const float Radius = .3f, Small = .1f, Gravity = 9.81f;

    /// <summary>One hit, with every contact between the ball and the owner in its substep: the owner's solid and the speed the ball
    /// approached it at.</summary>
    private sealed record Hit(ContactWorkOccurrence Report, (uint Solid, float Approach)[] Contacts);

    /// <summary>A small ball dropped <paramref name="drop"/> m, at <paramref name="x"/>, onto one static body of two round solids that
    /// overlap, their centres 0.3 m apart; three seconds of its Run. The body's work aims at <paramref name="target"/> m/s; 0 is a work
    /// that pays nothing. Its 4.5 J store is one launch of the 1 kg ball to 3 m/s.</summary>
    private static (List<Hit> Hits, uint First) DropOntoTwoRoundSolids(float x, float drop, float target)
    {
        var scene = new LawScene(false);
        var owner = scene.StaticSphere(Vector3.Zero, Radius, Quaternion.Identity, new LawMaterial(1f, .1f, .3f, 0f));
        scene.ChildCollider(owner, ColliderShapeKind.Sphere, new(.3f, 0f, 0f), Radius);
        var ball = scene.Sphere(new(x, Radius + Small + drop, 0f), Small, 1f, new LawMaterial(.55f, .1f, .3f, 0f), Vector3.Zero, Vector3.Zero,
            0f, -Gravity);
        scene.ContactWork(owner, new(BodyTargetKind.AllDynamic, default), target, 4.5f, Admission, 72);
        var world = scene.Admit();
        var ballSlot = (uint)world.Scene.Layout.GetColliderSlot(scene.ColliderOf(ball));
        var rows = new List<(ulong Pair, float Approach)[]>();
        var hits = new List<Hit>();
        var seen = new HashSet<uint>();
        world.Step(360, (_, state) =>
        {
            foreach (var report in state.Interactions.Works.Values.Where(report => report.Sequence != 0 && seen.Add(report.Sequence)))
                hits.Add(new(report, [.. rows[(int)report.EventOrdinal - 1].Select(row => (Solids(world, ballSlot, row.Pair), row.Approach))]));
        }, prepare: engine => engine.RowAssembled = (_, table, _) => rows.Add([.. Enumerable.Range(0, table.Count)
            .Where(row => table.Key[row].Family == RowFamily.ContactNormal).Select(row => (table.Key[row].Pair, table.Approach[row]))]));
        return (hits, (uint)world.Scene.Layout.GetColliderSlot(scene.ColliderOf(owner)));
    }

    /// <summary>The solid the ball meets in a contact pair.</summary>
    private static uint Solids(LawWorld world, uint ball, ulong pair) => Enumerable.Range(0, world.Scene.Colliders.Length)
        .Select(slot => (uint)slot).Single(slot => slot != ball && CanonicalRowOrder.Pair(slot, ball) == pair);

    [Theory]
    [InlineData(.01f, .05f, 0f)]
    [InlineData(.04f, .2f, 0f)]
    [InlineData(.01f, .5f, 0f)]
    [InlineData(.04f, .05f, 3f)]
    public void AHitOnOneOfTwoSolidsTouchedAtOnceNamesTheOneTheBallArrivedAt(float x, float drop, float target)
    {
        var (hits, _) = DropOntoTwoRoundSolids(x, drop, target);
        Assert.True(hits.Exists(hit => hit.Contacts.Any(contact => contact.Approach < Admission)),
            "Setup: at some hit the ball also touches a solid it does not arrive at.");
        Assert.All(hits, hit =>
        {
            Assert.True(hit.Report.ApproachSpeed.Value >= Admission, $"hit {hit.Report.Sequence} is reported at {hit.Report.ApproachSpeed.Value} m/s");
            Assert.Contains((hit.Report.Collider.Value, hit.Report.ApproachSpeed.Value), hit.Contacts);
        });
    }

    /// <summary>Control: a ball that lands on one solid alone reports that solid, at the speed of its fall, √(2·9.81·0.2) = 1.98 m/s. A
    /// substep of gravity is 0.02 m/s.</summary>
    [Fact]
    public void AHitOnOneSolidNamesItAtTheSpeedOfTheFall()
    {
        var (hits, first) = DropOntoTwoRoundSolids(0f, .2f, 3f);
        Assert.Single(hits[0].Contacts);
        Assert.Equal((first, ContactWorkEffect.Paid), (hits[0].Report.Collider.Value, hits[0].Report.Effect));
        Assert.Equal(MathF.Sqrt(2f * Gravity * .2f), hits[0].Report.ApproachSpeed.Value, .03f);
    }

    /// <summary>Two works of one body, one hit each, on the same strike. A weightless rod falls at 1 m/s and turns, so its middle meets one
    /// round solid at 1 m/s and its end another at 1.5 m/s in the same substep; both stop dead, and the middle takes about four times the
    /// end's load (0.81 against 0.19 N s). The work that admits 0.5 m/s names the middle's solid, as the most loaded of two that arrived;
    /// the work that admits 1.25 m/s names the end's, the only one fast enough for it. Failures excluded: one report for both works, and
    /// a hit that names the first or the fastest contact instead of the most loaded one.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EachWorkOnAPairReportsTheMostLoadedContactThatWasFastEnoughForIt(bool slowFirst)
    {
        const float round = .05f, gap = .0005f, end = .28f, fall = 1f, endFall = 1.5f;
        var dead = new LawMaterial(0f, 0f, 0f, 0f);
        var scene = new LawScene(false);
        var owner = scene.StaticSphere(new(0f, -round, 0f), round, Quaternion.Identity, dead);
        var atTheEnd = scene.ChildCollider(owner, ColliderShapeKind.Sphere, new(end, 0f, 0f), round, material: dead);
        var rod = scene.Box(new(0f, .02f + gap, 0f), new(.3f, .02f, .1f), 1f, dead, velocity: new(0f, -fall, 0f),
            angular: new(0f, 0f, (fall - endFall) / end), gravity: 0f);
        var targets = new BodyTargetSet(BodyTargetKind.NamedBody, rod);
        foreach (var admission in slowFirst ? new[] { .5f, 1.25f } : [1.25f, .5f]) scene.StorelessContactWork(owner, targets, admission, 72);
        var world = scene.Admit();
        var state = world.Step(12);
        var ledger = PhysicsGpuAbi.ReadContactWorks(state.World, state.Interactions);
        Assert.Equal(2, ledger.OccurrenceCount);
        var (slow, fast) = slowFirst ? (ledger.Occurrence(0), ledger.Occurrence(1)) : (ledger.Occurrence(1), ledger.Occurrence(0));
        Assert.Equal(slow.EventOrdinal, fast.EventOrdinal);
        Assert.Equal(((uint)world.Scene.Layout.GetColliderSlot(scene.ColliderOf(owner)), (uint)world.Scene.Layout.GetColliderSlot(atTheEnd)),
            (slow.Collider.Value, fast.Collider.Value));
        Assert.Equal(fall, slow.ApproachSpeed.Value, .05f);
        Assert.Equal(endFall, fast.ApproachSpeed.Value, .05f);
    }

    /// <summary>The shipped Bumper with an empty store, turned about the bench's depth axis, and a ball dropped on it: the Run goes on for
    /// five seconds, and every hit it reports arrived at the admission speed or faster. An empty store pays no kick; the bump is still a
    /// hit, reported as Passive.</summary>
    [Theory]
    [InlineData("ball", 25f, 0f)]
    [InlineData("ball", 40f, -.1f)]
    [InlineData("bowling", 10f, .2f)]
    [InlineData("bowling", 25f, 0f)]
    public async Task ABallOnATurnedEmptyBumperKeepsTheRunGoing(string ball, float degrees, float x)
    {
        var half = degrees * MathF.PI / 360f;
        await using var harness = await WorkshopIntegrationHarness.Running(new(new(2), WorkshopCadenceSettings.Default(), new([
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId(ball), new(1), x, 1.3f, 0f, 0f, 0f, 0f, 1f),
            PlacedParts.Bumper(new(2), 0f, 0f, 0f, 0f, qz: MathF.Sin(half), qw: MathF.Cos(half))])));
        await harness.Advance(600);
        var hits = harness.Ledgers.SelectMany(ledger => Enumerable.Range(0, ledger.OccurrenceCount).Select(ledger.Occurrence))
            .Where(hit => hit.Sequence != 0).ToArray();
        Assert.NotEmpty(hits);
        Assert.All(hits, hit => Assert.Equal((true, ContactWorkEffect.Passive), (hit.ApproachSpeed.Value >= Admission, hit.Effect)));
    }
}
