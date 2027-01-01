using System.Globalization;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>What a random machine is drawn from. <see cref="Balls"/>: balls thrown among fixed balls and boxes. <see cref="Linked"/>: some
/// balls become boxes, planks and cylinders, and some are hinged, on a slider or on a rope. <see cref="Driven"/>: the same with a motor on
/// every hinge and a running belt. <see cref="Settling"/>: rough boxes, planks, cylinders and balls that only fall, a few of them hinged,
/// so that they come to rest.</summary>
internal enum MachineMix { Balls, Linked, Driven, Settling }

/// <summary>The kinds of part a random machine holds; the last five join or drive earlier parts.</summary>
internal enum RandomPartKind { FixedBall, FixedBox, FixedCylinder, Ball, Box, Cylinder, Belt, Hinge, Motor, Slider, Rope }

/// <summary>One part of a random machine: a solid with its place, size (<see cref="ConvexSolid"/>), mass and motion, or a link from
/// part <paramref name="A"/> (−1 the room) to part <paramref name="B"/>, <paramref name="Size"/>.X its speed, reach or length and .Y how
/// far along B's own X a hinge holds it.</summary>
internal sealed record RandomPart(RandomPartKind Kind, Vector3 At, Quaternion Turn, Vector3 Size, float Mass, LawMaterial Material,
    Vector3 Velocity, Vector3 Spin, int A = -1, int B = -1)
{
    public bool Moves => Kind is RandomPartKind.Ball or RandomPartKind.Box or RandomPartKind.Cylinder;
    public bool IsSolid => Kind <= RandomPartKind.Belt;
    public bool IsBall => Shape == SolidShape.Ball;
    public SolidShape Shape => Kind switch
    {
        RandomPartKind.Ball or RandomPartKind.FixedBall => SolidShape.Ball,
        RandomPartKind.Cylinder or RandomPartKind.FixedCylinder => SolidShape.Cylinder,
        RandomPartKind.Box or RandomPartKind.FixedBox or RandomPartKind.Belt => SolidShape.Box,
        RandomPartKind.Hinge or RandomPartKind.Motor or RandomPartKind.Slider or RandomPartKind.Rope =>
            throw new InvalidOperationException($"A {Kind} links parts and has no shape."),
        _ => throw new ArgumentOutOfRangeException(nameof(Kind), Kind, "Unknown kind of part"),
    };

    public override string ToString()
    {
        static string V(Vector3 v) => string.Create(CultureInfo.InvariantCulture, $"({v.X:G4} {v.Y:G4} {v.Z:G4})");
        if (!IsSolid) return string.Create(CultureInfo.InvariantCulture, $"{Kind} from {A} to {B} at {V(At)}, {Size.X:G4}");
        var size = IsBall ? string.Create(CultureInfo.InvariantCulture, $"r {Size.X:G4}") : V(Size);
        var place = string.Create(CultureInfo.InvariantCulture, $"{Kind} {size} at {V(At)} turn ({Turn.X:G4} {Turn.Y:G4} {Turn.Z:G4} {Turn.W:G4}) bounce {Material.Restitution:G3} friction {Material.Friction:G3} rolling {Material.Rolling:G3}");
        return Moves ? string.Create(CultureInfo.InvariantCulture, $"{place} {Mass:G4} kg v {V(Velocity)} w {V(Spin)}") : place;
    }
}

/// <summary>A machine drawn from a fixed seed inside a closed room 3 m wide, 3 m high and 1.4 m deep. The seed gives the same machine every
/// time, and a machine may be built again with parts left out, so a failure is shown on the smallest one that still has it.</summary>
internal sealed record RandomMachine(int Seed, MachineMix Mix, IReadOnlyList<RandomPart> Parts)
{
    public static readonly Vector3 RoomLow = new(-1.5f, 0f, -.7f), RoomHigh = new(1.5f, 3f, .7f);
    private const float Weight = -9.81f;

    /// <summary>The machine of <paramref name="seed"/>: the room's six walls, 3 to 6 fixed parts below, 3 to 8 moving ones thrown among
    /// them from above, from 0.02 to 20 kg, and by <paramref name="mix"/> what links and drives them.</summary>
    public static RandomMachine Draw(int seed, MachineMix mix)
    {
        var draw = new Draws(seed);
        var parts = new List<RandomPart>();
        Vector3 middle = .5f * (RoomLow + RoomHigh), half = .5f * (RoomHigh - RoomLow);
        const float wall = .5f;
        foreach (var side in new[] { -Vector3.UnitY, Vector3.UnitY, -Vector3.UnitX, Vector3.UnitX, -Vector3.UnitZ, Vector3.UnitZ })
            parts.Add(Fixed(RandomPartKind.FixedBox, middle + side * (half + new Vector3(wall)),
                Vector3.Abs(side) * wall + (Vector3.One - Vector3.Abs(side)) * (half + new Vector3(wall)), Quaternion.Identity, draw.Material()));
        for (var i = 0; i < 3 + seed % 4; i++)
        {
            var at = draw.Point(new(-1.3f, .1f, -.4f), new(1.3f, 1.2f, .4f));
            parts.Add(i % 2 == 0 ? Fixed(RandomPartKind.FixedBall, at, new(draw.In(.15f, .4f), 0f, 0f), Quaternion.Identity, draw.Material())
                : Fixed(RandomPartKind.FixedBox, at, draw.Point(new(.1f, .05f, .1f), new(.4f, .3f, .4f)), draw.Turn(), draw.Material()));
        }
        for (var i = 0; i < 3 + seed % 6; i++)
            if (Thrown(draw, parts) is { } ball) parts.Add(ball);
        if (mix != MachineMix.Balls) Link(new(~seed), parts, mix);
        return new(seed, mix, parts);
    }

    private static RandomPart Fixed(RandomPartKind kind, Vector3 at, Vector3 size, Quaternion turn, LawMaterial material) =>
        new(kind, at, turn, size, 0f, material, Vector3.Zero, Vector3.Zero);

    /// <summary>A ball in the free upper part of the room, clear of the balls thrown before it; null when 60 places were all taken.</summary>
    private static RandomPart? Thrown(Draws draw, List<RandomPart> parts)
    {
        var radius = draw.In(.08f, .3f);
        for (var trial = 0; trial < 60; trial++)
        {
            var at = draw.Point(new(-1.1f, 1.7f, -.35f), new(1.1f, 2.6f, .35f));
            if (parts.Any(p => p.Moves && Vector3.Distance(p.At, at) <= p.Size.X + radius + .01f)) continue;
            return new(RandomPartKind.Ball, at, Quaternion.Identity, new(radius, 0f, 0f), MathF.Pow(10f, draw.In(-1.7f, 1.3f)), draw.Material(),
                draw.Point(new(-20f, -20f, -10f), new(20f, 20f, 10f)), draw.Point(new(-30f), new(30f)));
        }
        return null;
    }

    /// <summary>The cylinders' radius and half length as shares of the ball they fit in: a disc, a can and a rod.</summary>
    private static Vector3[] Cylinders => [new(.9f, .25f, .9f), new(.6f, .7f, .6f), new(.3f, .9f, .3f)];

    /// <summary>Turns every other ball into a box or a plank that fits inside it and every third part into a cylinder, which starts lying,
    /// standing or leaning, slows them all to what falls and shoves give, and links some: a hinge to the room, a slider in the room, a rope
    /// between two. The last fixed ball becomes a cylinder too.</summary>
    private static void Link(Draws draw, List<RandomPart> parts, MachineMix mix)
    {
        // Rougher, softer parts that a player would see come to rest: at most half the bounce, and grip and rolling loss in every one.
        for (var i = 0; i < parts.Count; i++)
            parts[i] = parts[i] with { Material = new(.5f * parts[i].Material.Restitution, .1f, .2f + parts[i].Material.Friction, .02f + parts[i].Material.Rolling) };
        var moving = Enumerable.Range(0, parts.Count).Where(i => parts[i].Moves).ToArray();
        for (var n = 0; n < moving.Length; n++)
        {
            var part = parts[moving[n]] with { Velocity = .2f * parts[moving[n]].Velocity, Spin = .2f * parts[moving[n]].Spin };
            var shape = n % 4 == 1 ? new Vector3(.57f) : new Vector3(.9f, .15f, .35f);
            // Every other settling machine holds no ball: one that spins on its place keeps what it touches awake.
            var ball = n % 2 == 0 && (mix != MachineMix.Settling || moving.Length % 2 == 0);
            parts[moving[n]] = (n + moving.Length) % 3 == 2 ? Round(part, RandomPartKind.Cylinder) : ball ? part
                : part with { Kind = RandomPartKind.Box, Size = shape * part.Size.X, Turn = draw.Turn() };
        }
        var fixedBall = parts.FindLastIndex(part => part.Kind == RandomPartKind.FixedBall);
        parts[fixedBall] = Round(parts[fixedBall], RandomPartKind.FixedCylinder);
        if (mix == MachineMix.Settling)
        {
            foreach (var i in moving) parts[i] = parts[i] with { Velocity = Vector3.Zero, Spin = Vector3.Zero };
            if (moving.Length % 4 == 0) parts.Add(Join(RandomPartKind.Hinge, moving[1], 0f));
            return;
        }
        if (moving.Length > 1) parts.Add(Join(mix == MachineMix.Driven ? RandomPartKind.Motor : RandomPartKind.Hinge, moving[1],
            draw.In(2f, 12f)));
        if (moving.Length > 2) parts.Add(Join(RandomPartKind.Slider, moving[2], .5f));
        if (moving.Length > 4) parts.Add(Join(RandomPartKind.Rope, moving[4],
            Vector3.Distance(parts[moving[3]].At, parts[moving[4]].At) + draw.In(0f, .3f)) with { A = moving[3] });
        if (mix == MachineMix.Driven) parts.Add(Fixed(RandomPartKind.Belt, new(draw.In(-.8f, .8f), 1.3f, 0f), new(.05f, .5f, .3f),
            Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2f), new(0f, .1f, .8f, 0f)));

        RandomPart Round(RandomPart ball, RandomPartKind kind)
        {
            var heading = Quaternion.CreateFromAxisAngle(Vector3.UnitY, draw.In(-3f, 3f));
            var start = (int)draw.In(0f, 3f) switch
            {
                0 => Quaternion.Identity,
                1 => heading * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2f),
                _ => draw.Turn(),
            };
            // The engine admits no cylinder under 1/16 m radius; a small ball's rod is thicker and shorter instead.
            var size = Cylinders[Math.Min((int)draw.In(0f, 3f), 2)] * ball.Size.X;
            size.X = size.Z = MathF.Max(size.X, .065f);
            size.Y = MathF.Min(size.Y, MathF.Sqrt(ball.Size.X * ball.Size.X - size.X * size.X));
            return ball with { Kind = kind, Size = size, Turn = start };
        }

        // A hinge holds a box or a cylinder by its side in every other machine, otherwise by its middle.
        RandomPart Join(RandomPartKind kind, int body, float size)
        {
            var end = kind == RandomPartKind.Hinge && draw.In(0f, 1f) < .5f ? parts[body].Size.X : 0f;
            return new(kind, parts[body].At + Vector3.Transform(new(end, 0f, 0f), parts[body].Turn), parts[body].Turn, new(size, end, 0f), 0f,
                default, Vector3.Zero, Vector3.Zero, -1, body);
        }
    }

    /// <summary>The machine without part <paramref name="index"/> and without what was linked to it.</summary>
    public RandomMachine Without(int index)
    {
        int Moved(int i) => i > index ? i - 1 : i;
        return this with { Parts = [.. Parts.Where((p, i) => i != index && (p.IsSolid || (p.A != index && p.B != index)))
            .Select(p => p with { A = Moved(p.A), B = Moved(p.B) })] };
    }

    public BuiltMachine Build()
    {
        var scene = new LawScene(bench: false);
        var ids = new GpuBodyId[Parts.Count];
        for (var i = 0; i < Parts.Count; i++)
            if (Parts[i].IsSolid) ids[i] = Solid(scene, Parts[i]);
        GpuBodyId? room = null;
        for (var i = 0; i < Parts.Count; i++)
        {
            var link = Parts[i];
            if (link.IsSolid) continue;
            if (link.Kind == RandomPartKind.Rope) { scene.Tensile(ids[link.A], ids[link.B], link.Size.X); continue; }
            // The room's own anchor for hinges and sliders is a small fixed ball outside the walls, so leaving a wall out leaves the joint.
            room ??= scene.StaticSphere(Outside, .05f, Quaternion.Identity, LawMaterial.Bench);
            ConstraintFrame at = new(link.At - Outside, link.Turn);
            if (link.Kind == RandomPartKind.Slider)
                scene.Prismatic(room.Value, ids[link.B], at, ConstraintFrame.Identity, -link.Size.X, link.Size.X, 0f, 2f * Parts[link.B].Mass, ConnectedCollision.Disabled);
            else
            {
                var hinge = scene.Revolute(room.Value, ids[link.B], at, new(new(link.Size.Y, 0f, 0f), Quaternion.Identity), -MathF.PI, MathF.PI,
                    .5f * Parts[link.B].Mass * Parts[link.B].Size.X, travel: RevoluteTravel.Continuous);
                if (link.Kind == RandomPartKind.Motor) scene.RevoluteDrive(hinge, link.Size.X, 20f, link.Size.X);
            }
        }
        return new(this, scene.Admit(), ids);
    }

    private static readonly Vector3 Outside = new(0f, 5f, 0f);

    private static GpuBodyId Solid(LawScene scene, RandomPart part)
    {
        switch (part.Kind)
        {
            case RandomPartKind.FixedBall: return scene.StaticSphere(part.At, part.Size.X, part.Turn, part.Material);
            case RandomPartKind.FixedBox: return scene.StaticBox(part.At, part.Size, part.Turn, part.Material);
            case RandomPartKind.Ball:
                return scene.Sphere(part.At, part.Size.X, part.Mass, part.Material, part.Velocity, part.Spin, 0f, Weight);
            case RandomPartKind.Box:
                return scene.Box(part.At, part.Size, part.Mass, part.Material, part.Turn, part.Velocity, part.Spin, Weight);
            case RandomPartKind.FixedCylinder: return scene.StaticCylinder(part.At, part.Size.X, part.Size.Y, part.Turn, part.Material);
            case RandomPartKind.Cylinder:
                return scene.Cylinder(part.At, part.Size.X, part.Size.Y, part.Mass, part.Material, part.Turn, part.Velocity, part.Spin, Weight);
            case RandomPartKind.Belt:
                var belt = scene.StaticBox(part.At, part.Size, part.Turn, part.Material);
                var drumAt = part.At with { Y = -3f };
                var drum = scene.Sphere(drumAt, .1f, 1f, part.Material, Vector3.Zero, Vector3.Zero, 0f, 0f);
                var back = Quaternion.Conjugate(part.Turn);
                var shaft = scene.Revolute(belt, drum, new(Vector3.Transform(drumAt - part.At, back), back), ConstraintFrame.Identity, -MathF.PI,
                    MathF.PI, 0f, travel: RevoluteTravel.Continuous);
                scene.RevoluteDrive(shaft, 5f, 20f, 5f);
                scene.DrivenSurface(belt, shaft, Vector3.UnitY, .1f);
                return belt;
            case RandomPartKind.Hinge or RandomPartKind.Motor or RandomPartKind.Slider or RandomPartKind.Rope:
                throw new InvalidOperationException($"A {part.Kind} links parts and is no solid.");
            default: throw new ArgumentOutOfRangeException(nameof(part), part.Kind, "Unknown kind of part");
        }
    }

    public override string ToString() => $"seed {Seed} ({Mix}), {Parts.Count} parts:\n  " +
        string.Join("\n  ", Parts.Select((p, i) => $"{i}: {p}"));

    /// <summary>The draws of one seed.</summary>
    private sealed class Draws(int seed)
    {
        private readonly Random _random = new(seed);

        public float In(float low, float high) => low + (high - low) * (float)_random.NextDouble();
        public Vector3 Point(Vector3 low, Vector3 high) => new(In(low.X, high.X), In(low.Y, high.Y), In(low.Z, high.Z));
        public Quaternion Turn() => Quaternion.CreateFromYawPitchRoll(In(-3f, 3f), In(-3f, 3f), In(-3f, 3f));
        public LawMaterial Material() => new(In(0f, .95f), .1f, In(0f, .6f), In(0f, .02f));
    }
}

/// <summary>A random machine admitted to the engine: its world and the body of each of its solids.</summary>
internal sealed record BuiltMachine(RandomMachine Machine, LawWorld World, GpuBodyId[] Ids);
