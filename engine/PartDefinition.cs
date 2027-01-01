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
/// bundle entry. The scene supplies artwork; baked bundle geometry and snap sockets supply physics and snapping.</summary>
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
    /// <summary>Every body of the part in its own frame as a Run with these settings would start it.</summary>
    internal IReadOnlyList<WorkshopPhysicsCompiler.InitialPose> BodyPoses(IReadOnlyDictionary<string, float> parameters) =>
        WorkshopPhysicsCompiler.AssembleInitialBodies(new(default, default, CanonicalRotation.Identity), parameters,
            _physics.Mechanical?.Sliders ?? [], GeometryPositions.Hinges(_physics, parameters)).Slots;
    public IReadOnlyList<ParameterDescriptor> Parameters => _physics.Metadata.Parameters;

    public IReadOnlyList<ExtractedCollider> Colliders => _bundle.Colliders(_physics).Select(ExtractedCollider.Admit).ToArray();

    /// <summary>The part's snap sockets at <paramref name="parameters"/> (ENGINE-CAPABILITY-INSTANCES D15), in declaration order, each
    /// with its locator's part-local pose and bore and its offset bindings applied; none for a part without the capability.</summary>
    public IReadOnlyList<SnapSocket> Sockets(InstanceParameterCollection? parameters)
    {
        parameters?.Validate(Parameters);
        return _bundle.Sockets(_physics, parameters?.ToBundleValues());
    }
}
