using System;
using System.Buffers.Binary;
using CuriousContraptions.Abstractions;
using System.Collections.Generic;
using System.Linq;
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
        // A sample may lie ahead of the page's clock: after a correction the worker goes on by its own until it is answered. Such a sample
        // waits, like every other, until the tick that it shows is drawn.
        if (sample.AppliedAt.Value < active.InstalledAt.Value ||
            sample.Pulse.Value < active.FirstAnimation.Value ||
            _core.Scheduling.Deadline(active.Settings.AnimationRate, sample.Pulse).Value > sample.AppliedAt.Value ||
            sample.Geometry.Tick.Value < active.World.AnchorTick.Value ||
            sample.Geometry.Tick.Value > _core.Scheduling.DueTick(active.World, active.Settings, sample.AppliedAt).Value ||
            sample.Pulse.Value <= samples[^1].Pulse.Value || sample.Geometry.Tick.Value < samples[^1].Geometry.Tick.Value)
            throw new ArgumentException("Geometry sample is outside its installation's time or reversed.");
        samples.Add(sample);
        // While no frame or pose advances, the shown sample stays and those waiting behind it are kept no longer than the poses' own stale limit.
        while (samples.Count > 2 && samples[2].AppliedAt.Value <= sample.AppliedAt.Value - WorkshopPoseHistory.StaleNanoseconds) samples.RemoveAt(1);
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

    private readonly DeclaredPresentationIndex _declared = new();
    private readonly List<DeclaredPresentationSample> _declaredFrame = new(16);

    /// <summary>The animated values that this client has looked at, for the test that bounds a frame's work.</summary>
    internal long DeclaredVisits => _declared.Visits;

    public void SetDeclaredVisible(GpuBodyId owner, bool visible)
    {
        ObjectDisposedException.ThrowIf(_disposed, this); ThrowIfTransportFailed();
        _declared.Show(owner, visible);
        if (!visible)
            foreach (var value in _declared.Of(owner)) value.Waiting.Clear();
        PumpDeclaredVisibility();
    }

    private void PumpDeclaredVisibility()
    {
        if (_animationPending is not null || _preparation is not null || _schedule is not { } schedule ||
            !_declared.TryUntold(out var target, out var visible)) return;
        SendAnimation(new(target.Id, schedule.World.WorldGeneration, checked(_animationSequence + 1),
            schedule.World.Epoch.Value, AnimationControlKind.Visibility, visible, target.InitialValue, target.InitialValue, 1,
            AnimationCurve.Linear, Property: target.Property), schedule);
        _declared.Tell(target.Owner, visible);
    }

    /// <summary>The worker refused the change, so it still holds the opposite: a change is sent only when the two differ. A refusal of a
    /// change for an earlier world or cadence says nothing about the present ones, which began anew.</summary>
    private void RetryDeclaredVisibility(WorkshopAnimationControl command)
    {
        if (_schedule is { } active && command.World == active.World.WorldGeneration && _animationPendingCadence == active.Revision &&
            _declared.TryValue(command.Target, out var value)) _declared.Tell(value.Target.Owner, !command.Visible);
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
        _declared.Install(construction.Presentation.Select(track => new DeclaredTarget(track.Target, track.Owner, track.Binding,
            _core.Presentation.PropertyFor(track.Declaration.Property), PresentationDriverRules.InitialValue(track.Declaration))));
    }

    private void ReceiveDeclaredSample(WorkshopAnimationSample sample, AnimationOutputKind kind, WorkshopSchedule active)
    {
        if (sample.World.Value < active.World.WorldGeneration.Value || sample.Generation < active.World.Epoch.Value) return;
        if (sample.World != active.World.WorldGeneration ||
            sample.Generation != active.World.Epoch.Value || !_declared.TryValue(sample.Target, out var value))
            throw new ArgumentException("Foreign declared presentation sample.");
        if (sample.Property != value.Target.Property) throw new ArgumentException("Declared presentation property changed.");
        if (kind == AnimationOutputKind.Acknowledgement) return;
        if (kind != AnimationOutputKind.Sample) throw new ArgumentException("Unsupported declared output.");
        var samples = value.Waiting;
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
        if (!_frameAdmitted || _schedule is not { } active || !_declared.IsShown(owner)) return false;
        foreach (var value in _declared.Of(owner))
        {
            if (!value.Waiting.TryDue(_frameMaster, out var sample) ||
                sample.World != active.World.WorldGeneration || sample.Generation != active.World.Epoch.Value) continue;
            _declaredFrame.Add(new(value.Target.Id, owner, value.Target.Binding, _core.Codecs.Animation.Value(sample.Property, sample.Value)));
        }
        return _declaredFrame.Count > 0;
    }
}
