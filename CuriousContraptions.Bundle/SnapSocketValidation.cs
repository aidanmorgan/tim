using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Bundle;

/// <summary>The admission rules of the snap-socket and immersed-port capabilities (ENGINE-CAPABILITY-INSTANCES D15), each independent of
/// the other: an entry without a capability is valid. Snap sockets are 1–8, outlets included, with distinct valid ids, a defined kind, a
/// positive capture distance and a capture angle in (0, π/2]; immersed ports are one or more distinct valid ids. Every declared socket
/// and port has exactly one baked locator and every locator names a declaration; a locator's pose is finite with a unit rotation and a
/// socket's bore is positive; a binding names a declared socket, an <c>Offset*</c> component and a declared Real parameter, and is
/// finite over that parameter's range.</summary>
internal static class SnapSocketValidation
{
    public const int MaximumSockets = 8;

    public static IReadOnlyList<BundleError> Validate(BundleEntry entry)
    {
        var errors = new List<BundleError>();
        if (entry.SnapSockets is { } sockets) Sockets(entry, sockets, entry.Metadata.Id + ".SnapSockets", errors);
        if (entry.ImmersedPorts is { } ports) ImmersedPorts(ports, entry.Metadata.Id + ".ImmersedPorts", errors);
        return errors;
    }

    private static void Sockets(BundleEntry entry, SnapSocketPayload payload, string path, List<BundleError> errors)
    {
        if (payload.Sockets is null || payload.Bindings is null || payload.SocketLocators is null)
        {
            errors.Add(new(BundleErrorCode.DeclarationCount, path));
            return;
        }
        if (payload.Sockets.Count is 0 or > MaximumSockets) errors.Add(new(BundleErrorCode.DeclarationCount, path + ".Sockets"));
        var sockets = Ids(payload.Sockets.Select(socket => socket.Id), id => LocalSnapSocketId.IsValid(id.Value), path + ".Sockets.Id", errors);
        foreach (var socket in payload.Sockets) Capture(socket, path + ".Sockets", errors);
        Locators(sockets, payload.SocketLocators.Select(row => (row.Id, row.Position, row.Rotation)), id => id.Value,
            path + ".SocketLocators.", errors);
        foreach (var locator in payload.SocketLocators) Positive(locator.BoreRadius, path + ".SocketLocators." + locator.Id.Value + ".BoreRadius", errors);
        Bindings(entry, payload.Bindings, sockets, path + ".Bindings", errors);
    }

    private static void ImmersedPorts(ImmersedPortPayload payload, string path, List<BundleError> errors)
    {
        if (payload.Ports is null || payload.Locators is null)
        {
            errors.Add(new(BundleErrorCode.DeclarationCount, path));
            return;
        }
        if (payload.Ports.Count == 0) errors.Add(new(BundleErrorCode.DeclarationCount, path + ".Ports"));
        var ports = Ids(payload.Ports, id => LocalImmersedPortId.IsValid(id.Value), path + ".Ports", errors);
        Locators(ports, payload.Locators.Select(row => (row.Id, row.Position, row.Rotation)), id => id.Value, path + ".Locators.", errors);
    }

    /// <summary>The distinct valid ids of a declared list, after refusing an id that cannot be a locator suffix or is stated twice.</summary>
    private static HashSet<TId> Ids<TId>(IEnumerable<TId> declared, Func<TId, bool> valid, string path, List<BundleError> errors)
        where TId : struct
    {
        var ids = new HashSet<TId>();
        foreach (var id in declared)
        {
            if (!valid(id)) errors.Add(new(BundleErrorCode.OutOfRange, path));
            else if (!ids.Add(id)) errors.Add(new(BundleErrorCode.DuplicateId, path));
        }
        return ids;
    }

    private static void Capture(SnapSocketDescriptor socket, string path, List<BundleError> errors)
    {
        if (!ClosedSet.IsDefined(socket.Kind)) errors.Add(new(BundleErrorCode.UndefinedEnum, path + ".Kind"));
        Positive(socket.CaptureDistance, path + ".CaptureDistance", errors);
        Positive(socket.CaptureAngle, path + ".CaptureAngle", errors);
        if (float.IsFinite(socket.CaptureAngle) && socket.CaptureAngle > MathF.PI / 2f)
            errors.Add(new(BundleErrorCode.OutOfRange, path + ".CaptureAngle"));
    }

    /// <summary>One locator per declared id and none besides, each with a finite pose and a unit rotation.</summary>
    private static void Locators<TId>(HashSet<TId> declared, IEnumerable<(TId Id, Vector3 Position, Quaternion Rotation)> locators,
        Func<TId, string> name, string path, List<BundleError> errors) where TId : struct
    {
        var located = new HashSet<TId>();
        foreach (var (id, position, rotation) in locators)
        {
            if (!declared.Contains(id) || !located.Add(id)) errors.Add(new(BundleErrorCode.UndeclaredPortLocator, path + name(id)));
            if (!Finite(position) || !float.IsFinite(rotation.LengthSquared())) errors.Add(new(BundleErrorCode.NonFinite, path + name(id)));
            else if (MathF.Abs(rotation.LengthSquared() - 1f) > 1e-5f) errors.Add(new(BundleErrorCode.OutOfRange, path + name(id)));
        }
        foreach (var id in declared)
            if (!located.Contains(id)) errors.Add(new(BundleErrorCode.MissingPortLocator, path + name(id)));
    }

    private static void Bindings(BundleEntry entry, IReadOnlyList<SocketParameterBinding> bindings, HashSet<LocalSnapSocketId> sockets,
        string path, List<BundleError> errors)
    {
        var targets = new HashSet<(LocalSnapSocketId, GeometryComponent)>();
        foreach (var binding in bindings)
        {
            if (!ClosedSet.IsDefined(binding.Component)) errors.Add(new(BundleErrorCode.UndefinedEnum, path + ".Component"));
            else if (binding.Component is not (GeometryComponent.OffsetX or GeometryComponent.OffsetY or GeometryComponent.OffsetZ))
                errors.Add(new(BundleErrorCode.SocketBindingComponentNotOffset, path + ".Component"));
            if (!sockets.Contains(binding.Socket)) errors.Add(new(BundleErrorCode.UnresolvedReference, path + ".Socket"));
            if (!targets.Add((binding.Socket, binding.Component))) errors.Add(new(BundleErrorCode.OutOfRange, path + ".DuplicateTarget"));
            var parameter = entry.Metadata.Parameters.FirstOrDefault(p => p.Key == binding.Parameter && p.Kind == ParameterKind.Real);
            if (parameter.Key is null) errors.Add(new(BundleErrorCode.UnresolvedReference, path + ".Parameter"));
            else if (!float.IsFinite(parameter.Minimum * binding.Multiplier + binding.Offset) ||
                !float.IsFinite(parameter.Maximum * binding.Multiplier + binding.Offset))
                errors.Add(new(BundleErrorCode.NonFinite, path));
        }
    }

    private static void Positive(float value, string path, List<BundleError> errors)
    {
        if (!float.IsFinite(value)) errors.Add(new(BundleErrorCode.NonFinite, path));
        else if (value <= 0f) errors.Add(new(BundleErrorCode.OutOfRange, path));
    }

    private static bool Finite(Vector3 value) => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
