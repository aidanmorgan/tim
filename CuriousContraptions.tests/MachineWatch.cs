using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>What always holds while a machine plays (<see cref="MachineWatch"/> says how each is measured).</summary>
internal enum MachineRule { Runs, StaysInside, NothingSinksAtRest, JointsHold, NoFreeEnergy, FallsAsleep }

/// <summary>A rule broken: when, by how much and by which part.</summary>
internal sealed record Breach(MachineRule Rule, int Tick, string What);

/// <summary>Plays one machine and notes the first breach of each rule. It reads committed states only and measures depth, joints and
/// energy from the declared shapes, never from the engine's own contacts or ledgers.</summary>
internal sealed class MachineWatch
{
    /// <summary>Physics Core §7: Resting Penetration, 1/512 m, and Joint Rest Error, 0.5 mm.</summary>
    private const float RestDepth = 1f / 512f, JointAtRest = .0005f;

    /// <summary>§7 Island Energy: an event's window in ticks, and how far what it adds may carry a body, 1/128 m.</summary>
    private const int Window = 10;
    private const float Carried = 1f / 128f;

    /// <summary>A machine stands still when for 2 s no part has moved 2 mm or visibly turned a hundredth of a radian (2 mm at 0.2 m):
    /// nothing a player can see. It then sleeps, the rest rule asking for half a second only, unless a ball or a cylinder spins on its
    /// place: that it spins on for long is the gap ENGINE-SPIN-REST.</summary>
    private const int StillTicks = 240;
    private const float StillMove = .002f, StillTurn = .01f;

    private readonly BuiltMachine _built;
    private readonly RandomMachine _machine;
    private readonly int[] _moving, _solids;
    private readonly float _lightest, _weight;
    private readonly bool _paid;
    private readonly List<Breach> _breaches = [];
    private readonly Queue<float> _energies = new();
    private float _lowest = float.PositiveInfinity;
    private readonly Queue<float> _excess = new();
    private LawBody[] _still = [];
    private int _stillFrom, _spun;

    private MachineWatch(BuiltMachine built)
    {
        _built = built; _machine = built.Machine;
        _solids = [.. Enumerable.Range(0, _machine.Parts.Count).Where(i => _machine.Parts[i].IsSolid)];
        _moving = [.. _solids.Where(i => _machine.Parts[i].Moves)];
        _lightest = _moving.Length == 0 ? 1f : _moving.Min(i => _machine.Parts[i].Mass);
        _weight = _moving.Sum(i => _machine.Parts[i].Mass) * 9.81f;
        _paid = _machine.Parts.Any(p => p.Kind is RandomPartKind.Motor or RandomPartKind.Belt);
    }

    /// <summary>The first breach of each rule in <paramref name="seconds"/> of play, and whether the machine came to rest and had to
    /// sleep.</summary>
    public static (IReadOnlyList<Breach> Breaches, bool Stood) Play(RandomMachine machine, float seconds)
    {
        var watch = new MachineWatch(machine.Build());
        var world = watch._built.World;
        watch._still = watch.Read(world.Initial);
        watch._energies.Enqueue(watch.Energy(watch._still));
        var stood = false;
        world.Step((int)(seconds * world.TicksPerSecond), (tick, state) => stood |= watch.See(tick, state), supplied: true);
        return (watch._breaches, stood);
    }

    /// <summary>Every solid's state, indexed as the machine's parts; a link has none.</summary>
    private LawBody[] Read(Func<GpuBodyId, LawBody> body) => [.. _machine.Parts.Select((p, i) => p.IsSolid ? body(_built.Ids[i]) : default)];

    private void Break(MachineRule rule, int tick, string what)
    {
        if (_breaches.All(b => b.Rule != rule)) _breaches.Add(new(rule, tick, what));
    }

    /// <summary>Whether the machine stands still at this tick with no ball spinning and nothing driven, so that it had to sleep.</summary>
    private bool See(int tick, LawState state)
    {
        var bodies = Read(id => state[id]);
        var failure = PhysicsGpuAbi.ReadFailure(state.World);
        if (failure != PhysicsFailure.None || bodies.Any(b => !b.Finite))
        {
            Break(MachineRule.Runs, tick, $"{failure}, finite: {bodies.All(b => b.Finite)}");
            return false;
        }
        Inside(tick, bodies);
        if (!_paid) Energetic(tick, bodies);
        Joined(tick, bodies, atRest: false);
        if (_moving.Any(i => bodies[i].Angular.Length() * StillTicks / 120f > StillTurn)) _spun = tick;
        if (!Still(tick, bodies)) return false;
        Joined(tick, bodies, atRest: true);
        Sunk(tick, bodies);
        // §5.3: a running motor or belt keeps awake whatever touches it, however still that stands.
        if (_paid || tick - _spun < StillTicks) return false;
        foreach (var i in _moving)
            if (!state.Asleep(_built.Ids[i])) Break(MachineRule.FallsAsleep, tick, $"part {i} is awake {StillTicks} ticks after the last movement");
        return true;
    }

    /// <summary>No part's middle leaves the room or enters a fixed part: a part that passes through a wall must do one or the other.</summary>
    private void Inside(int tick, LawBody[] bodies)
    {
        foreach (var i in _moving)
        {
            var at = bodies[i].Position;
            if (Vector3.Clamp(at, RandomMachine.RoomLow, RandomMachine.RoomHigh) != at) Break(MachineRule.StaysInside, tick, $"part {i} is at {at}, outside the room");
            foreach (var j in _solids)
                if (!_machine.Parts[j].Moves && Solid(j, bodies).Holds(at)) Break(MachineRule.StaysInside, tick, $"part {i} has its middle in part {j}");
        }
    }

    private ConvexSolid Solid(int i, LawBody[] bodies) => new(_machine.Parts[i].Shape, bodies[i].Position, bodies[i].Rotation, _machine.Parts[i].Size);

    /// <summary>Whether no part has visibly moved for <see cref="StillTicks"/>; a part that has starts the count again from here.</summary>
    private bool Still(int tick, LawBody[] bodies)
    {
        foreach (var i in _moving)
            if (Vector3.Distance(bodies[i].Position, _still[i].Position) > StillMove || Turned(_machine.Parts[i].Shape, bodies[i].Rotation, _still[i].Rotation) > StillTurn)
            {
                _still = bodies; _stillFrom = tick;
                return false;
            }
        return tick - _stillFrom >= StillTicks;
    }

    /// <summary>How far a part has visibly turned, in radians: a ball not at all, and a cylinder only with its axis.</summary>
    private static float Turned(SolidShape shape, Quaternion now, Quaternion then) => shape switch
    {
        SolidShape.Ball => 0f,
        SolidShape.Cylinder => Vector3.Distance(Vector3.Transform(Vector3.UnitY, now), Vector3.Transform(Vector3.UnitY, then)),
        SolidShape.Box => 2f * MathF.Sqrt(MathF.Max(0f, 1f - MathF.Pow(Quaternion.Dot(now, then), 2f))),
        _ => throw new ArgumentOutOfRangeException(nameof(shape), shape, "Unknown shape"),
    };

    private void Sunk(int tick, LawBody[] bodies)
    {
        foreach (var i in _moving)
            foreach (var j in _solids)
            {
                if (i == j || (_machine.Parts[j].Moves && j < i)) continue;
                var depth = ConvexOverlap.Depth(Solid(i, bodies), Solid(j, bodies));
                if (depth >= RestDepth) Break(MachineRule.NothingSinksAtRest, tick, $"part {i} rests {depth * 1000f:F2} mm deep in part {j}");
            }
    }

    /// <summary>At rest a joint is no more than §7's 0.5 mm open. §7 sets no bound on a moving joint; one that opens as far as half its
    /// part's thickness has come off, and the part goes on without it.</summary>
    private void Joined(int tick, LawBody[] bodies, bool atRest)
    {
        foreach (var link in _machine.Parts)
        {
            if (link.IsSolid) continue;
            var body = bodies[link.B];
            var gap = link.Kind switch
            {
                RandomPartKind.Rope => Vector3.Distance(bodies[link.A].Position, body.Position) - link.Size.X,
                RandomPartKind.Slider => OffRail(link, body.Position),
                RandomPartKind.Hinge or RandomPartKind.Motor =>
                    Vector3.Distance(body.Position + Vector3.Transform(new(link.Size.Y, 0f, 0f), body.Rotation), link.At),
                RandomPartKind.FixedBall or RandomPartKind.FixedBox or RandomPartKind.FixedCylinder or RandomPartKind.Ball or RandomPartKind.Box or
                    RandomPartKind.Cylinder or RandomPartKind.Belt => throw new InvalidOperationException($"A {link.Kind} links no parts."),
                _ => throw new ArgumentOutOfRangeException(nameof(bodies), link.Kind, "Unknown kind of part"),
            };
            var size = _machine.Parts[link.B].Size;
            var open = atRest ? JointAtRest : _machine.Parts[link.B].IsBall ? size.X : MathF.Min(size.X, MathF.Min(size.Y, size.Z));
            if (gap > open) Break(MachineRule.JointsHold, tick, $"{link.Kind} of part {link.B} is {gap * 1000f:F2} mm open, more than {open * 1000f:F1}");
        }
    }

    /// <summary>How far a slider's part is beside its rail, the rail's own Y, or past its end.</summary>
    private static float OffRail(RandomPart rail, Vector3 at)
    {
        var way = Vector3.Transform(Vector3.UnitY, rail.Turn);
        var along = Vector3.Dot(at - rail.At, way);
        return MathF.Max(Vector3.Distance(at, rail.At + along * way), MathF.Abs(along) - rail.Size.X);
    }

    /// <summary>§7 Island Energy on the whole machine: past an event's window of ten ticks it holds no more than the least it held before,
    /// and within it the excess, given whole to the lightest part, carries that part less than 1/128 m. The energy that push-out gives
    /// back belongs to the machine: raising every part by a resting depth.</summary>
    private void Energetic(int tick, LawBody[] bodies)
    {
        var energy = Energy(bodies);
        _energies.Enqueue(energy);
        if (_energies.Count > Window) _lowest = MathF.Min(_lowest, _energies.Dequeue());
        var raised = _weight * RestDepth;
        if (energy > _lowest + raised) Break(MachineRule.NoFreeEnergy, tick, $"{energy:G5} J, ten ticks after no more than {_lowest:G5} J");
        // The sum over the window of √(2X/m)·T, X the excess over the least within the window.
        _excess.Enqueue(MathF.Sqrt(2f * MathF.Max(0f, energy - MathF.Min(_lowest, _energies.Min()) - raised) / _lightest) / 120f);
        if (_excess.Count > Window) _excess.Dequeue();
        if (_excess.Sum() > Carried)
            Break(MachineRule.NoFreeEnergy, tick, $"{energy:G5} J after {_energies.Min():G5} J carries {_lightest:G3} kg by {_excess.Sum() * 1000f:F1} mm in ten ticks");
    }

    private float Energy(LawBody[] bodies)
    {
        var sum = 0f;
        foreach (var i in _moving)
        {
            var part = _machine.Parts[i]; var body = bodies[i];
            var spin = Vector3.Transform(body.Angular, Quaternion.Conjugate(body.Rotation));
            var s = part.Size * part.Size;
            var inertia = part.Shape switch
            {
                SolidShape.Ball => new Vector3(.4f * s.X),
                SolidShape.Cylinder => new Vector3(s.X / 4f + s.Y / 3f, s.X / 2f, s.X / 4f + s.Y / 3f),
                SolidShape.Box => new Vector3(s.Y + s.Z, s.X + s.Z, s.X + s.Y) / 3f,
                _ => throw new ArgumentOutOfRangeException(nameof(bodies), part.Shape, "Unknown shape"),
            };
            sum += part.Mass * (.5f * body.Velocity.LengthSquared() + .5f * Vector3.Dot(inertia, spin * spin) + 9.81f * body.Position.Y);
        }
        return sum;
    }
}
