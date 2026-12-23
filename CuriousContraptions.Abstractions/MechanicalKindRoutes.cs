using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Gpu;

/// <summary>What one constraint coordinate kind is: whether a reference of that kind populates exactly its own joint identity, the raw
/// identity it carries, and the reference a raw identity of that kind makes.</summary>
public sealed record CoordinateKindRoute(Func<ConstraintCoordinateReference, bool> Valid,
    Func<ConstraintCoordinateReference, ulong> Identity, Func<ulong, ConstraintCoordinateReference> Of);

/// <summary>The coordinate kind table: one row per <see cref="CoordinateKind"/>, read by reference validation, the wire codec, supply
/// drive consumers and actuator presentation.</summary>
public static class CoordinateKinds
{
    // Read by every coordinate reference's validation, which the physics read builds per transmission.
    private static readonly DenseRoutes<CoordinateKind, CoordinateKindRoute> Routes = new(new Dictionary<CoordinateKind, CoordinateKindRoute>
    {
        {
            CoordinateKind.Revolute, new(static coordinate => coordinate.Revolute.Value != 0 && coordinate.Prismatic == default,
                static coordinate => coordinate.Revolute.Value, static identity => new(new RevoluteConstraintId(identity)))
        },
        {
            CoordinateKind.Prismatic, new(static coordinate => coordinate.Prismatic.Value != 0 && coordinate.Revolute == default,
                static coordinate => coordinate.Prismatic.Value, static identity => new(new PrismaticConstraintId(identity)))
        },
    });

    public static bool TryGet(CoordinateKind kind, [MaybeNullWhen(false)] out CoordinateKindRoute route) => Routes.TryGet(kind, out route);
}

/// <summary>What one continuous-work input kind is: whether a resolved input of that kind populates exactly its own payer identity and
/// sense, whether it carries shaft ratings, and whether a finite store or an electrical supply lane pays it.</summary>
public sealed record ContinuousWorkInputRoute(Func<ContinuousWorkInput, bool> Valid, bool CarriesShaftRating, bool PaysFromStore,
    bool PaysFromSupply);

/// <summary>The continuous-work input kind table: one row per <see cref="ContinuousWorkInputKind"/>, read by input validation, the
/// physics ABI, compiled-scene ownership, supply routing and the simulation's per-substep payment.</summary>
public static class ContinuousWorkInputs
{
    // Read per substep by the airflow store share and per tick by the electrical lane.
    private static readonly DenseRoutes<ContinuousWorkInputKind, ContinuousWorkInputRoute> Routes = new(
        new Dictionary<ContinuousWorkInputKind, ContinuousWorkInputRoute>
        {
            {
                ContinuousWorkInputKind.Store, new(static input => input.Store.Value != 0 && input.Electrical == default &&
                    input.Coordinate == default && input.Sense == 0 && input.Connected,
                    CarriesShaftRating: false, PaysFromStore: true, PaysFromSupply: false)
            },
            {
                ContinuousWorkInputKind.Electrical, new(static input => input.Store == default && input.Electrical.Value != 0 &&
                    input.Coordinate == default && input.Sense == 0 && input.Connected,
                    CarriesShaftRating: false, PaysFromStore: false, PaysFromSupply: true)
            },
            {
                ContinuousWorkInputKind.Coordinate, new(static input => input.Store == default && input.Electrical == default &&
                    input.Coordinate.Value != 0 && (input.Sense == 1 || input.Sense == -1),
                    CarriesShaftRating: true, PaysFromStore: false, PaysFromSupply: false)
            },
        });

    public static bool TryGet(ContinuousWorkInputKind kind, [MaybeNullWhen(false)] out ContinuousWorkInputRoute route) =>
        Routes.TryGet(kind, out route);

    /// <summary>Whether <paramref name="kind"/> has a row and that row carries shaft ratings.</summary>
    public static bool CarriesShaftRating(ContinuousWorkInputKind kind) => TryGet(kind, out var route) && route.CarriesShaftRating;

    /// <summary>Whether <paramref name="kind"/> has a row and a finite store pays that row's input.</summary>
    public static bool PaysFromStore(ContinuousWorkInputKind kind) => TryGet(kind, out var route) && route.PaysFromStore;

    /// <summary>Whether <paramref name="kind"/> has a row and an electrical supply lane pays that row's input.</summary>
    public static bool PaysFromSupply(ContinuousWorkInputKind kind) => TryGet(kind, out var route) && route.PaysFromSupply;
}

/// <summary>What one body-target kind selects: whether it names one body (and so carries that body's identity or slot), whether it
/// selects by target class (and so carries a class mask), and whether a contact trigger may declare it.</summary>
public sealed record BodyTargetRoute(bool Named, bool Classes, bool AdmittedByContactTrigger)
{
    /// <summary>Whether a set of this kind naming <paramref name="named"/> (unset for an unnamed kind) with class mask
    /// <paramref name="setClasses"/> contains <paramref name="body"/> of class mask <paramref name="bodyClasses"/>: an identified body,
    /// the named one when the kind names one, and one sharing a class with the set when the kind selects by class (the one class rule,
    /// <see cref="TargetMask.Intersects(ReadOnlySpan{uint}, ReadOnlySpan{uint})"/>).</summary>
    public bool Contains(GpuBodyId named, GpuBodyId body, ReadOnlySpan<uint> setClasses, ReadOnlySpan<uint> bodyClasses) =>
        body.Value != 0 && (!Named || named == body) && (!Classes || TargetMask.Intersects(setClasses, bodyClasses));
}

/// <summary>The body-target kind table: one row per <see cref="BodyTargetKind"/>, read by target-set validation and membership, the
/// physics ABI's target slots and decode, and the compilers' named-target checks.</summary>
public static class BodyTargets
{
    // Read per tick by every sensor, guide, chamber and contact-work membership test.
    private static readonly DenseRoutes<BodyTargetKind, BodyTargetRoute> Routes = new(new Dictionary<BodyTargetKind, BodyTargetRoute>
    {
        { BodyTargetKind.NamedBody, new(Named: true, Classes: false, AdmittedByContactTrigger: true) },
        { BodyTargetKind.AllDynamic, new(Named: false, Classes: false, AdmittedByContactTrigger: true) },
        { BodyTargetKind.Classes, new(Named: false, Classes: true, AdmittedByContactTrigger: false) },
    });

    public static bool TryGet(BodyTargetKind kind, [MaybeNullWhen(false)] out BodyTargetRoute route) => Routes.TryGet(kind, out route);

    /// <summary>Whether <paramref name="kind"/> has a row and that row names one body.</summary>
    public static bool Named(BodyTargetKind kind) => TryGet(kind, out var route) && route.Named;
}

/// <summary>What one authored target selector resolves to: the body-target kind it selects.</summary>
public sealed record TargetSelectorRoute(BodyTargetKind Selects);

/// <summary>The target selector table: one row per <see cref="TargetSelectorKind"/>, read by the bundle's selector checks and the
/// compiler's target resolution.</summary>
public static class TargetSelectors
{
    private static readonly DenseRoutes<TargetSelectorKind, TargetSelectorRoute> Routes = new(
        new Dictionary<TargetSelectorKind, TargetSelectorRoute>
        {
            { TargetSelectorKind.AllDynamic, new(BodyTargetKind.AllDynamic) },
            { TargetSelectorKind.Classes, new(BodyTargetKind.Classes) },
            { TargetSelectorKind.Named, new(BodyTargetKind.NamedBody) },
        });

    public static bool TryGet(TargetSelectorKind kind, [MaybeNullWhen(false)] out TargetSelectorRoute route) =>
        Routes.TryGet(kind, out route);

    /// <summary>Whether <paramref name="kind"/> has a row and the kind it selects names one body, so the selector carries a name.</summary>
    public static bool NamesTarget(TargetSelectorKind kind) => TryGet(kind, out var route) && BodyTargets.Named(route.Selects);

    /// <summary>The one selector shape rule every declaration boundary applies: a defined kind; a non-blank name exactly when the kind
    /// names a body; and, exactly when the kind selects by class, a non-empty list of admitted, distinct class names.</summary>
    public static bool IsWellFormed(TargetSelector selector)
    {
        if (!TryGet(selector.Kind, out var route) || !BodyTargets.TryGet(route.Selects, out var target)) return false;
        var named = target.Named ? !string.IsNullOrWhiteSpace(selector.NamedTarget) : selector.NamedTarget is null;
        return named && (target.Classes ? WellFormedClasses(selector.Classes) : selector.Classes is null);
    }

    private static bool WellFormedClasses(IReadOnlyList<TargetClassId>? classes)
    {
        if (classes is null || classes.Count == 0) return false;
        var seen = new HashSet<string>(classes.Count, StringComparer.Ordinal);
        foreach (var name in classes)
            if (!name.IsValid || !seen.Add(name.Value)) return false;
        return true;
    }
}

/// <summary>What one mechanical value source is: how a value of that source evaluates (null when the value is malformed or its parameter
/// is unresolved), how a product operand of that source evaluates (null for a source that cannot be an operand), whether it reads its
/// constant, and the sign with which it reads a parameter (0 for none). A plain source, admitted where neither a sign nor a product
/// applies, is exactly one that can be a product operand.</summary>
public sealed record MechanicalValueSourceRoute(Func<MechanicalValue, IReadOnlyDictionary<string, float>, float?> Evaluate,
    Func<MechanicalOperand, IReadOnlyDictionary<string, float>, float?>? Operand, bool ReadsConstant, int ParameterSign)
{
    /// <summary>Whether the source is a plain scalar: a constant or an unsigned parameter.</summary>
    public bool Plain => Operand is not null;
}

/// <summary>The mechanical value source table: one row per <see cref="MechanicalValueSource"/>, read by evaluation and by every bundle
/// reader of a declared mechanical value.</summary>
public static class MechanicalValueSources
{
    private static readonly FrozenDictionary<MechanicalValueSource, MechanicalValueSourceRoute> Routes =
        new Dictionary<MechanicalValueSource, MechanicalValueSourceRoute>
        {
            {
                MechanicalValueSource.Constant, new(
                    static (value, _) => value.Product is null && value.Parameter is null && float.IsFinite(value.Constant) ? value.Constant : null,
                    static (operand, _) => operand.Parameter is null ? operand.Constant : null, ReadsConstant: true, ParameterSign: 0)
            },
            {
                MechanicalValueSource.Parameter, new(
                    static (value, parameters) => value.Product is null && value.Constant == 0f && value.Parameter is { } key &&
                        parameters.TryGetValue(key, out var found) && float.IsFinite(found) ? found : null,
                    static (operand, parameters) => operand.Constant == 0f && operand.Parameter is { } key &&
                        parameters.TryGetValue(key, out var found) ? found : null, ReadsConstant: false, ParameterSign: 1)
            },
            {
                MechanicalValueSource.Product, new(
                    static (value, parameters) => value.Constant == 0f && value.Parameter is null && value.Product is { } product
                        ? product.Evaluate(parameters) : null,
                    Operand: null, ReadsConstant: false, ParameterSign: 0)
            },
            {
                MechanicalValueSource.NegatedParameter, new(
                    static (value, parameters) => value.Product is null && value.Constant == 0f && value.Parameter is { } key &&
                        parameters.TryGetValue(key, out var found) && float.IsFinite(found) ? -found : null,
                    Operand: null, ReadsConstant: false, ParameterSign: -1)
            },
        }.ToFrozenDictionary();

    public static bool TryGet(MechanicalValueSource source, [MaybeNullWhen(false)] out MechanicalValueSourceRoute route) =>
        Routes.TryGetValue(source, out route);

    /// <summary>Whether <paramref name="source"/> has a row and that row reads its constant.</summary>
    public static bool ReadsConstant(MechanicalValueSource source) => TryGet(source, out var route) && route.ReadsConstant;

    /// <summary>Whether <paramref name="source"/> has a row and that row reads a parameter, with either sign.</summary>
    public static bool ReadsParameter(MechanicalValueSource source) => TryGet(source, out var route) && route.ParameterSign != 0;

    /// <summary>Whether <paramref name="source"/> has a row and that row reads a parameter as a plain scalar (unsigned, not a product).</summary>
    public static bool ReadsPlainParameter(MechanicalValueSource source) =>
        TryGet(source, out var route) && route.Plain && route.ParameterSign != 0;

    /// <summary>Whether <paramref name="value"/> reads parameter <paramref name="key"/> as a plain scalar.</summary>
    public static bool ReadsPlainParameter(MechanicalValue value, string key) => ReadsPlainParameter(value.Source) && value.Parameter == key;

    /// <summary>Whether <paramref name="source"/> has a row and that row is a plain scalar.</summary>
    public static bool Plain(MechanicalValueSource source) => TryGet(source, out var route) && route.Plain;
}
