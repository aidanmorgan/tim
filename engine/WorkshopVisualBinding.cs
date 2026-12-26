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
    // Each rule says whether it changed the node. Godot takes every write for a change of the picture, so an equal value is not written.
    private abstract record Rule(AnimationProperty Channel);
    private sealed record NodeRule(AnimationProperty Channel, Func<Node3D, float, bool> Write) : Rule(Channel);
    private sealed record ColourRule(AnimationProperty Channel, MaterialUse Use, ColourComponent Component) : Rule(Channel);

    private static readonly FrozenDictionary<PresentationProperty, Rule> Rules = new[]
    {
        RuleEntry(PresentationProperty.LocalX, static (node, value) => Position(node, Vector3.Axis.X, value)),
        RuleEntry(PresentationProperty.LocalY, static (node, value) => Position(node, Vector3.Axis.Y, value)),
        RuleEntry(PresentationProperty.LocalZ, static (node, value) => Position(node, Vector3.Axis.Z, value)),
        RuleEntry(PresentationProperty.LocalRotationZ, RotationZ),
        RuleEntry(PresentationProperty.UniformScale, UniformScale),
        RuleEntry(PresentationProperty.ScaleX, static (node, value) => Scale(node, Vector3.Axis.X, value)),
        RuleEntry(PresentationProperty.ScaleY, static (node, value) => Scale(node, Vector3.Axis.Y, value)),
        RuleEntry(PresentationProperty.ScaleZ, static (node, value) => Scale(node, Vector3.Axis.Z, value)),
        Colour(PresentationProperty.AlbedoRed, ColourComponent.Red, MaterialUse.Albedo),
        Colour(PresentationProperty.AlbedoGreen, ColourComponent.Green, MaterialUse.Albedo),
        Colour(PresentationProperty.AlbedoBlue, ColourComponent.Blue, MaterialUse.Albedo),
        Colour(PresentationProperty.EmissionRed, ColourComponent.Red, MaterialUse.Emission),
        Colour(PresentationProperty.EmissionGreen, ColourComponent.Green, MaterialUse.Emission),
        Colour(PresentationProperty.EmissionBlue, ColourComponent.Blue, MaterialUse.Emission),
        RuleEntry(PresentationProperty.Visible, Visible)
    }.ToFrozenDictionary();

    private static KeyValuePair<PresentationProperty, Rule> RuleEntry(PresentationProperty property, Func<Node3D, float, bool> write) =>
        new(property, new NodeRule(PresentationPropertyRules.Channel(property), write));

    private readonly Node3D _target;
    private readonly Rule _rule;
    // Asking a node for its material costs more than writing a colour. It is asked again after MaterialReplaced.
    private StandardMaterial3D? _material;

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

    internal static MaterialUse MaterialFor(PresentationProperty property) => GetRule(property) is ColourRule colour ? colour.Use : MaterialUse.None;

    /// <summary>Gives the node the value and says whether that changed it.</summary>
    public bool ApplyValue(AnimationValue sample)
    {
        if (sample.Property != _rule.Channel) throw new ArgumentException("Visual sample property differs from its declaration.");
        if (_rule is not ColourRule colour) return Write(_target, sample);
        _material ??= (StandardMaterial3D)((MeshInstance3D)_target).MaterialOverride;
        return ApplyColour(_material, colour.Component, colour.Use, sample.Number);
    }

    /// <summary>The target draws with another material now: the next colour goes to that one.</summary>
    internal void MaterialReplaced() => _material = null;

    private bool Write(Node3D node, AnimationValue sample) => ((NodeRule)_rule).Write(node, sample.Number);

    internal Node3D Target => _target;
    internal bool IsTransform => WritesTransform(_rule.Channel);
    internal bool UsesRotationScale => WritesBasis(_rule.Channel);

    internal void ProjectTransform(Node3D projection, AnimationValue sample) => Write(projection, sample);

    internal static bool WritesTransform(AnimationProperty property) =>
        property == AnimationProperty.LocalTranslation || WritesBasis(property);

    internal static bool WritesBasis(AnimationProperty property) =>
        property is AnimationProperty.LocalRotationAngle or AnimationProperty.UniformScale;

    private static bool Position(Node3D target, Vector3.Axis axis, float value)
    {
        var position = target.Position;
        if (position[(int)axis] == value) return false;
        position[(int)axis] = value;
        target.Position = position;
        return true;
    }

    private static bool Scale(Node3D target, Vector3.Axis axis, float value)
    {
        var scale = target.Scale;
        if (scale[(int)axis] == value) return false;
        scale[(int)axis] = value;
        target.Scale = scale;
        return true;
    }

    private static bool UniformScale(Node3D target, float value)
    {
        var scale = Vector3.One * value;
        if (target.Scale == scale) return false;
        target.Scale = scale;
        return true;
    }

    private static bool Visible(Node3D target, float value)
    {
        var visible = value >= .5f;
        if (target.Visible == visible) return false;
        target.Visible = visible;
        return true;
    }

    private static bool RotationZ(Node3D target, float value)
    {
        var rotation = target.Rotation;
        if (rotation.Z == value) return false;
        rotation.Z = value;
        target.Rotation = rotation;
        return true;
    }

    private static KeyValuePair<PresentationProperty, Rule> Colour(PresentationProperty property, ColourComponent component, MaterialUse use) =>
        new(property, new ColourRule(PresentationPropertyRules.Channel(property), use, component));

    private static bool ApplyColour(StandardMaterial3D material, ColourComponent component, MaterialUse use, float value)
    {
        var emission = use == MaterialUse.Emission;
        var colour = emission ? material.Emission : material.AlbedoColor;
        var channel = (int)component;
        if (colour[channel] == value) return false;
        colour[channel] = value;
        if (emission) material.Emission = colour;
        else material.AlbedoColor = colour;
        return true;
    }
}
