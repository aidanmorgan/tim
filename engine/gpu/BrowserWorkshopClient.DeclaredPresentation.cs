using System;
using CuriousContraptions.Abstractions;
using System.Collections.Generic;
using System.Collections.Immutable;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Gpu;

public sealed partial class BrowserWorkshopClient
{
    /// <summary>The installed world's animation channels, and the newest channels of the player interface, which belong to no world.</summary>
    private readonly WorkshopChannelFrames _channels = new();
    private ImmutableArray<AnimationChannelValue> _interfaceChannels = [];

    private void ReceiveChannels()
    {
        var batch = _core.Codecs.Animation.ReadChannels(_transport.EventBytes(_id.Value));
        if (batch.Session != Peer.Session) throw new ArgumentException("Animation channels of another session.");
        if (batch.World.Value != 0) { _channels.Add(batch); return; }
        foreach (var channel in batch.Channels)
            if ((channel.Target != _core.UiCurves.Hint.AnimationTarget && channel.Target != _core.UiCurves.Goal.AnimationTarget) ||
                channel.Property != AnimationProperty.Opacity)
                throw new ArgumentException("An interface channel has no declared target.");
        _interfaceChannels = batch.Channels;
    }

    /// <summary>The belts at the moment and from the bodies that this frame draws. A frame of an earlier world gives those of the installed
    /// endpoint, at which the parts are then placed.</summary>
    public IReadOnlyList<MechanicalLinkGeometry> MechanicalFrames(WorkshopPresentationSample physical)
    {
        ObjectDisposedException.ThrowIf(_disposed, this); ThrowIfTransportFailed();
        if (_compiledScene is not { MechanicalLinks.Length: > 0 } scene) return [];
        return physical.Evidence.WorldEpoch == Epoch ? _core.Presentation.Links(scene, physical)
            : _core.Presentation.CommittedLinks(scene, _installedRead);
    }

    private readonly Dictionary<AnimationTargetId, (GpuBodyId Owner, int Binding, AnimationProperty Property)> _declaredTargets = new(16);
    private readonly Dictionary<GpuBodyId, List<DeclaredPresentationSample>> _declaredFrame = new(16);
    private AnimationChannelBatch? _declaredBatch;
    private readonly Dictionary<GpuBodyId, bool> _declaredVisibility = new(16);
    private readonly Dictionary<AnimationTargetId, bool> _declaredVisibilitySent = new(16);

    public void SetDeclaredVisible(GpuBodyId owner, bool visible)
    {
        ObjectDisposedException.ThrowIf(_disposed, this); ThrowIfTransportFailed();
        _declaredVisibility[owner] = visible;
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
                        Property: target.Value.Property), schedule);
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
        _declaredTargets.Clear(); _declaredFrame.Clear(); _declaredBatch = null;
        _declaredVisibility.Clear(); _declaredVisibilitySent.Clear();
        foreach (var binding in construction.Presentation)
            _declaredTargets.Add(binding.Target, (binding.Owner, binding.Binding, _core.Presentation.PropertyFor(binding.Declaration.Property)));
    }

    /// <summary>One part's channels at the moment that this frame draws its bodies at.</summary>
    public bool TryDeclaredFrame(WorkshopPresentationSample physical, GpuBodyId owner,
        out IReadOnlyList<DeclaredPresentationSample> samples)
    {
        ObjectDisposedException.ThrowIf(_disposed, this); ThrowIfTransportFailed();
        samples = [];
        if (physical.Evidence.WorldEpoch != Epoch || _channels.At(physical.SimulationTime.Time) is not { } batch ||
            _declaredVisibility.TryGetValue(owner, out var visible) && !visible) return false;
        if (!ReferenceEquals(batch, _declaredBatch)) ArrangeByOwner(batch);
        if (!_declaredFrame.TryGetValue(owner, out var owned) || owned.Count == 0) return false;
        samples = owned;
        return true;
    }

    private void ArrangeByOwner(AnimationChannelBatch batch)
    {
        foreach (var owned in _declaredFrame.Values) owned.Clear();
        foreach (var channel in batch.Channels)
        {
            if (!_declaredTargets.TryGetValue(channel.Target, out var target) || channel.Property != target.Property)
                throw new ArgumentException("A world's channel has no declared target.");
            if (!_declaredFrame.TryGetValue(target.Owner, out var owned)) _declaredFrame.Add(target.Owner, owned = new(4));
            owned.Add(new(channel.Target, target.Owner, target.Binding, _core.Codecs.Animation.Value(channel.Property, channel.Value)));
        }
        _declaredBatch = batch;
    }
}
