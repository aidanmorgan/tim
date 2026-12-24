using System;
using System.Buffers.Binary;
using CuriousContraptions.Abstractions;
using System.Collections.Generic;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Gpu;

public sealed partial class BrowserWorkshopClient
{
    /// <summary>Each installed link's samples in pulse order. The first is the one shown: its installation's committed endpoint, until a
    /// later sample's time is shown. Bodies are shown one display delay behind the newest sample, so the samples inside that delay
    /// wait here.</summary>
    private readonly Dictionary<AnimationTargetId, List<MechanicalLinkSample>> _mechanicalSamples = new();
    private readonly List<MechanicalLinkGeometry> _mechanicalFrame = new();

    /// <summary>Every installation starts each of its links at its committed endpoint, as it does each body, so the belt and its wheels
    /// change together. The endpoint stands for the pulse already due at the installation; the worker's first is the next one.</summary>
    private void InstallMechanicalLinks(WorkshopSchedule schedule, IReadOnlyList<MechanicalLinkGeometry> endpoint)
    {
        _mechanicalSamples.Clear();
        foreach (var geometry in endpoint)
            _mechanicalSamples.Add(geometry.Target, [new(schedule.World.WorldGeneration, schedule.World.Epoch.Value,
                new(schedule.FirstAnimation.Value - 1), schedule.InstalledAt, geometry)]);
    }

    private void ReceiveMechanicalGeometry(byte[] bytes)
    {
        var cadence = new CadenceRevision(BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(24)));
        cadence.Validate();
        var sample = _core.Codecs.Animation.ReadGeometry(bytes, Peer.Session, Peer.Generation, cadence);
        if (_schedule is not { } active) return;
        // Recognized current-format output can still be in flight when its installation retires.
        if (cadence.Value < active.Revision.Value || PrecedesCommit(active, cadence, sample.World, sample.Generation) ||
            sample.World.Value < active.World.WorldGeneration.Value ||
            (sample.World == active.World.WorldGeneration && sample.Generation < active.World.Epoch.Value)) return;
        if (sample.World != active.World.WorldGeneration || sample.Generation != active.World.Epoch.Value ||
            !_mechanicalSamples.TryGetValue(sample.Geometry.Target, out var samples))
            throw new ArgumentException("Foreign geometry sample.");
        // While the clock renews, the sample's time cannot be checked and no display frame is admitted; the next pulse publishes the link again.
        if (!Clock.TryMasterNow(_transport.EventTime(_id.Value), out var now)) return;
        if (sample.AppliedAt.Value < active.InstalledAt.Value || sample.AppliedAt.Value > now.Upper ||
            sample.Pulse.Value < active.FirstAnimation.Value ||
            _core.Scheduling.Deadline(active.Settings.AnimationRate, sample.Pulse).Value > sample.AppliedAt.Value ||
            sample.Geometry.Tick.Value < active.World.AnchorTick.Value ||
            sample.Geometry.Tick.Value > _core.Scheduling.DueTick(active.World, active.Settings, sample.AppliedAt).Value ||
            sample.Pulse.Value <= samples[^1].Pulse.Value || sample.Geometry.Tick.Value < samples[^1].Geometry.Tick.Value)
            throw new ArgumentException("Geometry sample is outside its installation's time or reversed.");
        samples.Add(sample);
        // While no frame or pose advances, the shown sample stays and those waiting behind it are kept no longer than the poses' own stale limit.
        while (samples.Count > 2 && samples[2].AppliedAt.Value <= now.Lower - WorkshopPoseHistory.StaleNanoseconds) samples.RemoveAt(1);
    }

    /// <summary>Each installed link's newest geometry that is not later than the physics time shown with it, or its installation's
    /// endpoint while there is none.</summary>
    public IReadOnlyList<MechanicalLinkGeometry> MechanicalFrames(WorkshopPresentationSample physical)
    {
        _mechanicalFrame.Clear();
        if (_schedule is not { } active) return _mechanicalFrame;
        bool Shown(MechanicalLinkSample sample) =>
            new PhysicalTime(checked(sample.Geometry.Tick.Value * active.Settings.PhysicalStepsPerCommit)) <= physical.SimulationTime.Time;
        foreach (var samples in _mechanicalSamples.Values)
        {
            while (samples.Count > 1 && Shown(samples[1])) samples.RemoveAt(0);
            _mechanicalFrame.Add(samples[0].Geometry);
        }
        return _mechanicalFrame;
    }

    /// <summary>One animation channel's samples in the order of their times. The one that is due stays shown until the next one is due,
    /// so a channel moves with every frame wherever the frames fall between the worker's pulses, and however far the page's clock is off
    /// within its mapping.</summary>
    private sealed class ChannelSamples
    {
        private readonly List<WorkshopAnimationSample> _samples = new(4);
        public WorkshopAnimationSample? Newest => _samples.Count > 0 ? _samples[^1] : null;
        public void Clear() => _samples.Clear();

        /// <summary>While no frame comes, samples wait no longer than the poses' own stale limit. That bounds the queue: one sample that
        /// is due, and those of the 50 ms before the newest.</summary>
        public void Add(WorkshopAnimationSample sample)
        {
            _samples.Add(sample);
            while (_samples.Count > 1 && _samples[1].AppliedAt.Value <= sample.AppliedAt.Value - WorkshopPoseHistory.StaleNanoseconds) _samples.RemoveAt(0);
        }

        /// <summary>The newest sample whose time the frame has reached.</summary>
        public bool TryDue(MasterTimeNanoseconds frame, out WorkshopAnimationSample sample)
        {
            while (_samples.Count > 1 && _samples[1].AppliedAt.Value <= frame.Value) _samples.RemoveAt(0);
            sample = _samples.Count > 0 ? _samples[0] : default;
            return _samples.Count > 0 && sample.AppliedAt.Value <= frame.Value;
        }

        /// <summary>The due sample is applied and not needed again.</summary>
        public void RemoveDue() => _samples.RemoveAt(0);
    }

    private readonly Dictionary<AnimationTargetId, (GpuBodyId Owner, int Binding)> _declaredTargets = new(16);
    private readonly Dictionary<AnimationTargetId, ChannelSamples> _declaredSamples = new(16);
    private readonly List<DeclaredPresentationSample> _declaredFrame = new(16);
    private readonly Dictionary<GpuBodyId, bool> _declaredVisibility = new(16);
    private readonly Dictionary<AnimationTargetId, bool> _declaredVisibilitySent = new(16);

    public void SetDeclaredVisible(GpuBodyId owner, bool visible)
    {
        ObjectDisposedException.ThrowIf(_disposed, this); ThrowIfTransportFailed();
        _declaredVisibility[owner] = visible;
        if (!visible)
            foreach (var target in _declaredTargets)
                if (target.Value.Owner == owner) _declaredSamples.Remove(target.Key);
        PumpDeclaredVisibility();
    }

    private void PumpDeclaredVisibility()
    {
        if (_animationPending is not null || _preparation is not null || _schedule is not { } schedule ||
            _compiledScene is null) return;
        foreach (var target in _declaredTargets)
        {
            var visible = !_declaredVisibility.TryGetValue(target.Value.Owner, out var requested) || requested;
            if (_declaredVisibilitySent.TryGetValue(target.Key, out var sent) ? sent == visible : visible) continue;
            foreach (var instance in _construction.Instances)
                if (instance.Id == target.Value.Owner)
                {
                    var declaration = DeclaredPhysics.Of(instance.PartId).Presentation.Bindings[target.Value.Binding];
                    SendAnimation(new(target.Key, schedule.World.WorldGeneration, checked(_animationSequence + 1),
                        schedule.World.Epoch.Value, AnimationControlKind.Visibility, visible,
                        CuriousContraptions.Abstractions.PresentationDriverRules.InitialValue(declaration),
                        CuriousContraptions.Abstractions.PresentationDriverRules.InitialValue(declaration), 1, AnimationCurve.Linear,
                        Property: _core.Presentation.PropertyFor(declaration.Property)), schedule);
                    foreach (var owned in _declaredTargets)
                        if (owned.Value.Owner == target.Value.Owner) _declaredVisibilitySent[owned.Key] = visible;
                    return;
                }
        }
    }

    private void RetryDeclaredVisibility(WorkshopAnimationControl command)
    {
        if (command.Target.Value >= _core.Presentation.TargetBase)
            if (_declaredTargets.TryGetValue(command.Target, out var target))
                foreach (var owned in _declaredTargets)
                    if (owned.Value.Owner == target.Owner) _declaredVisibilitySent.Remove(owned.Key);
    }

    private SimulationEpoch _firstSamplesEpoch;
    private readonly Dictionary<GpuBodyId, List<DeclaredPresentationSample>> _firstSamples = new(16);

    /// <summary>The installed authored endpoint's first committed samples (ENGINE-ONE-WAY-INSTALL D8), replaced at each Configure or
    /// Reset Commit, so the native consumer draws committed state before any Animation worker sample.</summary>
    private void InstallFirstCommittedSamples(SimulationEpoch epoch, IReadOnlyList<DeclaredPresentationSample> samples)
    {
        _firstSamples.Clear();
        _firstSamplesEpoch = epoch;
        foreach (var sample in samples)
        {
            if (!_firstSamples.TryGetValue(sample.Owner, out var owned)) _firstSamples.Add(sample.Owner, owned = new(4));
            owned.Add(sample);
        }
    }

    public IReadOnlyList<DeclaredPresentationSample> FirstCommittedSamples(GpuBodyId owner)
    {
        ObjectDisposedException.ThrowIf(_disposed, this); ThrowIfTransportFailed();
        if (_firstSamplesEpoch != Epoch)
            throw new InvalidOperationException("First committed samples belong to another installation.");
        return _firstSamples.TryGetValue(owner, out var samples) ? samples : [];
    }

    private void InstallDeclaredTargets(ICompiledScene construction)
    {
        _declaredTargets.Clear(); _declaredSamples.Clear(); _declaredVisibility.Clear(); _declaredVisibilitySent.Clear();
        foreach (var target in _core.Presentation.Targets(construction))
            _declaredTargets.Add(target.Target, (target.Owner, target.Binding));
    }

    private void ReceiveDeclaredSample(WorkshopAnimationSample sample, AnimationOutputKind kind, WorkshopSchedule active)
    {
        if (sample.World.Value < active.World.WorldGeneration.Value || sample.Generation < active.World.Epoch.Value) return;
        if (sample.World != active.World.WorldGeneration ||
            sample.Generation != active.World.Epoch.Value || !_declaredTargets.TryGetValue(sample.Target, out var binding))
            throw new ArgumentException("Foreign declared presentation sample.");
        if (_compiledScene is null) throw new ArgumentException("Missing declared presentation construction.");
        var found = false;
        foreach (var instance in _construction.Instances)
            if (instance.Id == binding.Owner)
            {
                var declaration = DeclaredPhysics.Of(instance.PartId).Presentation.Bindings[binding.Binding];
                if (sample.Property != _core.Presentation.PropertyFor(declaration.Property))
                    throw new ArgumentException("Declared presentation property changed.");
                found = true; break;
            }
        if (!found) throw new ArgumentException("Declared presentation owner disappeared.");
        if (kind == AnimationOutputKind.Acknowledgement) return;
        if (kind != AnimationOutputKind.Sample) throw new ArgumentException("Unsupported declared output.");
        if (!_declaredSamples.TryGetValue(sample.Target, out var samples)) _declaredSamples.Add(sample.Target, samples = new());
        if (samples.Newest is { } previous)
        {
            if (previous.Generation != sample.Generation) samples.Clear();
            else if (sample.Pulse.Value <= previous.Pulse.Value) throw new ArgumentException("Declared presentation publication reversed.");
        }
        samples.Add(sample);
    }

    public bool TryDeclaredFrame(WorkshopPresentationSample physical, GpuBodyId owner,
        out IReadOnlyList<DeclaredPresentationSample> samples)
    {
        ObjectDisposedException.ThrowIf(_disposed, this); ThrowIfTransportFailed();
        _declaredFrame.Clear(); samples = _declaredFrame;
        if (!_frameAdmitted || _schedule is not { } active) return false;
        foreach (var item in _declaredSamples)
        {
            var binding = _declaredTargets[item.Key];
            if (binding.Owner != owner || !item.Value.TryDue(_frameMaster, out var sample) ||
                sample.World != active.World.WorldGeneration || sample.Generation != active.World.Epoch.Value ||
                (_declaredVisibility.TryGetValue(owner, out var visible) && !visible)) continue;
            _declaredFrame.Add(new(item.Key, owner, binding.Binding, _core.Codecs.Animation.Value(sample.Property, sample.Value)));
        }
        return _declaredFrame.Count > 0;
    }
}
