using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>Which contact is which while two boxes touch (Physics Core §5.3, the names of box contacts). A contact that gets a new name
/// loses the mark that it carried load, so the solver starts without it; its friction stays, for that goes by the pair. The names cannot be seen from outside a Run, so they are read through the solver kernel test
/// interface (<see cref="WorkshopPhysicsEngine.RowAssembled"/>) in every substep of a Run.</summary>
public sealed class BoxContactNameTests(ITestOutputHelper output)
{
    private const float Reach = .1f;
    private static readonly LawMaterial Dead = new(0f, .1f, .5f, 0f);

    // A 1 kg post, 0.2 m wide and 0.6 m high, stands on an equal one, 3 cm and 2 cm off its middle, and starts leaning by 2 mrad. It rocks
    // from one foot to the other, and keeps about 0.85 of its speed at each change: 1 − 1.5 × 0.1² ÷ (0.1² + 0.3²). As it leans one way and
    // then the other, now its own face and now the lower post's is the better one to clip against, by 3 cm × the lean. Expected: each of
    // the four contacts keeps its name for as long as the post rocks, at the same place (5 mm; the four lie at least 17 cm apart). Failure
    // excluded: a name that holds which post does the clipping, so that all four contacts are new at each change.
    [Fact]
    public void ContactsOfTwoBoxesThatRockOnEachOtherKeepTheirNames()
    {
        const float lean0 = .002f;
        var scene = new LawScene(bench: false);
        scene.StaticBox(new(0f, 1f, 0f), new(Reach, .3f, Reach), material: Dead);
        var cube = scene.Box(new(.03f, 1.6f + Reach * lean0, .02f), new(Reach, .3f, Reach), 1f, Dead,
            Quaternion.CreateFromAxisAngle(Vector3.UnitZ, lean0));
        var world = scene.Admit();
        var places = new Dictionary<int, Vector3>();
        int substeps = 0, moved = 0, leansOneWay = 0, leansOther = 0;
        world.Step(world.TicksPerSecond / 2, (_, state) =>
        {
            var lean = Vector3.Transform(Vector3.UnitY, state[cube].Rotation).X;
            if (lean > 1e-4f) leansOneWay++;
            if (lean < -1e-4f) leansOther++;
        }, prepare: engine => engine.RowAssembled = (_, _, _) =>
        {
            if (engine.CapturedSources.Contacts.Count == 0) return;
            substeps++;
            foreach (var contact in engine.CapturedSources.Contacts)
            {
                var place = new Vector3(contact.Px, contact.Py, contact.Pz);
                if (places.TryAdd(contact.Feature, place)) continue;
                if (Vector3.Distance(places[contact.Feature], place) > .005f) moved++;
            }
        });
        output.WriteLine($"{substeps} substeps, {places.Count} names, leans {leansOneWay} and {leansOther} ticks");
        Assert.True(leansOneWay > 0 && leansOther > 0, $"precondition: the post leans {leansOneWay} ticks one way and {leansOther} the other");
        Assert.Equal(4, places.Count);
        Assert.Equal(0, moved);
    }

    // A 1 kg cube of 0.2 m turns at 7 rad/s about its lower right edge on a floor: more than the 5.5 rad/s it takes to lift its middle over
    // that edge, so it tips onto its side. Expected: no contact of the side has a name that a contact of the bottom had. Failure excluded:
    // corners that are only numbered, first to fourth, so that a corner of the new face takes over the mark of one that has lifted. It does
    // not show that the faces are in the name: the sides that cross differ here too.
    [Fact]
    public void ABoxThatTipsOverItsEdgeGetsNewContacts()
    {
        const float spin = 7f;
        var scene = new LawScene(bench: false);
        scene.StaticBox(new(0f, .5f, 0f), new(2f, .5f, 2f), material: Dead);
        // The middle lies (−Reach, Reach) from the edge, so a turn of −spin about z carries it along (Reach, Reach) × spin.
        var cube = scene.Box(new(0f, 1f + Reach, 0f), new(Reach), 1f, Dead, velocity: new(spin * Reach, spin * Reach, 0f), angular: new(0f, 0f, -spin));
        var world = scene.Admit();
        HashSet<int> standing = [], lying = [];
        var names = new List<int>();
        var end = world.Step(2 * world.TicksPerSecond, (_, state) =>
        {
            var up = Vector3.Transform(Vector3.UnitY, state[cube].Rotation).Y;
            if (up > .9f) standing.UnionWith(names);
            if (up < .1f) lying.UnionWith(names);
            names.Clear();
        }, prepare: engine => engine.RowAssembled = (_, _, _) =>
            names.AddRange(engine.CapturedSources.Contacts.Select(contact => contact.Feature)));
        output.WriteLine($"standing {string.Join(' ', standing)}; lying {string.Join(' ', lying)}");
        Assert.InRange(Vector3.Transform(Vector3.UnitY, end[cube].Rotation).Y, -.01f, .01f);
        Assert.NotEmpty(standing);
        Assert.Equal(4, lying.Count);
        Assert.Empty(standing.Intersect(lying));
    }

    // A box of 0.2 × 0.1 × 0.3 m lies on a larger floor, once on its bottom and once turned by 180° about a horizontal axis, on its top.
    // Each contact is a corner, where a left or right side crosses a front or back one, and both faces have the same four such pairs.
    // Expected: four contacts each time, and no name in both. Failure excluded: names made of the crossing sides alone, which are the same
    // four for the two faces, so that the top takes over the marks of the bottom.
    [Fact]
    public void OppositeFacesOfABoxHaveDifferentContacts()
    {
        var onBottom = NamesAtRest(Quaternion.Identity);
        var onTop = NamesAtRest(Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI));
        output.WriteLine($"on its bottom {string.Join(' ', onBottom)}; on its top {string.Join(' ', onTop)}");
        Assert.Equal((4, 4), (onBottom.Count, onTop.Count));
        Assert.Empty(onBottom.Intersect(onTop));
    }

    private static HashSet<int> NamesAtRest(Quaternion rotation)
    {
        const float halfHeight = .05f;
        var scene = new LawScene(bench: false);
        scene.StaticBox(new(0f, .5f, 0f), new(2f, .5f, 2f), material: Dead);
        scene.Box(new(0f, 1f + halfHeight, 0f), new(Reach, halfHeight, .15f), 1f, Dead, rotation);
        var world = scene.Admit();
        var names = new HashSet<int>();
        world.Step(world.TicksPerSecond / 4, (_, _) => { }, prepare: engine => engine.RowAssembled = (_, _, _) =>
            names.UnionWith(engine.CapturedSources.Contacts.Select(contact => contact.Feature)));
        return names;
    }
}
