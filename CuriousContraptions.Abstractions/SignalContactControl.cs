using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace CuriousContraptions.Abstractions;

/// <summary>When a supply contact is closed: while its signal node is Latched, while its timer is Counting, while its node's level is
/// Asserted, or always (<see cref="Closed"/>) or never (<see cref="Open"/>), which name no node.</summary>
public enum SignalContactState : byte { Latched, TimerCounting, Asserted, Open, Closed }

[JsonPolymorphic(TypeDiscriminatorPropertyName = "Observation")]
[JsonDerivedType(typeof(SignalStateContactControl), "SignalState")]
[JsonDerivedType(typeof(FixedContactControl), "Fixed")]
[JsonDerivedType(typeof(ChoiceContactControl), "Choice")]
public abstract record SupplyContactControl;
/// <summary>A contact switched by a signal node of its own package.</summary>
public sealed record SignalStateContactControl(SignalNodeId Node, SignalContactState State) : SupplyContactControl;
/// <summary>A contact that never changes: always closed, or always open.</summary>
public sealed record FixedContactControl(bool Closed) : SupplyContactControl;
/// <summary>A contact whose control is chosen by one build-only Choice parameter: one control per option, every option exactly once.</summary>
public sealed record ChoiceContactControl(ParameterId Parameter, IReadOnlyList<ContactOption> Options) : SupplyContactControl;
/// <summary>The control a contact takes under one option: a signal state or a fixed state, never another choice.</summary>
public readonly record struct ContactOption(string Option, SupplyContactControl Control);
