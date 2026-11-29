using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using Godot;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Presentation;

namespace CuriousContraptions;

/// <summary>Render boundary for immutable property bindings evaluated by shared Animation.</summary>
public sealed class WorkshopVisualBinding
{
    internal enum MaterialUse : byte { None, Albedo, Emission }
    private enum ColourComponent : byte { Red, Green, Blue }
    private sealed record Rule(AnimationProperty Channel, Action<Node3D, float> Write, MaterialUse Material = MaterialUse.None);

    private static readonly FrozenDictionary<PresentationProperty, Rule> Rules = new[]
    {
        RuleEntry(PresentationProperty.LocalX, static (node, value) => Position(node, Vector3.Axis.X, value)),
        RuleEntry(PresentationProperty.LocalY, static (node, value) => Position(node, Vector3.Axis.Y, value)),
        RuleEntry(PresentationProperty.LocalZ, static (node, value) => Position(node, Vector3.Axis.Z, value)),
        RuleEntry(PresentationProperty.LocalRotationZ, RotationZ),
        RuleEntry(PresentationProperty.UniformScale, static (node, value) => node.Scale = Vector3.One * value),
        RuleEntry(PresentationProperty.ScaleX, static (node, value) => Scale(node, Vector3.Axis.X, value)),
        RuleEntry(PresentationProperty.ScaleY, static (node, value) => Scale(node, Vector3.Axis.Y, value)),
        RuleEntry(PresentationProperty.ScaleZ, static (node, value) => Scale(node, Vector3.Axis.Z, value)),
        Colour(PresentationProperty.AlbedoRed, ColourComponent.Red, MaterialUse.Albedo),
        Colour(PresentationProperty.AlbedoGreen, ColourComponent.Green, MaterialUse.Albedo),
        Colour(PresentationProperty.AlbedoBlue, ColourComponent.Blue, MaterialUse.Albedo),
        Colour(PresentationProperty.EmissionRed, ColourComponent.Red, MaterialUse.Emission),
        Colour(PresentationProperty.EmissionGreen, ColourComponent.Green, MaterialUse.Emission),
        Colour(PresentationProperty.EmissionBlue, ColourComponent.Blue, MaterialUse.Emission),
        RuleEntry(PresentationProperty.Visible, static (node, value) => node.Visible = value >= .5f)
    }.ToFrozenDictionary();

    private static KeyValuePair<PresentationProperty, Rule> RuleEntry(PresentationProperty property,
        Action<Node3D, float> write, MaterialUse material = MaterialUse.None) =>
        new(property, new(PresentationPropertyRules.Channel(property), write, material));

    private readonly Node3D _target;
    private readonly Rule _rule;

    internal WorkshopVisualBinding(Node3D target, PresentationProperty property)
    {
        _target = target;
        _rule = GetRule(property);
    }

    internal WorkshopVisualBinding(Node3D target, PresentationProperty property, float neutral, float active)
        : this(target, property)
    {
        var value = AnimationPropertyRules.ScalarFactory(_rule.Channel);
        _ = value(neutral);
        _ = value(active);
    }

    private static Rule GetRule(PresentationProperty property) =>
        Rules.TryGetValue(property, out var rule) ? rule : throw new ArgumentException("Undefined presentation property.");

    internal static MaterialUse MaterialFor(PresentationProperty property) => GetRule(property).Material;

    public void ApplyValue(AnimationValue sample)
    {
        if (sample.Property != _rule.Channel) throw new ArgumentException("Visual sample property differs from its declaration.");
        _rule.Write(_target, sample.Number);
    }

    internal Node3D Target => _target;
    internal bool IsTransform => WritesTransform(_rule.Channel);
    internal bool UsesRotationScale => WritesBasis(_rule.Channel);

    internal void ProjectTransform(Node3D projection, AnimationValue sample) => _rule.Write(projection, sample.Number);

    internal static bool WritesTransform(AnimationProperty property) =>
        property == AnimationProperty.LocalTranslation || WritesBasis(property);

    internal static bool WritesBasis(AnimationProperty property) =>
        property is AnimationProperty.LocalRotationAngle or AnimationProperty.UniformScale;

    private static void Position(Node3D target, Vector3.Axis axis, float value)
    {
        var position = target.Position;
        position[(int)axis] = value;
        target.Position = position;
    }

    private static void Scale(Node3D target, Vector3.Axis axis, float value)
    {
        var scale = target.Scale;
        scale[(int)axis] = value;
        target.Scale = scale;
    }

    private static void RotationZ(Node3D target, float value)
    {
        var rotation = target.Rotation;
        rotation.Z = value;
        target.Rotation = rotation;
    }

    private static KeyValuePair<PresentationProperty, Rule> Colour(PresentationProperty property, ColourComponent component, MaterialUse use) =>
        RuleEntry(property, (node, value) => ApplyColour(node, component, use, value), use);

    private static void ApplyColour(Node3D node, ColourComponent component, MaterialUse use, float value)
    {
        var material = (StandardMaterial3D)((MeshInstance3D)node).MaterialOverride;
        var emission = use == MaterialUse.Emission;
        var colour = emission ? material.Emission : material.AlbedoColor;
        colour[(int)component] = value;
        if (emission) material.Emission = colour;
        else material.AlbedoColor = colour;
    }
}
