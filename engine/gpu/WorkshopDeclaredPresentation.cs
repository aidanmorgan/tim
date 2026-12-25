using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Gpu;



/// <summary>Animation-owned evaluation of every declared binding: committed-state queries from each committed read, and one-shot
/// cues from the event ring (Story 9A.23/9A.25b). Main-thread code only applies the resulting property samples.</summary>
public sealed class WorkshopDeclaredPresentation : IWorkshopDeclaredPresentation
{
    private sealed class Track
    {
        /// <summary>An event clip's cue times not yet reached by the presentation clock, oldest first.</summary>
        public List<PhysicalTime> Cues = new(8);
        /// <summary>A HoldFirst cue has taken its one event; a new installation (Run or Reset) starts without it.</summary>
        public bool Held;
        /// <summary>A timed Once endpoint transition queued until the presentation clock reaches its committed cue time.</summary>
        public List<(PhysicalTime At, AnimationEndpoint Endpoint)> EndpointCues = new(4);
        /// <summary>A follow target queued until the presentation clock reaches its committed cue time.</summary>
        public List<(PhysicalTime At, AnimationValue Target)> FollowCues = new(4);
        public required GpuBodyId Owner;
        public required int Index;
        public required CompiledPresentationBinding Declaration;
        public required PresentationDriverRoute Driver;
        public required PresentationDriverRules.CurveRoute Curve;
        public required AnimationProperty Channel;
        public required Func<float, AnimationValue> CreateValue;
        public required PresentationDriverRules.MappingRoute Mapping;
        public Func<Track, WorkshopRead, float>? Discrete;
        public required AnimationTargetId Target;
        public required ActivationNodeDeclaration Node;
        public SupplyConsumer? Actuator;
        public GpuBodyId CoordinateOwner;
        public float Capacity;
        public ElectricalSourceId Source;
        public SupplyNodeId SupplyNode;
        public required IActivationProgram Network;
        public IAnimationHandle? Handle;
        public float Input;
        public AnimationValue FollowTarget;
        public AnimationValue ImmediateSample;
        public RopeGuideId Guide;
        public MechanicalTransmissionId Transmission;
        public PrismaticRetentionId Retention;
        public FiniteWorkActuatorId FiniteWork;
        public EnergyStoreId Store;
        public GasStoreId GasStore;
        public AirflowSourceId Airflow;
        public CommittedRatePhase? RatePhase;
        public float DryRadius;
        public IntegrityObservationId Integrity;
        public GpuEventSourceId EventSource;
        public GpuBodyId StoreOwner;
        public float StoreCapacity;
        public ChamberRegionId Region;
        public bool Visible = true;
    }

    private readonly record struct StagedTrack(float Input, CommittedRatePhase.Segment? PendingRate, AnimationValue Projected);
    private readonly List<MechanicalLinkGeometry> _geometry = new();
    private readonly List<MechanicalLinkSample> _geometrySamples = new();
    /// <summary>The existing worker turn supplies its qualified lower master bound. Never relabel a newer physical read
    /// with the earlier animation deadline; defer that read until an existing turn can causally observe it.</summary>
    public IReadOnlyList<MechanicalLinkSample> MechanicalSamples(WorkshopSchedule schedule, PulseOrdinal pulse, MasterTimeNanoseconds observedAt)
    {
        _geometrySamples.Clear();
        if (schedule.World.WorldGeneration != _latest.Read.Epoch || schedule.World.Epoch != _latest.Projection ||
            schedule.Settings != _construction.Settings) throw new ArgumentException("Foreign geometry schedule.");
        if (observedAt.Value < schedule.InstalledAt.Value || pulse.Value < schedule.FirstAnimation.Value ||
            WorkshopPulse.Deadline(schedule.Settings.AnimationRate, pulse).Value > observedAt.Value ||
            _latest.Read.Tick.Value < schedule.World.AnchorTick.Value ||
            _latest.Read.Tick.Value > WorkshopProjection.DueTick(schedule.World, schedule.Settings, observedAt).Value)
            return _geometrySamples;
        foreach (var geometry in _geometry)
            _geometrySamples.Add(new(schedule.World.WorldGeneration, schedule.World.Epoch.Value, pulse, observedAt, geometry));
        return _geometrySamples;
    }
    public IReadOnlyList<MechanicalLinkGeometry> MechanicalGeometry => _geometry;
    private ulong _lastSequence;
    /// <summary>Event records the cursor skipped (lapped or reused while copied) in this installation: cumulative and typed. A lapped
    /// cue is lost and never replayed; committed levels self-correct from the next read.</summary>
    public ulong Lapped { get; private set; }
    private readonly Track[] _tracks;
    private readonly IAnimationBatch _batch;
    private WorkshopResponse _latest;
    public WorkshopResponse Endpoint => _latest;
    private readonly List<DeclaredPresentationSample> _samples = new(16);
    private ulong _frame;
    private PhysicalTime _time;
    private readonly uint _substeps;
    private readonly ICompiledScene _construction;

    public WorkshopDeclaredPresentation(IAnimationServices animation, ICompiledScene construction, WorkshopResponse endpoint)
    {
        if (endpoint.Read.Epoch.Value == 0) throw new ArgumentException("Presentation needs an installed world.");
        _construction = construction;
        WorkshopMessages.ValidatePresentationOwners(endpoint.Read, construction);
        _latest = endpoint;
        _time = new(checked(endpoint.Read.Tick.Value * construction.Settings.PhysicalStepsPerCommit));
        _substeps = construction.Settings.PhysicalStepsPerCommit;
        _tracks = BuildTracks(construction, _time);
        _batch = animation.CreateBatch();
        _batch.EnsureCapacity(_tracks.Length);
        foreach (var track in _tracks)
            RegisterCurve(track, endpoint.Read);
        _batch.Advance(++_frame, default, _time);
        ApplyRead(endpoint.Read);
    }

    private static Track[] BuildTracks(ICompiledScene construction, PhysicalTime time)
    {
        var tracks = new List<Track>(construction.Presentation.Length);
        foreach (var binding in construction.Presentation)
        {
            var declaration = binding.Declaration;
            var driver = PresentationDriverRules.Route(declaration.Driver) ??
                throw new ArgumentException("Unsupported committed presentation driver.");
            var curve = PresentationDriverRules.Curve(declaration.Curve);
            var channel = Property(declaration.Property);
            var gasShape = binding.GasShape == default ? default : construction.Physics.GasShapes.ToArray().Single(shape => shape.Collider == binding.GasShape);
            tracks.Add(new Track { Owner = binding.Owner, Index = binding.Binding, Declaration = declaration,
                Target = binding.Target, Node = binding.Activation,
                Driver = driver, Curve = curve, Channel = channel, CreateValue = AnimationPropertyRules.ScalarFactory(channel),
                Mapping = PresentationDriverRules.Mapping(declaration.Mapping),
                EventSource = Address(binding),
                Discrete = driver.IsDiscrete ? DiscreteQueries[declaration.Driver] : null,
                Capacity = binding.SourceCapacity, Actuator = binding.Actuator, Guide = binding.Guide, Source = binding.Source,
                CoordinateOwner = binding.Actuator is { } actuator ? ActuatorOwner(construction.Physics, actuator) : default,
                SupplyNode = binding.SupplyNode, Network = construction.Activation, Transmission = binding.Transmission, Retention = binding.Retention, FiniteWork = binding.FiniteWork, Store = binding.Store,
                GasStore = gasShape.Store, DryRadius = gasShape.DryRadius, Integrity = binding.Integrity,
                Airflow = binding.Airflow, RatePhase = curve.Playback == PresentationDriverRules.CurvePlayback.IntegratedRate ? new(time) : null,
                StoreOwner = binding.Store == default ? default : construction.Physics.EnergyStores.ToArray().Single(value => value.Id == binding.Store).Owner,
                StoreCapacity = binding.Store == default ? 0f : construction.Physics.EnergyStores.ToArray().Single(value => value.Id == binding.Store).Capacity.Value,
                Region = binding.FiniteWork == default ? default : construction.Physics.FiniteWorkActuators.ToArray().Single(value => value.Id == binding.FiniteWork).Region });
        }
        return tracks.ToArray();
    }

    /// <summary>The first committed sample of every binding that has one (ENGINE-ONE-WAY-INSTALL D8): the value the Animation worker's
    /// own mapping gives the installed endpoint, so a consumer draws committed state from its first frame instead of the zero input.</summary>
    public static IReadOnlyList<DeclaredPresentationSample> CommittedSamples(ICompiledScene construction, WorkshopRead read)
    {
        WorkshopMessages.ValidatePresentationOwners(read, construction);
        var samples = new List<DeclaredPresentationSample>(construction.Presentation.Length);
        foreach (var track in BuildTracks(construction, new(checked(read.Tick.Value * construction.Settings.PhysicalStepsPerCommit))))
            if (PresentationDriverRules.HasCommittedSample(track.Declaration.Driver, track.Declaration.Curve))
                samples.Add(new(track.Target, track.Owner, track.Index, CommittedValue(track, CommittedInput(track, read))));
        return samples;
    }

    /// <summary>A committed-state binding's mapped input from one committed read: the one mapping behind every staged read and every
    /// first committed sample.</summary>
    private static float CommittedInput(Track track, WorkshopRead read)
    {
        var input = track.Discrete is { } discrete
            ? discrete(track, read)
            : track.Mapping.MapCommitted(Query(track, read));
        return float.IsFinite(input) ? input : throw new ArgumentException("Nonfinite presentation query.");
    }

    /// <summary>A timed endpoint clip draws the end its committed input selects; every other committed-state binding draws its mapped
    /// input. This is the value each track settles at for one committed read.</summary>
    private static AnimationValue CommittedValue(Track track, float input) =>
        IsEndpointClip(track) ? ProjectSample(track, CommittedEnd(input) == AnimationEndpoint.To ? 1 : 0) : ProjectSample(track, input);

    private static bool IsEndpointClip(Track track) => !track.Driver.IsEvent &&
        track.Curve.Playback == PresentationDriverRules.CurvePlayback.Timed && track.Declaration.Duration > 0;

    /// <summary>The endpoint a committed level drives an endpoint clip toward.</summary>
    private static AnimationEndpoint CommittedEnd(float input) => input >= 1 ? AnimationEndpoint.To : AnimationEndpoint.From;

    private void RegisterCurve(Track track, WorkshopRead endpoint)
    {
        var d = track.Declaration;
        if (track.Curve.Playback == PresentationDriverRules.CurvePlayback.Follow)
        {
            // A follow starts at its first committed sample, never easing in from the zero input (D8).
            track.FollowTarget = CommittedValue(track, CommittedInput(track, endpoint));
            track.Handle = _batch.RegisterFollow(new(track.Target, track.Channel),
                new(Sample(track, d.From), Sample(track, d.To), track.FollowTarget, new(d.Response), AnimationClock.Simulation));
        }
        else if (track.Curve.Impulse is { } impulse)
            track.Handle = _batch.RegisterImpulses(new(track.Target, AnimationProperty.ColourBlend),
                new(new(d.Duration), impulse, PresentationDriverRules.ImpulseOverlap(d.Overlap), d.ImpulseVisibility!.Value,
                    AnimationClock.Simulation, d.ImpulseTiming!.Value, d.ImpulsePeak!.Value),
                new(new AnimationColourBlend(0)), new(new AnimationColourBlend(1)));
        else if (d.Duration > 0)
        {
            track.Handle = _batch.Register(new(track.Target, AnimationProperty.ColourBlend),
                new(new(new AnimationColourBlend(0)), new(new AnimationColourBlend(1)), new(d.Duration),
                    track.Curve.Clip ?? throw new ArgumentException("Unsupported compiled endpoint curve."),
                    AnimationRepeat.Once, AnimationClock.Simulation));
            if (!IsEndpointClip(track)) return;
            // An endpoint clip is seated at the end its first committed sample selects, never animating in from its first end (D8);
            // the matching input means the endpoint's own read queues no drive.
            track.Input = CommittedInput(track, endpoint);
            _batch.SeatAt(track.Handle, CommittedEnd(track.Input), _time);
        }
    }

    public static IReadOnlyList<(AnimationTargetId Target, GpuBodyId Owner, int Binding)> Targets(ICompiledScene construction)
    {
        var result = new List<(AnimationTargetId, GpuBodyId, int)>(16);
        foreach (var binding in construction.Presentation)
            result.Add((binding.Target, binding.Owner, binding.Binding));
        return result;
    }

    /// <summary>The world-clock timestamp of a record's physical instant: its ordinal and phase on the 480 Hz physical clock.
    /// It is the existing <see cref="AnimationImpulseTiming.EventTime"/> clock, so a cue starts at the event, never the tick boundary.</summary>
    public static PhysicalTime EventTime(SimulationEventRecord record) => new(record.Ordinal, record.Phase);

    private void ValidateFiniteWorkEvent(SimulationEventRecord record)
    {
        foreach (var actuator in _construction.Physics.FiniteWorkActuators)
        {
            if (actuator.Id.Value != record.Source.Value) continue;
            var storeFound = false;
            for (var index = 0; index < _latest.Read.EnergyStores.Count; index++)
                storeFound |= _latest.Read.EnergyStores[index].Id == actuator.Store;
            if (!storeFound) throw new ArgumentException("Finite-work event store is absent from this installation.");
            foreach (var track in _tracks)
                if (track.FiniteWork == actuator.Id && track.Store != actuator.Store)
                    throw new ArgumentException("Finite-work event binding names a foreign store.");
            return;
        }
        throw new ArgumentException("Finite-work event source is absent from this installation.");
    }

    private readonly record struct CueRoute(Func<CompiledPresentationTrack, GpuEventSourceId> Source,
        Action<WorkshopDeclaredPresentation, SimulationEventRecord>? Validate = null);

    private static readonly FrozenDictionary<EventSourceIdentity, CueRoute> CueRoutes =
        new Dictionary<EventSourceIdentity, CueRoute>
        {
            [EventSourceIdentity.Owner] = new(static track => new(track.Owner.Value)),
            [EventSourceIdentity.Signal] = new(static track => new(track.Activation.Id.Value)),
            [EventSourceIdentity.FiniteWorkActuator] = new(static track => new(track.FiniteWork.Value),
                static (presentation, record) => presentation.ValidateFiniteWorkEvent(record)),
            [EventSourceIdentity.IntegrityObserver] = new(static track => new(track.Integrity.Value),
                static (presentation, record) => presentation.ValidateIntegrityEvent(record)),
        }.ToFrozenDictionary();

    /// <summary>The body that carries an actuator binding's coordinate: body A of the joint its drive consumer names, read through the
    /// consumer's coordinate kind and that kind's joint row. A consumer with no coordinate (a timed transmission) is refused.</summary>
    private static GpuBodyId ActuatorOwner(IPhysicsSceneDeclaration physics, SupplyConsumer actuator) =>
        SupplyConsumerRoutes.TryGet(actuator.Kind, out var drive) && drive.Coordinate is { } kind &&
            CoordinateKinds.TryGet(kind, out var coordinate) && PhysicsGpuAbi.CoordinateSlots.TryGetValue(kind, out var joint)
            ? joint.Bodies(physics, coordinate.Of(drive.Target(actuator))).A
            : throw new ArgumentException("An actuator binding names a consumer with no coordinate.");

    private static GpuEventSourceId Address(CompiledPresentationTrack track) =>
        SimulationEvents.TryGet(track.Declaration.Event, out var route) && CueRoutes.TryGetValue(route.Source, out var cue)
            ? cue.Source(track) : default;

    private void ValidateIntegrityEvent(SimulationEventRecord record)
    {
        foreach (var observation in _construction.Physics.IntegrityObservers)
            if (observation.Id.Value == record.Source.Value) return;
        throw new ArgumentException("Integrity event source is absent from this installation.");
    }

    private static bool Matches(Track track, SimulationEventRecord record) => track.Driver.IsEvent &&
        track.Declaration.Event == record.Kind && track.EventSource == record.Source &&
        (track.Declaration.EventMagnitude != PresentationEventMagnitude.Positive || record.Magnitude > 0f);

    /// <summary>Delivers cues to Animation in strictly increasing sequence for the installed world.</summary>
    public void AcceptEvents(EventRingDelivery delivery, WorkshopWorldProjection world)
    {
        if (delivery.Epoch != _latest.Read.Epoch.Value || world.WorldGeneration != _latest.Read.Epoch)
            throw new ArgumentException("Foreign event ring epoch.");
        var lapped = checked(Lapped + delivery.Skipped);
        var last = _lastSequence;
        var counts = delivery.Records.Length == 0 ? Array.Empty<int>() : new int[_tracks.Length];
        foreach (var record in delivery.Records)
        {
            record.Validate();
            if (CueRoutes.TryGetValue(SimulationEvents.Route(record.Kind).Source, out var route))
                route.Validate?.Invoke(this, record);
            if (record.Sequence <= last) throw new ArgumentException("An event record was delivered twice.");
            last = record.Sequence;
            _ = EventTime(record);
            for (var i = 0; i < _tracks.Length; i++)
            {
                var track = _tracks[i];
                if (!Matches(track, record)) continue;
                counts[i] = checked(counts[i] + 1);
                if (track.Curve.Impulse.HasValue)
                    _batch.ValidateImpulseAdmission(track.Handle!, new(record.Sequence), new(1));
            }
        }
        // Prepare only the actual matching occurrences. No cue, sequence or level changes before all reservations succeed.
        for (var i = 0; i < counts.Length; i++)
        {
            if (counts[i] == 0) continue;
            var track = _tracks[i];
            if (track.Curve.Impulse.HasValue)
                _batch.ReserveImpulses(track.Handle!, counts[i]);
            else
                ReserveCues(track.Cues, counts[i]);
        }
        foreach (var record in delivery.Records)
        {
            var at = EventTime(record);
            foreach (var track in _tracks)
            {
                if (!Matches(track, record)) continue;
                if (track.Curve.Impulse.HasValue)
                    _batch.EnqueueImpulse(track.Handle!, new(record.Sequence), new(1), at);
                else if (!track.Held)
                {
                    track.Cues.Add(at);
                    track.Held = track.Declaration.Overlap == PresentationOverlap.HoldFirst;
                }
            }
        }
        _lastSequence = last; Lapped = lapped;
    }

    public void Accept(WorkshopResponse response)
    {
        if (response.Session != _latest.Session || response.MasterGeneration != _latest.MasterGeneration ||
            response.Cadence != _latest.Cadence || response.Projection != _latest.Projection ||
            response.Read.Epoch != _latest.Read.Epoch || response.Read.Revision.Value < _latest.Read.Revision.Value ||
            response.Read.Tick.Value < _latest.Read.Tick.Value || response.Read.PhysicalRevision.Value < _latest.Read.PhysicalRevision.Value ||
            response.Publication.Value <= _latest.Publication.Value)
            throw new ArgumentException("Stale or foreign committed presentation read.");
        WorkshopMessages.ValidatePresentationOwners(response.Read, _construction);
        ApplyRead(response.Read);
        _latest = response;
    }

    public bool CanRetain(ICompiledScene construction, WorkshopResponse endpoint) =>
        endpoint.Read.Epoch == _latest.Read.Epoch &&
        construction.Identity == _construction.Identity;

    public void ValidateRebind(ICompiledScene construction, WorkshopResponse endpoint) => _ = StageRebind(construction, endpoint);

    private StagedTrack[] StageRebind(ICompiledScene construction, WorkshopResponse endpoint)
    {
        if (!CanRetain(construction, endpoint) || endpoint.Session != _latest.Session ||
            endpoint.MasterGeneration != _latest.MasterGeneration || endpoint.Projection.Value <= _latest.Projection.Value ||
            endpoint.Cadence.Value < _latest.Cadence.Value || endpoint.Read.Tick.Value < _latest.Read.Tick.Value ||
            endpoint.Read.PhysicalRevision.Value < _latest.Read.PhysicalRevision.Value ||
            endpoint.Read.Revision.Value < _latest.Read.Revision.Value || endpoint.Publication.Value != 0)
            throw new ArgumentException("Foreign or reversed presentation rebind.");
        WorkshopMessages.ValidatePresentationOwners(endpoint.Read, construction);
        return StageRead(endpoint.Read);
    }

    public void Rebind(ICompiledScene construction, WorkshopResponse endpoint)
    {
        // Prepare only validates; a matching worker Commit is the sole caller that changes active state.
        CommitRead(StageRebind(construction, endpoint), endpoint.Read);
        _latest = endpoint;
    }

    private void ApplyRead(WorkshopRead read) => CommitRead(StageRead(read), read);

    private StagedTrack[] StageRead(WorkshopRead read)
    {
        // Validate and reserve on the live queues before any cue or query value is committed.
        var readTime = new PhysicalTime(checked(read.Tick.Value * _substeps));
        var cueTime = PhysicalTime.Max(_time, readTime);
        var staged = new StagedTrack[_tracks.Length];
        for (var i = 0; i < _tracks.Length; i++)
        {
            var track = _tracks[i];
            if (track.Driver.IsEvent) continue;
            var d = track.Declaration;
            var input = CommittedInput(track, read);
            CommittedRatePhase.Segment? pendingRate = null;
            AnimationValue projected = default;
            if (track.RatePhase is { } phase)
                pendingRate = phase.Prepare(readTime, track.Mapping.Output(input, d.From, d.To));
            else if (track.Handle is null)
                projected = ProjectSample(track, input);
            else if (track.Curve.Playback == PresentationDriverRules.CurvePlayback.Follow)
            {
                projected = ProjectSample(track, input);
                _batch.ValidateFollowValue(track.Handle, projected, cueTime);
                ReserveCues(track.FollowCues, 1);
            }
            else if (input != track.Input)
                ReserveCues(track.EndpointCues, 1);
            staged[i] = new(input, pendingRate, projected);
        }
        return staged;
    }

    /// <summary>Bounded cue storage: reserves room for <paramref name="added"/> more cues on the live track before any cue is
    /// admitted, or refuses the whole delivery or read with <see cref="AnimationStorageException"/>.</summary>
    private static void ReserveCues<T>(List<T> cues, int added)
    {
        var required = (long)cues.Count + added;
        if (required > Array.MaxLength) throw new AnimationStorageException();
        try
        {
            if (required > cues.Capacity)
                cues.EnsureCapacity((int)Math.Min(Array.MaxLength, Math.Max(required, 2L * cues.Capacity)));
        }
        catch (OutOfMemoryException) { throw new AnimationStorageException(); }
    }

    private void CommitRead(StagedTrack[] staged, WorkshopRead read)
    {
        var readTime = new PhysicalTime(checked(read.Tick.Value * _substeps));
        // One admission time for every committed level control (endpoint drive or follow target): the committed read time, never
        // before the presentation clock. Reads never reverse and the clock never reverses, so queued cue times never decrease.
        var cueTime = PhysicalTime.Max(_time, readTime);
        for (var i = 0; i < _tracks.Length; i++)
        {
            var track = _tracks[i];
            if (track.Driver.IsEvent) continue;
            var next = staged[i];
            var input = next.Input;
            if (next.PendingRate is { } interval)
                track.RatePhase!.Commit(interval);
            else if (track.Handle is null)
                track.ImmediateSample = next.Projected;
            else if (track.Curve.Playback == PresentationDriverRules.CurvePlayback.Follow)
            {
                // Only a changed target is a new control; an unchanged read leaves the queue as it is.
                var last = track.FollowCues.Count > 0 ? track.FollowCues[^1].Target : track.FollowTarget;
                if (next.Projected != last) track.FollowCues.Add((cueTime, next.Projected));
                track.FollowTarget = next.Projected;
            }
            else if (input != track.Input)
                track.EndpointCues.Add((cueTime, CommittedEnd(input)));
            track.Input = input;
        }
    }

    private static readonly FrozenDictionary<PresentationDriver, Func<Track, WorkshopRead, float>> CommittedQueries =
        new Dictionary<PresentationDriver, Func<Track, WorkshopRead, float>>
        {
            { PresentationDriver.CommittedStoredFraction, StoredFraction },
            { PresentationDriver.CommittedActivation, QueryActivation },
            { PresentationDriver.CommittedCount, QueryMemory },
            { PresentationDriver.CommittedOscillatorPhase, QueryMemory },
            { PresentationDriver.CommittedTimerProgress, QueryTimer },
            { PresentationDriver.CommittedTimerRemaining, QueryTimer },
            { PresentationDriver.CommittedTimerActive, QueryTimer },
            { PresentationDriver.CommittedElectricalSocket, QueryElectricalSocket },
            { PresentationDriver.CommittedContactClosed, static (track, read) => track.Network.ContactClosed(read.Activations, read.Timers, track.SupplyNode) ? 1 : 0 },
            { PresentationDriver.CommittedSupply, QuerySource },
            { PresentationDriver.CommittedCharge, QuerySource },
            { PresentationDriver.CommittedRevoluteAngle, QueryRevoluteAngle },
            { PresentationDriver.CommittedActuatorDrive, QueryActuator },
            { PresentationDriver.CommittedWheelAngle, QueryWheelAngle },
            { PresentationDriver.CommittedFlowSpeed, QueryAirflow },
            { PresentationDriver.CommittedGasRadius, QueryGasRadius },
            { PresentationDriver.CommittedSurfaceDeflection, QuerySurfaceDeflection },
            { PresentationDriver.CommittedRetentionReleased, QueryRetention },
            { PresentationDriver.CommittedTransmissionClosure, static (track, read) => QueryTransmission(track, read).Closure }
        }.ToFrozenDictionary();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Query(Track track, in WorkshopRead read)
    {
        if (!CommittedQueries.TryGetValue(track.Declaration.Driver, out var query))
            throw new ArgumentException("Unsupported committed presentation driver.");
        return query(track, read);
    }

    private static float QueryGasRadius(Track track, WorkshopRead read)
    {
        if (!read.GasStores.TryGet(track.GasStore, out var gas))
            throw new ArgumentException("Declared gas observation is absent from committed read.");
        return IsobaricGas.OuterRadius(track.DryRadius, gas.State.Volume);
    }

    private static float QueryAirflow(Track track, WorkshopRead read)
    {
        if (!read.Airflow.TryGet(track.Airflow, out var flow) || flow.Owner != track.Owner)
            throw new ArgumentException("Declared airflow observation is absent from committed read.");
        return flow.FlowSpeed;
    }

    private static float QueryRetention(Track track, WorkshopRead read)
    {
        foreach (var retained in read.Presentation.Retentions)
            if (retained.Id == track.Retention && retained.Owner == track.Owner)
                return retained.Mode == CuriousContraptions.Abstractions.Mechanical.RetentionMode.Releasing ? 1f : 0f;
        throw new ArgumentException("Missing retained-coordinate observation.");
    }

    private static float QueryActivation(Track track, WorkshopRead read)
    {
        for (var i = 0; i < read.Activations.Count; i++)
            if (read.Activations[i].Node == track.Node.Id)
                return read.Activations[i].Phase == ActivationPhase.Latched ? 1 : 0;
        throw new ArgumentException("Declared presentation query is absent from the committed read.");
    }

    private static float QueryMemory(Track track, WorkshopRead read)
    {
        var d = track.Declaration;
        for (var i = 0; i < read.Memory.Count; i++)
        {
            var memory = read.Memory[i];
            if (memory.Node != track.Node.Id) continue;
            if (d.Driver == PresentationDriver.CommittedCount) return memory.Count >= d.Threshold ? 1 : 0;
            if (memory.Phase == OscillatorPhase.Stopped) return 0f;
            if (track.Node.IntervalTicks == 0) throw new ArgumentException("Oscillator binding lacks its interval.");
            var remaining = memory.DueTick > read.Tick.Value ? memory.DueTick - read.Tick.Value : 0;
            var phase = 1f - (float)remaining / track.Node.IntervalTicks;
            return phase;
        }
        throw new ArgumentException("Declared presentation query is absent from the committed read.");
    }

    private static float QueryTimer(Track track, WorkshopRead read)
    {
        var d = track.Declaration;
        for (var i = 0; i < read.Timers.Count; i++)
        {
            var timer = read.Timers[i];
            if (timer.Node != track.Node.Id) continue;
            if (d.Driver == PresentationDriver.CommittedTimerActive)
                return timer.Phase == ActivationTimerPhase.Counting ? 1 : 0;
            if (d.Driver == PresentationDriver.CommittedTimerRemaining)
                return timer.Phase == ActivationTimerPhase.Counting ? 1 - Elapsed(timer, read.Tick) : 0;
            return timer.Phase switch
            {
                ActivationTimerPhase.Ready => 0,
                ActivationTimerPhase.Finished => 1,
                ActivationTimerPhase.Counting => Elapsed(timer, read.Tick),
                _ => throw new ArgumentException("Unknown timer phase.")
            };
        }
        throw new ArgumentException("Declared presentation query is absent from the committed read.");
    }

    /// <summary>The part of a counting timer's duration that has passed; a zero duration has passed when it starts.</summary>
    private static float Elapsed(ActivationTimerState timer, SimulationTick tick) => timer.DueTick == timer.StartedTick ? 1 :
        Math.Clamp((float)(tick.Value - timer.StartedTick) / (timer.DueTick - timer.StartedTick), 0, 1);

    private static float QueryElectricalSocket(Track track, WorkshopRead read)
    {
        var d = track.Declaration;
        foreach (var logic in read.Presentation.Logic)
            if (logic.Node == track.SupplyNode) return logic.At(d.Socket!.Value) ? 1 : 0;
        throw new ArgumentException("Declared presentation query is absent from the committed read.");
    }

    private static float QuerySource(Track track, WorkshopRead read)
    {
        var d = track.Declaration;
        for (var i = 0; i < read.Electrical.Count; i++)
        {
            var source = read.Electrical[i];
            if (source.Id != track.Source) continue;
            if (d.Driver == PresentationDriver.CommittedSupply) return source.Available ? 1 : 0;
            // An inert store (capacity 0, or one whose minimum payable work rounds to 0) never charges: its charge binding reads 0.
            if (StorePayable.Inert(track.Capacity)) return 0;
            return source.Remaining.Value >= track.Capacity * d.Threshold ? 1 : 0;
        }
        throw new ArgumentException("Declared presentation query is absent from the committed read.");
    }

    private static ActuatorObservationState QueryActuatorState(Track track, WorkshopRead read)
    {
        foreach (var actuator in read.Presentation.Actuators)
            if (actuator.Owner == track.CoordinateOwner && actuator.Drive == track.Actuator)
                return actuator.IsBlocked() ? ActuatorObservationState.Blocked :
                    actuator.SupplyClosed ? ActuatorObservationState.Powered : ActuatorObservationState.Unpowered;
        throw new ArgumentException("Declared actuator state is absent from the committed read.");
    }

    private static float QueryRevoluteAngle(Track track, WorkshopRead read)
    {
        foreach (var coordinate in read.Presentation.Actuators)
            if (coordinate.Owner == track.CoordinateOwner && coordinate.Drive == track.Actuator)
                return coordinate.Coordinate;
        throw new ArgumentException("Declared revolute coordinate is absent from the committed read.");
    }

    private static float QueryActuator(Track track, WorkshopRead read)
    {
        foreach (var actuator in read.Presentation.Actuators)
            if (actuator.Owner == track.CoordinateOwner && actuator.Drive == track.Actuator)
                return actuator.SupplyClosed ? 1 : 0;
        throw new ArgumentException("Declared actuator drive is absent from the committed read.");
    }

    private static ContactLoadPhase QueryContactLoadPhase(Track track, WorkshopRead read)
    {
        foreach (var load in read.Presentation.Loads)
            if (track.Node.Threshold is { } threshold && threshold.Observation == ScalarObservation.ContactLoad(load.Sensor))
                return load.Phase;
        throw new ArgumentException("Declared presentation query is absent from the committed read.");
    }

    private static ActivationTimerPhase QueryTimerPhase(Track track, WorkshopRead read)
    {
        for (var i = 0; i < read.Timers.Count; i++)
        {
            var timer = read.Timers[i];
            if (timer.Node == track.Node.Id)
                return timer.Phase;
        }
        throw new ArgumentException("Declared presentation query is absent from the committed read.");
    }

    private static float StoredFraction(Track track, WorkshopRead read)
    {
        // An inert store (its minimum payable work rounds to 0, capacity 0 included) never charges, so its fraction reads 0.
        var energy = QueryStore(track, read).Energy.Value;
        return StorePayable.Inert(track.StoreCapacity) ? 0f : energy / track.StoreCapacity;
    }

    private static EnergyStoreRead QueryStore(Track track, WorkshopRead read)
    {
        for (var index = 0; index < read.EnergyStores.Count; index++)
            if (read.EnergyStores[index].Id == track.Store && read.EnergyStores[index].Owner == track.StoreOwner)
                return read.EnergyStores[index];
        throw new ArgumentException("Missing exact stored-energy observation.");
    }

    private static FiniteWorkObservationState QueryFiniteWorkState(Track track, WorkshopRead read)
    {
        ChamberRegionRead? region = null;
        FiniteWorkActuatorRead? actuator = null;
        for (var index = 0; index < read.ChamberRegions.Count; index++)
            if (read.ChamberRegions[index].Id == track.Region) region = read.ChamberRegions[index];
        for (var index = 0; index < read.FiniteWorkActuators.Count; index++)
            if (read.FiniteWorkActuators[index].Id == track.FiniteWork) actuator = read.FiniteWorkActuators[index];
        if (region is not { } chamber || actuator is not { } work || work.Store != track.Store || work.Region != track.Region)
            throw new ArgumentException("Missing exact finite-work observation.");
        var store = QueryStore(track, read);
        return chamber.Phase switch
        {
            ChamberPhase.Empty => FiniteWorkObservationState.Empty,
            ChamberPhase.Departing => FiniteWorkObservationState.Departing,
            ChamberPhase.Loading => FiniteWorkObservationState.Loading,
            ChamberPhase.Ambiguous or ChamberPhase.GeometryUnresolved => FiniteWorkObservationState.Unavailable,
            ChamberPhase.Seated when work.Clearance is FiniteWorkClearance.Obstructed or FiniteWorkClearance.GeometryUnresolved => FiniteWorkObservationState.Unavailable,
            // The cue reads the release request's own full-charge test on the balance a request would read.
            ChamberPhase.Seated when work.Clearance == FiniteWorkClearance.Clear =>
                StorePayable.FullyCharged(store.Balance.Available, track.StoreCapacity)
                    ? FiniteWorkObservationState.SeatedCharged : FiniteWorkObservationState.SeatedUncharged,
            _ => throw new ArgumentException("Undefined chamber observation.")
        };
    }

    private static readonly FrozenDictionary<PresentationDriver, Func<Track, WorkshopRead, float>> DiscreteQueries =
        new Dictionary<PresentationDriver, Func<Track, WorkshopRead, float>>
        {
            [PresentationDriver.CommittedFiniteWorkState] = static (track, read) => track.Declaration.FiniteWorkValues!.Value.Map(QueryFiniteWorkState(track, read)),
            [PresentationDriver.CommittedActuatorState] = static (track, read) => track.Declaration.StateValues!.Value.Map(QueryActuatorState(track, read)),
            [PresentationDriver.CommittedPrismaticPhase] = static (track, read) => track.Declaration.PrismaticValues!.Value.Map(QueryPrismaticPhase(track, read)),
            [PresentationDriver.CommittedContactLoadPhase] = static (track, read) => track.Declaration.StateValues!.Value.Map(QueryContactLoadPhase(track, read)),
            [PresentationDriver.CommittedTimerPhase] = static (track, read) => track.Declaration.StateValues!.Value.Map(QueryTimerPhase(track, read)),
            [PresentationDriver.CommittedTransmissionPhase] = static (track, read) => track.Declaration.FourStateValues!.Value.Map(QueryTransmission(track, read).Phase)
        }.ToFrozenDictionary();

    private static CuriousContraptions.Abstractions.Mechanical.PrismaticDrivePhase QueryPrismaticPhase(Track track, WorkshopRead read)
    {
        foreach (var actuator in read.Presentation.Actuators)
            if (actuator.Owner == track.CoordinateOwner && actuator.Drive == track.Actuator && actuator.Motor is { } motor)
                return motor.Phase;
        throw new ArgumentException("Declared prismatic motor is absent from the committed read.");
    }

    private static float QueryWheelAngle(Track track, WorkshopRead read)
    {
        foreach (var guide in read.Presentation.Guides)
            if (guide.Guide == track.Guide)
                return guide.Angle;
        throw new ArgumentException("Declared presentation query is absent from the committed read.");
    }

    private static float QuerySurfaceDeflection(Track track, WorkshopRead read)
    {
        foreach (var surface in read.Presentation.Surfaces)
            if (surface.Frame == track.Owner)
                return surface.Deflection;
        throw new ArgumentException("Declared presentation query is absent from the committed read.");
    }

    private static MechanicalTransmissionRead QueryTransmission(Track track, WorkshopRead read)
    {
        foreach (var transmission in read.Presentation.Transmissions)
            if (transmission.Transmission == track.Transmission && transmission.Owner == track.Owner)
                return transmission;
        throw new ArgumentException("Declared presentation query is absent from the committed read.");
    }

    /// <summary>Worker schedule evaluation cannot outrun its admitted committed read. A stopped projection holds its anchor;
    /// running interpolation is bounded by that same committed world, so Pause/Step/Completed never rewind retained channels.</summary>
    public IReadOnlyList<DeclaredPresentationSample> Advance(WorkshopSchedule schedule, PhysicalTime master)
    {
        if (schedule.World.WorldGeneration != _latest.Read.Epoch || schedule.World.Epoch != _latest.Projection ||
            schedule.Settings != _construction.Settings)
            throw new ArgumentException("Foreign declared presentation schedule.");
        var anchor = new PhysicalTime(checked(schedule.World.AnchorTick.Value * _substeps));
        var committed = new PhysicalTime(checked(_latest.Read.Tick.Value * _substeps));
        if (anchor > committed) throw new ArgumentException("Projection exceeds admitted committed time.");
        var shown = schedule.World.ShownTime(schedule.Settings, _latest.Read.Tick, _latest.Lost, master);
        // A run that has just lost time is due a little less than it has already shown: that stays.
        return Advance(shown < _time ? _time : shown);
    }

    public IReadOnlyList<DeclaredPresentationSample> Advance(PhysicalTime worldTime)
    {
        if (worldTime < _time)
            throw new ArgumentException("Presentation clock reversed.");
        _time = worldTime;
        // A Replace cue the clock has reached restarts its clip at the cue's own time (already past when observed late, so the clip is
        // at the exact phase, or at To once expired); of several reached cues only the newest matters, since each restarts from From.
        foreach (var track in _tracks)
            DrainCues(track);
        _batch.Advance(++_frame, default, _time);
        _samples.Clear();
        _geometry.Clear();
        foreach (var link in _construction.MechanicalLinks)
            _geometry.Add(MechanicalLinkPresentation.Evaluate(link, _latest.Read, _construction.Physics));
        foreach (var track in _tracks)
            if (track.Visible)
                _samples.Add(new(track.Target, track.Owner, track.Index, ReadSample(track)));
        return _samples;
    }

    private AnimationValue ReadSample(Track track)
    {
        if (track.RatePhase is { } phase) return Sample(track, phase.Sample(_time));
        if (track.Handle is not { } handle) return track.ImmediateSample;
        var sample = _batch.Read(handle).Value;
        if (track.Curve.Playback == PresentationDriverRules.CurvePlayback.Follow) return sample;
        if (!track.Driver.IsEvent) return ProjectSample(track, sample.Number);

        // Shared impulse output is cosmetic and cannot feed back into physical state.
        var d = track.Declaration;
        return AnimationValue.Blend(Sample(track, d.From), Sample(track, d.To), sample.ColourBlend);
    }

    private static AnimationValue ProjectSample(Track track, float input) =>
        Sample(track, track.Mapping.Output(input, track.Declaration.From, track.Declaration.To));

    private void DrainCues(Track track)
    {
        var reached = -1;
        while (reached + 1 < track.Cues.Count && track.Cues[reached + 1] <= _time) reached++;
        if (reached >= 0)
        {
            _batch.StartAtOccurrence(track.Handle!, track.Cues[reached]);
            track.Cues.RemoveRange(0, reached + 1);
        }
        var reachedEndpoints = 0;
        while (reachedEndpoints < track.EndpointCues.Count && track.EndpointCues[reachedEndpoints].At <= _time)
        {
            var cue = track.EndpointCues[reachedEndpoints++];
            _batch.DriveTo(track.Handle!, cue.Endpoint, cue.At);
        }
        if (reachedEndpoints > 0) track.EndpointCues.RemoveRange(0, reachedEndpoints);
        var reachedFollows = 0;
        while (reachedFollows < track.FollowCues.Count && track.FollowCues[reachedFollows].At <= _time)
        {
            var cue = track.FollowCues[reachedFollows++];
            _batch.FollowValue(track.Handle!, cue.Target, cue.At);
        }
        if (reachedFollows > 0) track.FollowCues.RemoveRange(0, reachedFollows);
    }

    public void SetVisible(AnimationTargetId target, AnimationProperty channel, bool visible)
    {
        foreach (var track in _tracks)
            if (track.Target == target)
            {
                if (track.Channel != channel)
                    throw new ArgumentException("Visibility channel does not match its declared target.");
                foreach (var owned in _tracks)
                    if (owned.Owner == track.Owner)
                    {
                        if (owned.Handle is { } handle) _batch.SetVisible(handle, visible);
                        owned.Visible = visible;
                    }
                return;
            }
        throw new ArgumentException("Visibility requires a declared target.");
    }

    private static AnimationValue Sample(Track track, float value) => track.CreateValue(value);

    public static AnimationProperty Property(PresentationProperty property) => PresentationPropertyRules.Channel(property);
    public static AnimationValue Value(PresentationProperty property, float value) => WorkshopAnimationWire.Value(Property(property), value);
}
