using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using CuriousContraptions.Bundle;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>One catalogue part as the game uses it: a plain runtime record built by <see cref="PartRegistry"/> from one element
/// bundle entry. The scene supplies artwork; baked bundle geometry and tube mouths supply physics and snapping.</summary>
public sealed class PartDefinition
{
    public PartDefinition(IBundleServices bundle, PartId partId, string title, string description, ElementCategory category, Color color, string iconPath,
        PackedScene? scene, BundleEntry physics)
    {
        if (physics.Metadata.Id != partId.Value) throw new ArgumentException("Part and baked geometry identities disagree.");
        var errors = bundle.Validate([new NamedEntry(partId.Value, physics)]);
        if (errors.Count != 0) throw new ArgumentException(string.Join("; ", errors));
        _bundle = bundle;
        _physics = physics;
        PartId = partId;
        Title = title;
        Description = description;
        Category = category;
        Color = color;
        IconPath = iconPath;
        Scene = scene;
        var defaults = Parameters.ToDictionary(parameter => parameter.Key, parameter => parameter.Default, StringComparer.Ordinal);
        DefaultBodyPoses = WorkshopPhysicsCompiler.AssembleInitialBodies(new(default, default, CanonicalRotation.Identity),
            defaults, _physics.Mechanical?.Sliders ?? [], _physics.Mechanical?.Hinges ?? []).Slots;
    }

    private readonly BundleEntry _physics;
    private readonly IBundleServices _bundle;

    public PartId PartId { get; }
    /// <summary>The element id at the Godot node-name and metadata boundary.</summary>
    public string Id => PartId.Value;
    public string Title { get; }
    public string Description { get; }
    public ElementCategory Category { get; }
    /// <summary>The element's approved palette colour (DESIGN.md).</summary>
    public Color Color { get; }
    /// <summary>The package's icon.svg, which the palette renders.</summary>
    public string IconPath { get; }
    /// <summary>The authored scene identity; private loading does not require global cache registration.</summary>
    public string ScenePath => _physics.Metadata.ScenePath;
    public PackedScene? Scene { get; }

    public ElementPresentation Presentation => _physics.Presentation;
    internal bool HasPhysicalRoot => _physics.Footprint.Bodies != 0;
    internal IReadOnlyList<WorkshopPhysicsCompiler.InitialPose> DefaultBodyPoses { get; }
    public IReadOnlyList<ParameterDescriptor> Parameters => _physics.Metadata.Parameters;

    public IReadOnlyList<ExtractedCollider> Colliders => _bundle.Colliders(_physics).Select(ExtractedCollider.Admit).ToArray();

    public IReadOnlyDictionary<string, ExtractedPortLocator> PortLocators => Mouths(null);

    public IReadOnlyDictionary<string, ExtractedPortLocator> Mouths(InstanceParameterCollection? parameters)
    {
        parameters?.Validate(Parameters);
        return _bundle.Mouths(_physics, parameters?.ToBundleValues()).ToDictionary(mouth => mouth.End switch
        {
            TubeEnd.Start => "mouth_start",
            TubeEnd.End => "mouth_end",
            _ => throw new ArgumentException("Undefined tube end.")
        }, mouth => new ExtractedPortLocator(mouth.End == TubeEnd.Start ? "mouth_start" : "mouth_end",
            new(mouth.Position.X, mouth.Position.Y, mouth.Position.Z),
            new(mouth.Rotation.X, mouth.Rotation.Y, mouth.Rotation.Z, mouth.Rotation.W),
            mouth.End == TubeEnd.Start ? TubeMouthEnd.Start : TubeMouthEnd.End, mouth.BoreRadius));
    }
}

public enum TubeMouthEnd { Start = 1, End = 2 }

public readonly record struct ExtractedPortLocator(
    string PortId, Vector3 Position, Quaternion Rotation, TubeMouthEnd? Mouth = null, float? BoreRadius = null);
