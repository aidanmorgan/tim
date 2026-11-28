using System;
using System.Collections.Generic;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Gpu;



/// <summary>Animation-owned evaluation of every declared binding: committed-state queries from each committed read, and one-shot
/// cues from the event ring (Story 9A.23/9A.25b). Main-thread code only applies the resulting property samples.</summary>
public sealed class WorkshopDeclaredPresentation : IWorkshopDeclaredPresentation
{
    public const ulong TargetBase = 5UL << 32;
    private sealed class Track
    {
        /// <summary>A Replace event clip's cue times not yet reached by the presentation clock, oldest first.</summary>
        public List<PhysicalTime> Cues = new(8);
        /// <summary>A timed Once endpoint transition queued until the presentation clock reaches its committed cue time.</summary>
        public List<(PhysicalTime At, AnimationEndpoint Endpoint)> EndpointCues = new(4);
        /// <summary>A follow target queued until the presentation clock reaches its committed cue time.</summary>
        public List<(PhysicalTime At, AnimationValue Target)> FollowCues = new(4);
        public required GpuBodyId Owner;
        public required int Index;
        public required CompiledPresentationBinding Declaration;
        public required AnimationTargetId Target;
        public ActivationNodeDeclaration Node;
        public SupplyConsumer? Actuator;
        public GpuBodyId CoordinateOwner;
        public float Capacity;
        public ElectricalSourceId Source;
        public SupplyNodeId SupplyNode;
        public IAnimationHandle? Handle;
        public float Input;
        public AnimationValue FollowTarget;
        public uint Count;
        public float Value;
        public RopeGuideId Guide;
        public MechanicalTransmissionId Transmission;
        public PrismaticRetentionId Retention;
        public FiniteWorkActuatorId FiniteWork;
        public EnergyStoreId Store;
        public GasStoreId GasStore;
        public AirflowSourceId Airflow;
        public CommittedRatePhase? RatePhase;
        public CommittedRatePhase.Segment? PendingRate;
        public float DryRadius;
        public IntegrityObservationId Integrity;
        public GpuBodyId StoreOwner;
        public float StoreCapacity;
        public ChamberRegionId Region;
        public bool Visible = true;
        /// <summary>A staged read's scalar copy. The cue queues stay shared with the live track: staging only reserves capacity on
        /// them (capacity is not observable state) and only the commit appends, so a refused read leaves every queue unchanged.</summary>
        public Track Copy() => (Track)MemberwiseClone();
    }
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
        var tracks = new List<Track>(construction.Presentation.Length);
        foreach (var binding in construction.Presentation)
        {
            var declaration = binding.Declaration;
            var gasShape = binding.GasShape == default ? default : construction.Physics.GasShapes.ToArray().Single(shape => shape.Collider == binding.GasShape);
            tracks.Add(new Track { Owner = binding.Owner, Index = binding.Binding, Declaration = declaration,
                Target = binding.Target, Node = binding.Activation, Value = PresentationDriverRules.InitialValue(declaration),
                Capacity = binding.SourceCapacity, Actuator = binding.Actuator, Guide = binding.Guide, Source = binding.Source,
                CoordinateOwner = binding.Actuator is { } actuator ? actuator.Kind == SupplyConsumerKind.RevoluteDrive
                    ? construction.Physics.Revolutes.ToArray().Single(joint => joint.Id == actuator.RevoluteJoint).BodyA
                    : construction.Physics.Prismatics.ToArray().Single(joint => joint.Id == actuator.PrismaticJoint).BodyA : default,
                SupplyNode = binding.SupplyNode, Transmission = binding.Transmission, Retention = binding.Retention, FiniteWork = binding.FiniteWork, Store = binding.Store,
                GasStore = gasShape.Store, DryRadius = gasShape.DryRadius, Integrity = binding.Integrity,
                Airflow = binding.Airflow, RatePhase = declaration.Curve == PresentationCurve.IntegratedRate ? new(_time) : null,
                StoreOwner = binding.Store == default ? default : construction.Physics.EnergyStores.ToArray().Single(value => value.Id == binding.Store).Owner,
                StoreCapacity = binding.Store == default ? 0f : construction.Physics.EnergyStores.ToArray().Single(value => value.Id == binding.Store).Capacity.Value,
                Region = binding.FiniteWork == default ? default : construction.Physics.FiniteWorkActuators.ToArray().Single(value => value.Id == binding.FiniteWork).Region });
        }
        _tracks = tracks.ToArray();
        _batch = animation.CreateBatch();
        _batch.EnsureCapacity(_tracks.Length);
        foreach (var track in _tracks)
        {
            var d = track.Declaration;
            var binding = new AnimationBinding(track.Target, Property(d.Property));
            if (d.Curve == PresentationCurve.ExponentialFollow)
            {
                track.Value = PresentationDriverRules.InitialValue(d);
                track.Handle = _batch.RegisterFollow(binding, new(Value(d.Property, d.From), Value(d.Property, d.To),
                    Value(d.Property, track.Value), new(d.Response), AnimationClock.Simulation));
            }
            else if (PresentationDriverRules.IsImpulseCurve(d.Curve))
                track.Handle = _batch.RegisterImpulses(new(track.Target, AnimationProperty.ColourBlend),
                    new(new(d.Duration), PresentationDriverRules.ImpulseCurve(d.Curve), PresentationDriverRules.ImpulseOverlap(d.Overlap),
                        d.ImpulseVisibility!.Value, AnimationClock.Simulation, d.ImpulseTiming!.Value, d.ImpulsePeak!.Value),
                    new(new AnimationColourBlend(0)), new(new AnimationColourBlend(1)));
            else if (d.Duration > 0)
                track.Handle = _batch.Register(new(track.Target, AnimationProperty.ColourBlend),
                    new(new(new AnimationColourBlend(0)), new(new AnimationColourBlend(1)), new(d.Duration),
                    d.Curve switch
                    {
                        PresentationCurve.Linear => AnimationCurve.Linear,
                        PresentationCurve.SmoothStep => AnimationCurve.SmoothStep,
                        PresentationCurve.CubicSmoothStep => AnimationCurve.CubicSmoothStep,
                        _ => throw new ArgumentException("Unsupported compiled endpoint curve.")
                    },
                    AnimationRepeat.Once, AnimationClock.Simulation));
        }
        _batch.Advance(++_frame, default, _time);
        // Installation begins with the current occurrence, not an unobserved historical backlog.
        foreach (var track in _tracks)
            if (track.Declaration.Driver == PresentationDriver.CommittedOscillatorPulse)
                for (var i = 0; i < endpoint.Read.Memory.Count; i++)
                {
                    var memory = endpoint.Read.Memory[i];
                    if (memory.Node == track.Node.Id && memory.Count > 0) track.Count = memory.Count - 1;
                }
        ApplyRead(endpoint.Read);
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

    /// <summary>Story 9A.23/9A.25b: one delivery of the Animation worker's event ring cursor, for the installed world. Each record starts
    /// exactly one cue on every event binding of its owner (record Source) that names its kind; any other record (a foreign owner, an
    /// undeclared kind, a level) cues nothing. Sequences only increase within an installation, so a record is never applied twice.</summary>
    private static bool Matches(Track track, SimulationEventRecord record) => track.Declaration.Driver == PresentationDriver.Event &&
            track.Declaration.Event == record.Kind && record.Source.Value == (record.Kind == SimulationEventKind.IntegrityBroken ? track.Integrity.Value :
                record.Kind == SimulationEventKind.FiniteWorkReleased ? track.FiniteWork.Value :
                SimulationEvents.SignalSource(record.Kind) ? track.Node.Id.Value : track.Owner.Value) &&
            (track.Declaration.EventMagnitude != PresentationEventMagnitude.Positive || record.Magnitude > 0f);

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
            if (record.Kind == SimulationEventKind.FiniteWorkReleased) ValidateFiniteWorkEvent(record);
            if (record.Kind == SimulationEventKind.IntegrityBroken &&
                !_construction.Physics.IntegrityObservers.ToArray().Any(observation => observation.Id.Value == record.Source.Value))
                throw new ArgumentException("Integrity event source is absent from this installation.");
            if (record.Sequence <= last) throw new ArgumentException("An event record was delivered twice.");
            last = record.Sequence;
            _ = EventTime(record);
            for (var i = 0; i < _tracks.Length; i++)
            {
                var track = _tracks[i];
                if (!Matches(track, record)) continue;
                counts[i] = checked(counts[i] + 1);
                if (PresentationDriverRules.IsImpulseCurve(track.Declaration.Curve))
                    _batch.ValidateImpulseAdmission(track.Handle!, new(record.Sequence), new(1));
            }
        }
        // Prepare only the actual matching occurrences. No cue, sequence or level changes before all reservations succeed.
        for (var i = 0; i < counts.Length; i++)
        {
            if (counts[i] == 0) continue;
            var track = _tracks[i];
            if (PresentationDriverRules.IsImpulseCurve(track.Declaration.Curve))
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
                if (PresentationDriverRules.IsImpulseCurve(track.Declaration.Curve))
                    _batch.EnqueueImpulse(track.Handle!, new(record.Sequence), new(1), at);
                else track.Cues.Add(at);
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

    public void ValidateRebind(ICompiledScene construction, WorkshopResponse endpoint)
    {
        if (!CanRetain(construction, endpoint) || endpoint.Session != _latest.Session ||
            endpoint.MasterGeneration != _latest.MasterGeneration || endpoint.Projection.Value <= _latest.Projection.Value ||
            endpoint.Cadence.Value < _latest.Cadence.Value || endpoint.Read.Tick.Value < _latest.Read.Tick.Value ||
            endpoint.Read.PhysicalRevision.Value < _latest.Read.PhysicalRevision.Value ||
            endpoint.Read.Revision.Value < _latest.Read.Revision.Value || endpoint.Publication.Value != 0)
            throw new ArgumentException("Foreign or reversed presentation rebind.");
        WorkshopMessages.ValidatePresentationOwners(endpoint.Read, construction);
        _ = StageRead(endpoint.Read);
    }

    public void Rebind(ICompiledScene construction, WorkshopResponse endpoint)
    {
        // Prepare only validates; a matching worker Commit is the sole caller that changes active state.
        ValidateRebind(construction, endpoint);
        CommitRead(StageRead(endpoint.Read), endpoint.Read);
        _latest = endpoint;
    }

    private void ApplyRead(WorkshopRead read) => CommitRead(StageRead(read), read);

    private Track[] StageRead(WorkshopRead read)
    {
        // The read's committed cue time, checked here so CommitRead's identical conversion cannot overflow after staging; follow
        // targets are validated at the very time they will be admitted.
        var cueTime = PhysicalTime.Max(_time, new PhysicalTime(checked(read.Tick.Value * _substeps)));
        var staged = new Track[_tracks.Length];
        for (var i = 0; i < _tracks.Length; i++)
        {
            staged[i] = _tracks[i].Copy();
            // A one-shot cue has no committed query: only its ring records drive it.
            if (staged[i].Declaration.Driver == PresentationDriver.Event) continue;
            var declaration = staged[i].Declaration;
            staged[i].Input = declaration.Mapping == PresentationValueMapping.StateValues
                ? MapDiscreteState(staged[i], read)
                : PresentationDriverRules.Map(Query(staged[i], read), declaration.Mapping);
            if (!float.IsFinite(staged[i].Input)) throw new ArgumentException("Nonfinite presentation query.");
            if (staged[i].RatePhase is { } ratePhase)
                staged[i].PendingRate = ratePhase.Prepare(new PhysicalTime(checked(read.Tick.Value * _substeps)),
                    PresentationDriverRules.Output(staged[i].Input, declaration.Mapping, declaration.From, declaration.To));
            if (staged[i].Declaration.Driver == PresentationDriver.CommittedOscillatorPulse)
            {
                var previous = _tracks[i];
                if (staged[i].Count < previous.Count) throw new ArgumentException("Committed pulse count reversed.");
                var count = staged[i].Count - previous.Count;
                if (count > Array.MaxLength) throw new AnimationStorageException();
                if (count > 0)
                {
                    _batch.ValidateImpulseAdmission(previous.Handle!, new(staged[i].Count), new(1));
                    _batch.ReserveImpulses(previous.Handle!, (int)count);
                }
            }
            if (staged[i].Declaration.Curve == PresentationCurve.ExponentialFollow)
            {
                var d = staged[i].Declaration;
                staged[i].FollowTarget = Value(d.Property, PresentationDriverRules.Output(staged[i].Input, d.Mapping, d.From, d.To));
                _batch.ValidateFollowValue(staged[i].Handle!, staged[i].FollowTarget, cueTime);
                ReserveCues(_tracks[i].FollowCues, 1);
            }
            else if (staged[i].Declaration.Driver != PresentationDriver.CommittedOscillatorPulse && staged[i].Handle is { } &&
                staged[i].Input != _tracks[i].Input)
                ReserveCues(_tracks[i].EndpointCues, 1);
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

    private void CommitRead(Track[] staged, WorkshopRead read)
    {
        var readTime = new PhysicalTime(checked(read.Tick.Value * _substeps));
        // One admission time for every committed level control (endpoint drive or follow target): the committed read time, never
        // before the presentation clock. Reads never reverse and the clock never reverses, so queued cue times never decrease.
        var cueTime = PhysicalTime.Max(_time, readTime);
        for (var i = 0; i < _tracks.Length; i++)
        {
            var track = _tracks[i]; var next = staged[i];
            var d = track.Declaration;
            var input = next.Input;
            if (next.PendingRate is { } interval) track.RatePhase!.Commit(interval);
            if (d.Curve == PresentationCurve.ExponentialFollow)
            {
                // Only a changed target is a new control; an unchanged read leaves the queue as it is.
                var last = track.FollowCues.Count > 0 ? track.FollowCues[^1].Target : track.FollowTarget;
                if (next.FollowTarget != last) track.FollowCues.Add((cueTime, next.FollowTarget));
                track.FollowTarget = next.FollowTarget;
            }
            else if (d.Driver == PresentationDriver.CommittedOscillatorPulse)
            {
                for (ulong occurrence = (ulong)track.Count + 1; occurrence <= next.Count; occurrence++)
                    _batch.EnqueueImpulse(track.Handle!, new(occurrence), new(1), readTime);
            }
            else if (track.Handle is { } && input != track.Input)
                track.EndpointCues.Add((cueTime, input >= 1 ? AnimationEndpoint.To : AnimationEndpoint.From));
            track.Node = next.Node; track.Input = input; track.Count = next.Count;
        }
    }

    private static float Query(Track track, WorkshopRead read)
    {
        switch (track.Declaration.Driver)
        {
            case PresentationDriver.CommittedStoredFraction:
                return StoredFraction(track, read);
            case PresentationDriver.CommittedActivation:
                return QueryActivation(track, read);
            case PresentationDriver.CommittedCount:
            case PresentationDriver.CommittedOscillatorPhase:
            case PresentationDriver.CommittedOscillatorPulse:
                return QueryMemory(track, read);
            case PresentationDriver.CommittedTimerProgress:
            case PresentationDriver.CommittedTimerRemaining:
            case PresentationDriver.CommittedTimerActive:
                return QueryTimer(track, read);
            case PresentationDriver.CommittedElectricalSocket:
                return QueryElectricalSocket(track, read);
            case PresentationDriver.CommittedSupply:
            case PresentationDriver.CommittedCharge:
                return QuerySource(track, read);
            case PresentationDriver.CommittedRevoluteAngle:
                return QueryRevoluteAngle(track, read);
            case PresentationDriver.CommittedActuatorDrive:
                return QueryActuator(track, read);
            case PresentationDriver.CommittedWheelAngle:
                return QueryWheelAngle(track, read);
            case PresentationDriver.CommittedFlowSpeed:
                return QueryAirflow(track, read);
            case PresentationDriver.CommittedGasRadius:
                if (!read.GasStores.TryGet(track.GasStore, out var gas))
                    throw new ArgumentException("Declared gas observation is absent from committed read.");
                return IsobaricGas.OuterRadius(track.DryRadius, gas.State.Volume);
            case PresentationDriver.CommittedSurfaceDeflection:
                return QuerySurfaceDeflection(track, read);
            case PresentationDriver.CommittedRetentionReleased:
                return QueryRetention(track, read);
            case PresentationDriver.CommittedTransmissionClosure:
                return QueryTransmission(track, read).Closure;
            default: throw new ArgumentException("Unsupported committed presentation driver.");
        }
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
            if (d.Driver == PresentationDriver.CommittedOscillatorPulse)
            {
                track.Count = memory.Count;
                return memory.Count > 0 ? 1 : 0;
            }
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
                return timer.Phase == ActivationTimerPhase.Counting
                    ? Math.Clamp((float)(timer.DueTick - read.Tick.Value) / (timer.DueTick - timer.StartedTick), 0, 1) : 0;
            return timer.Phase switch
            {
                ActivationTimerPhase.Ready => 0,
                ActivationTimerPhase.Finished => 1,
                ActivationTimerPhase.Counting => Math.Clamp((float)(read.Tick.Value - timer.StartedTick) / (timer.DueTick - timer.StartedTick), 0, 1),
                _ => throw new ArgumentException("Unknown timer phase.")
            };
        }
        throw new ArgumentException("Declared presentation query is absent from the committed read.");
    }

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
            if (track.Capacity <= 0) throw new ArgumentException("Charge binding lacks its declared capacity.");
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
            if (load.Sensor == track.Node.ContactLoad)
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
        var energy = QueryStore(track, read).Energy.Value;
        return track.StoreCapacity == 0f ? 0f : energy / track.StoreCapacity;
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
            ChamberPhase.Seated when work.Clearance == FiniteWorkClearance.Clear => store.Energy.Value < track.StoreCapacity
                ? FiniteWorkObservationState.SeatedUncharged : FiniteWorkObservationState.SeatedCharged,
            _ => throw new ArgumentException("Undefined chamber observation.")
        };
    }

    private static float MapDiscreteState(Track track, WorkshopRead read)
    {
        var d = track.Declaration;
        return d.Driver switch
        {
            PresentationDriver.CommittedFiniteWorkState => d.FiniteWorkValues!.Value.Map(QueryFiniteWorkState(track, read)),
            PresentationDriver.CommittedActuatorState => d.StateValues!.Value.Map(QueryActuatorState(track, read)),
            PresentationDriver.CommittedPrismaticPhase => d.PrismaticValues!.Value.Map(QueryPrismaticPhase(track, read)),
            PresentationDriver.CommittedContactLoadPhase => d.StateValues!.Value.Map(QueryContactLoadPhase(track, read)),
            PresentationDriver.CommittedTimerPhase => d.StateValues!.Value.Map(QueryTimerPhase(track, read)),
            PresentationDriver.CommittedTransmissionPhase => d.FourStateValues!.Value.Map(QueryTransmission(track, read).Phase),
            _ => throw new ArgumentException("Unsupported discrete state driver.")
        };
    }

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
        var world = schedule.World.Playback == WorldPlayback.Running
            ? anchor.AddElapsed(PhysicalTime.FromNanoseconds(schedule.World.AnchorMaster.Value), master)
            : anchor;
        return Advance(world > committed ? committed : world);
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
        {
            var d = track.Declaration;
            if (!track.Visible) continue;
            if (track.RatePhase is { } phase)
            {
                track.Value = phase.Sample(_time);
                _samples.Add(new(track.Target, track.Owner, track.Index, Value(d.Property, track.Value)));
                continue;
            }
            var amount = track.Handle is { } handle
                ? BitConverter.UInt32BitsToSingle(_batch.Read(handle).Value.CanonicalBits)
                : track.Input;
            if (d.Driver == PresentationDriver.Event)
            {
                // Shared impulse output is cosmetic and cannot feed back into physical state.
                var value = AnimationValue.Blend(Value(d.Property, d.From), Value(d.Property, d.To), new(amount));
                track.Value = BitConverter.UInt32BitsToSingle(value.CanonicalBits);
                _samples.Add(new(track.Target, track.Owner, track.Index, value));
                continue;
            }
            if (d.Curve == PresentationCurve.ExponentialFollow) track.Value = amount;
            else track.Value = PresentationDriverRules.Output(amount, d.Mapping, d.From, d.To);
            _samples.Add(new(track.Target, track.Owner, track.Index, Value(d.Property, track.Value)));
        }
        return _samples;
    }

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
                if (Property(track.Declaration.Property) != channel)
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

    public static AnimationProperty Property(PresentationProperty property) => property switch
    {
        PresentationProperty.Visible => AnimationProperty.ColourBlend,
        PresentationProperty.LocalRotationZ => AnimationProperty.LocalRotationAngle,
        PresentationProperty.LocalX or PresentationProperty.LocalY or PresentationProperty.LocalZ => AnimationProperty.LocalTranslation,
        PresentationProperty.UniformScale or PresentationProperty.ScaleX or PresentationProperty.ScaleY or PresentationProperty.ScaleZ => AnimationProperty.UniformScale,
        PresentationProperty.AlbedoRed or PresentationProperty.EmissionRed => AnimationProperty.ColourRed,
        PresentationProperty.AlbedoGreen or PresentationProperty.EmissionGreen => AnimationProperty.ColourGreen,
        PresentationProperty.AlbedoBlue or PresentationProperty.EmissionBlue => AnimationProperty.ColourBlue,
        _ => throw new ArgumentException("Unknown declared property.")
    };
    public static AnimationValue Value(PresentationProperty property, float value) => WorkshopAnimationWire.Value(Property(property), value);
}
