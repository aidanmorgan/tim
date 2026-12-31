using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Numerics;
using System.Runtime.InteropServices;

namespace CuriousContraptions.Gpu;

/// <summary>Where one span of a rope runs: a piece of the given length from <paramref name="Start"/> to <paramref name="End"/>, which hangs
/// if it is longer than the way between them, and then an arc on the wheel after it, from the end round <paramref name="Centre"/> by
/// <paramref name="Sweep"/> about the unit <paramref name="Axis"/>. A span without an arc has no sweep.</summary>
public readonly record struct RopeLay(Vector3 Start, Vector3 End, float Length, Vector3 Centre, Vector3 Axis, float Sweep)
{
    public static RopeLay Straight(Vector3 start, Vector3 end) => new(start, end, Vector3.Distance(start, end), end, Vector3.UnitZ, 0f);

    /// <summary>One thousandth is far above the rounding of a unit axis and moves no point of an arc visibly.</summary>
    internal bool IsValid => float.IsFinite(Start.LengthSquared() + End.LengthSquared() + Centre.LengthSquared()) && Length is >= 0f and < float.PositiveInfinity &&
        Sweep is >= 0f and < float.PositiveInfinity && MathF.Abs(Axis.LengthSquared() - 1f) < 1e-3f;

    /// <summary>Whether the rope lies on the same wheels, turning the same way, and rests on the same ones, so that there is a path between the
    /// two. The span after a wheel that a loose rope rests on has a piece of its own; after one that it runs past, it has none.</summary>
    internal bool Follows(RopeLay earlier) => (Sweep > 0f) == (earlier.Sweep > 0f) && (Length > 0f) == (earlier.Length > 0f) &&
        Vector3.Dot(Axis, earlier.Axis) > 0f;

    internal RopeLay Towards(RopeLay later, float part) => new(Vector3.Lerp(Start, later.Start, part), Vector3.Lerp(End, later.End, part),
        float.Lerp(Length, later.Length, part), Vector3.Lerp(Centre, later.Centre, part), Vector3.Normalize(Vector3.Lerp(Axis, later.Axis, part)),
        float.Lerp(Sweep, later.Sweep, part));
}

/// <summary>One span of a rope at a tick. The attachments are the sockets that it is tied or led to; <paramref name="Lay"/> is where it
/// runs, which on a wheel is not its socket.</summary>
public readonly record struct RopeSpanRead(RopeSpanId Id, RopeRouteId Route, uint Order, GpuBodyId BodyA, GpuBodyId BodyB,
    Vector3 AttachmentA, Vector3 AttachmentB, float MaximumLength, float CurrentLength,
    RopeIntegrity Integrity, RopeState State, RopeSpanId CutSpan, RopeLay Lay)
{
    /// <summary>The ropes at a moment between two ticks, <paramref name="part"/> of the way from the earlier one. A rope that is laid
    /// otherwise in the later tick, because it left a wheel, met one, or was cut, is drawn as it was in the earlier one.</summary>
    public static RopeSpanRead[] Between(ReadOnlySpan<RopeSpanRead> earlier, ReadOnlySpan<RopeSpanRead> later, float part)
    {
        var relaid = new HashSet<RopeRouteId>();
        for (var i = 0; i < earlier.Length; i++)
            if ((earlier[i].State == RopeState.Open) != (later[i].State == RopeState.Open) || !later[i].Lay.Follows(earlier[i].Lay))
                relaid.Add(earlier[i].Route);
        var between = earlier.ToArray();
        for (var i = 0; i < between.Length; i++)
        {
            if (relaid.Contains(between[i].Route)) continue;
            var a = Vector3.Lerp(earlier[i].AttachmentA, later[i].AttachmentA, part);
            var b = Vector3.Lerp(earlier[i].AttachmentB, later[i].AttachmentB, part);
            between[i] = earlier[i] with { AttachmentA = a, AttachmentB = b, CurrentLength = Vector3.Distance(a, b), Lay = earlier[i].Lay.Towards(later[i].Lay, part) };
        }
        return between;
    }

    public void Validate()
    {
        if (Id.Value == 0 || Route.Value == 0 || BodyA.Value == 0 || BodyB.Value == 0 || BodyA == BodyB ||
            !ClosedSet.IsDefined(Integrity) || !ClosedSet.IsDefined(State) || !Finite(AttachmentA) || !Finite(AttachmentB) ||
            !float.IsFinite(MaximumLength) || MaximumLength < .05f || MaximumLength > 200f ||
            !float.IsFinite(CurrentLength) || CurrentLength < 0f || CurrentLength != Vector3.Distance(AttachmentA, AttachmentB) ||
            (Integrity == RopeIntegrity.Intact) != (CutSpan.Value == 0) ||
            (Integrity == RopeIntegrity.Cut && State != RopeState.Open) || !Lay.IsValid)
            throw new ArgumentException("Invalid committed rope observation.");
    }
    private static bool Finite(Vector3 value) => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}

/// <summary>One logic node's committed observation (D6): its declared input count, which of its inputs are powered (input i at bit
/// i % 32 of word i ÷ 32 of <see cref="Powered"/>, exactly ⌈count ÷ 32⌉ words, no bit at or past the count), whether its PowerIn is
/// supplied and whether its output is active. Two reads are equal when their words are equal by content.</summary>
public readonly record struct ElectricalLogicRead(SupplyNodeId Node, GpuBodyId Owner, int InputCount, ImmutableArray<uint> Powered,
    bool Supplied, bool Active)
{
    private const int WordBits = 32;

    /// <summary>The number of words that hold <paramref name="count"/> input bits.</summary>
    public static int WordCount(int count) => (int)(((long)count + WordBits - 1) / WordBits);

    /// <summary>The powered words of <paramref name="inputs"/>, input i at bit i % 32 of word i ÷ 32.</summary>
    public static ImmutableArray<uint> Words(ReadOnlySpan<bool> inputs)
    {
        var words = new uint[WordCount(inputs.Length)];
        WriteWords(inputs, words);
        return ImmutableCollectionsMarshal.AsImmutableArray(words);
    }

    /// <summary>Writes the powered words of <paramref name="inputs"/> into <paramref name="words"/>, which holds exactly their word
    /// count: the same layout as <see cref="Words"/>, without allocating.</summary>
    public static void WriteWords(ReadOnlySpan<bool> inputs, Span<uint> words)
    {
        if (words.Length != WordCount(inputs.Length)) throw new ArgumentException("The destination must hold every input word.", nameof(words));
        words.Clear();
        for (var i = 0; i < inputs.Length; i++)
            if (inputs[i]) words[i / WordBits] |= 1u << (i % WordBits);
    }

    /// <summary>Whether declared input <paramref name="input"/> is powered.</summary>
    public bool IsPowered(int input) =>
        (uint)input < (uint)InputCount ? (Powered[input / WordBits] & (1u << (input % WordBits))) != 0
            : throw new ArgumentOutOfRangeException(nameof(input));

    /// <summary>Writes each declared input's powered state into <paramref name="destination"/>, which holds exactly the input count.</summary>
    public void CopyInputs(Span<bool> destination)
    {
        if (destination.Length != InputCount) throw new ArgumentException("The destination must hold every declared input.", nameof(destination));
        for (var i = 0; i < destination.Length; i++) destination[i] = IsPowered(i);
    }

    public void Validate()
    {
        if (Node.Value == 0 || Owner.Value == 0 || InputCount < 2 || InputCount > LogicGateRoutes.MaximumInputs || Powered.IsDefault ||
            Powered.Length != WordCount(InputCount) ||
            (Powered[^1] & ~LastWordBits(InputCount)) != 0 || (Active && !Supplied))
            throw new ArgumentException("Invalid committed electrical logic observation.");
    }

    /// <summary>The bits of the last word that hold an input: all of them when the count fills it.</summary>
    private static uint LastWordBits(int count) => count % WordBits == 0 ? uint.MaxValue : (1u << (count % WordBits)) - 1u;

    public bool Equals(ElectricalLogicRead other) =>
        Node == other.Node && Owner == other.Owner && InputCount == other.InputCount && Supplied == other.Supplied &&
        Active == other.Active && Powered.AsSpan().SequenceEqual(other.Powered.AsSpan());

    public override int GetHashCode() => HashCode.Combine(Node, Owner, InputCount, Supplied, Active);

    /// <summary>The terminal table: what each supply terminal of a logic node reads from its committed observation, given the input's
    /// ordinal for an <see cref="CuriousContraptions.Abstractions.Electrical.SupplyTerminal.Input"/>. Read every tick, so the rows are
    /// stored densely.</summary>
    private static readonly DenseRoutes<CuriousContraptions.Abstractions.Electrical.SupplyTerminal, Func<ElectricalLogicRead, int, bool>> TerminalReads = new(
        new System.Collections.Generic.Dictionary<CuriousContraptions.Abstractions.Electrical.SupplyTerminal, Func<ElectricalLogicRead, int, bool>>
        {
            [CuriousContraptions.Abstractions.Electrical.SupplyTerminal.Input] = static (read, input) => read.IsPowered(input),
            [CuriousContraptions.Abstractions.Electrical.SupplyTerminal.PowerIn] = static (read, _) => read.Supplied,
            [CuriousContraptions.Abstractions.Electrical.SupplyTerminal.Output] = static (read, _) => read.Active,
        });

    /// <summary>Whether a logic observation has a reading for <paramref name="terminal"/>.</summary>
    public static bool Reads(CuriousContraptions.Abstractions.Electrical.SupplyTerminal terminal) => TerminalReads.TryGet(terminal, out _);

    /// <summary>The reading of <paramref name="socket"/>: an input's powered state, the PowerIn supply or the output.</summary>
    public bool At(CompiledSupplySocket socket) =>
        TerminalReads.TryGet(socket.Terminal, out var read) ? read(this, socket.Input) : throw new ArgumentOutOfRangeException(nameof(socket));
}

/// <summary>One drive slot's exact supply input consumed by a committed physics tick, with its resulting motion, keyed by the typed
/// <see cref="SupplyConsumer"/> that names the slot's joint. Every prismatic slot comes first, then every revolute slot, each in
/// identity order. A prismatic slot reads its axial offset (m) and speed (m/s) between its limits, and whether its moving body was in
/// solver contact with a body other than its base during that tick. A revolute slot's coordinate is its committed signed travel (rad),
/// accumulated without wrapping, so a Continuous hinge's travel is not bounded by the ±π it reports as its limits; its speed is the
/// relative spin about the hinge axis (rad/s), and it reports no moving contact.</summary>
public readonly record struct ActuatorDriveRead(
    SupplyConsumer Drive, GpuBodyId Owner, bool SupplyClosed, bool MovingContact, float Coordinate, float Speed, float Lower,
    float Upper, PrismaticMotorRead? Motor = null)
{
    /// <summary>The slot order: prismatic slots before revolute slots, each by joint identity.</summary>
    public (SupplyConsumerKind Kind, ulong Joint) Slot =>
        SupplyConsumerRoutes.TryGet(Drive.Kind, out var route) && route.ActuatorDrive
            ? (Drive.Kind, route.Target(Drive))
            : throw new InvalidOperationException("Undefined actuator drive kind.");

    public void Validate()
    {
        if (!DriveAdmitted() || Owner.Value == 0 || !float.IsFinite(Coordinate) || !float.IsFinite(Speed) ||
            !float.IsFinite(Lower) || !float.IsFinite(Upper) || Lower > Upper)
            throw new ArgumentException("Invalid committed actuator observation.");
        Motor?.Validate();
    }

    /// <summary>Whether the drive's consumer kind is an actuator drive naming a joint, and reports a moving contact or motor only where
    /// its row does. One row read serves every check (the observation is validated every tick).</summary>
    private bool DriveAdmitted() =>
        SupplyConsumerRoutes.TryGet(Drive.Kind, out var route) && route.ActuatorDrive && route.Target(Drive) != 0 &&
        (route.ReportsMovingContact || !MovingContact && !Motor.HasValue);
}

/// <summary>Committed state of one mechanical transmission slot: its normalized reaction impulse conjugate to the driven coordinate
/// (N*s or N*m*s; zero while disengaged), and its accepted signed interface work and positive transfer (J).</summary>
public readonly record struct MechanicalTransmissionStateRead(float Impulse, float Work, float PositiveWork);

public readonly record struct MechanicalTransmissionRead(
    MechanicalTransmissionId Transmission,
    GpuBodyId Owner,
    float Closure,
    TransmissionEngagementPhase Phase)
{
    public void Validate()
    {
        if (Transmission.Value == 0 || Owner.Value == 0 || !float.IsFinite(Closure) || Closure < 0f || Closure > 1f || !ClosedSet.IsDefined(Phase))
            throw new ArgumentException("Invalid committed mechanical transmission observation.");
        var consistent = Phase switch
        {
            TransmissionEngagementPhase.Open => PhysicsDeclarationBounds.Zero(Closure),
            TransmissionEngagementPhase.Engaged => Closure == 1f,
            TransmissionEngagementPhase.Closing => Closure > 0f && Closure < 1f,
            TransmissionEngagementPhase.Opening => Closure > 0f,
            _ => false
        };
        if (!consistent) throw new ArgumentException("Committed transmission phase disagrees with its closure.");
    }
}

public readonly record struct RopeGuideRead(RopeGuideId Guide, float Travel, float Angle)
{
    public void Validate()
    {
        if (Guide.Value == 0 || !float.IsFinite(Travel) || !float.IsFinite(Angle))
            throw new ArgumentException("Invalid committed rope guide observation.");
    }
}

/// <summary>A compliant surface's committed bed deflection (Story 10.5): the depth below its rest plane of the deepest engaged
/// support sample, within its stroke; zero when nothing is engaged.</summary>
public readonly record struct CompliantSurfaceRead(GpuBodyId Frame, float Deflection)
{
    public void Validate()
    {
        if (Frame.Value == 0 || !float.IsFinite(Deflection) || Deflection < 0f)
            throw new ArgumentException("Invalid committed compliant surface observation.");
    }
}

/// <summary>Immutable committed presentation queries. Population comes from the compiled world.</summary>
public readonly struct PhysicsPresentationRead
{
    private readonly RopeSpanRead[]? _ropes;
    public ReadOnlySpan<RopeSpanRead> Ropes => _ropes;
    private readonly RopeGuideRead[]? _guides;
    public ReadOnlySpan<RopeGuideRead> Guides => _guides;
    private readonly CompliantSurfaceRead[]? _surfaces;
    public ReadOnlySpan<CompliantSurfaceRead> Surfaces => _surfaces;
    private readonly ActuatorDriveRead[]? _actuators;
    private readonly ContactLoadSensorRead[]? _loads;
    private readonly ElectricalLogicRead[]? _logic;
    private readonly MechanicalTransmissionRead[]? _transmissions;
    private readonly PrismaticRetentionRead[]? _retentions;
    public ReadOnlySpan<PrismaticRetentionRead> Retentions => _retentions;
    public ReadOnlySpan<ElectricalLogicRead> Logic => _logic;
    public ReadOnlySpan<ActuatorDriveRead> Actuators => _actuators;
    public ReadOnlySpan<ContactLoadSensorRead> Loads => _loads;
    public ReadOnlySpan<MechanicalTransmissionRead> Transmissions => _transmissions;
    public PhysicsPresentationRead(ReadOnlySpan<ActuatorDriveRead> actuators, ReadOnlySpan<ContactLoadSensorRead> loads, ReadOnlySpan<ElectricalLogicRead> logic = default,
        ReadOnlySpan<RopeSpanRead> ropes = default, ReadOnlySpan<RopeGuideRead> guides = default,
        ReadOnlySpan<CompliantSurfaceRead> surfaces = default, ReadOnlySpan<MechanicalTransmissionRead> transmissions = default, ReadOnlySpan<PrismaticRetentionRead> retentions = default)
    {
        for (var i = 0; i < surfaces.Length; i++)
        {
            surfaces[i].Validate();
            if (i > 0 && surfaces[i - 1].Frame.Value >= surfaces[i].Frame.Value)
                throw new ArgumentException("Compliant surface observations require ordered unique frames.");
        }
        for (var i = 0; i < retentions.Length; i++)
        {
            retentions[i].Validate();
            if (i > 0 && retentions[i - 1].Id.Value >= retentions[i].Id.Value)
                throw new ArgumentException("Retention observations require ordered unique identities.");
        }
        _retentions = retentions.ToArray();
        _surfaces = surfaces.ToArray();
        for (var i = 0; i < ropes.Length; i++)
        {
            ropes[i].Validate();
            if (i > 0 && ropes[i - 1].Id.Value >= ropes[i].Id.Value)
                throw new ArgumentException("Rope observations require ordered unique identities.");
        }
        _ropes = ropes.ToArray();
        for (var i = 0; i < guides.Length; i++)
        {
            guides[i].Validate();
            if (i > 0 && guides[i - 1].Guide.Value >= guides[i].Guide.Value)
                throw new ArgumentException("Rope guide observations require ordered unique identities.");
        }
        _guides = guides.ToArray();
        for (var i = 0; i < actuators.Length; i++)
        {
            actuators[i].Validate();
            if (i > 0 && actuators[i - 1].Slot.CompareTo(actuators[i].Slot) >= 0)
                throw new ArgumentException("Actuator observations require ordered unique drive slots.");
        }
        ValidateLoads(loads);
        for(var i=0;i<logic.Length;i++)
        {
            logic[i].Validate();
            if(i>0 && logic[i-1].Node.Value>=logic[i].Node.Value)
                throw new ArgumentException("Electrical logic observations require ordered unique owners.");
        }
        for (var i = 0; i < transmissions.Length; i++)
        {
            transmissions[i].Validate();
            if (i > 0 && transmissions[i - 1].Transmission.Value >= transmissions[i].Transmission.Value)
                throw new ArgumentException("Mechanical transmission observations require ordered unique identities.");
        }
        _actuators = actuators.ToArray(); _loads = loads.ToArray(); _logic=logic.ToArray(); _transmissions = transmissions.ToArray();
    }
    private static void ValidateLoads(ReadOnlySpan<ContactLoadSensorRead> loads)
    {
        for (var i = 0; i < loads.Length; i++)
        {
            var load = loads[i];
            if (load.Sensor.Value == 0 || load.Frame.Value == 0 || load.Region.Value == 0 ||
                !float.IsFinite(load.MeasuredMass) || load.MeasuredMass < 0 || !ClosedSet.IsDefined(load.Phase) ||
                (i > 0 && loads[i - 1].Sensor.Value >= load.Sensor.Value))
                throw new ArgumentException("Invalid committed contact-load observation.");
        }
    }

    public bool HasSameBits(PhysicsPresentationRead other) =>
        Actuators.SequenceEqual(other.Actuators) && Loads.SequenceEqual(other.Loads) && Logic.SequenceEqual(other.Logic) && Ropes.SequenceEqual(other.Ropes) &&
        Guides.SequenceEqual(other.Guides) && Surfaces.SequenceEqual(other.Surfaces) && Transmissions.SequenceEqual(other.Transmissions) &&
        Retentions.SequenceEqual(other.Retentions);
}
