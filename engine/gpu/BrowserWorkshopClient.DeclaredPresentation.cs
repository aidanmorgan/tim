using System;
using CuriousContraptions.Abstractions;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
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
        if (batch.Session != Session) throw new ArgumentException("Animation channels of another session.");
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
        return physical.World == Epoch ? _core.Presentation.Links(scene, physical)
            : _core.Presentation.CommittedLinks(scene, _installedRead);
    }

    private readonly DeclaredPresentationIndex _declared = new();

    /// <summary>The animated values that this client has looked at, for the test that bounds a frame's work.</summary>
    internal long DeclaredVisits => _declared.Visits;

    public void SetDeclaredVisible(GpuBodyId owner, bool visible)
    {
        ObjectDisposedException.ThrowIf(_disposed, this); ThrowIfTransportFailed();
        _declared.Show(owner, visible);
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

    /// <summary>One part's channels at the moment that this frame draws its bodies at.</summary>
    public bool TryDeclaredFrame(WorkshopPresentationSample physical, GpuBodyId owner,
        out IReadOnlyList<DeclaredPresentationSample> samples)
    {
        ObjectDisposedException.ThrowIf(_disposed, this); ThrowIfTransportFailed();
        samples = physical.World == Epoch && _channels.At(physical.Moment) is { } batch
            ? _declared.Of(owner, batch, _core.Codecs.Animation) : [];
        return samples.Count > 0;
    }
}
