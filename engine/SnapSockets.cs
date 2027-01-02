using System;
using System.Collections.Generic;
using CuriousContraptions.Gpu;
using CuriousContraptions.Abstractions;
using Godot;

namespace CuriousContraptions;

/// <summary>The part being placed or moved. `Body` is its identity: a moved part's own committed pose is excluded from the query.
/// Parameters carry the complete declared values used to evaluate the moving sockets.</summary>
public readonly record struct SnapMover(PartId Part, GpuBodyId Body, bool Locked, InstanceParameterCollection? Parameters = null);

/// <summary>A proposed join: the mover's `MoverSocket` meets the target's `TargetSocket` at `Joint` (the target socket, facing `Axis`,
/// of bore radius `Bore`) when the mover takes the pose `Position` / `Rotation`.</summary>
public readonly record struct SnapJoin(GpuBodyId TargetBody, LocalSnapSocketId TargetSocket, LocalSnapSocketId MoverSocket,
    Vector3 Position, Quaternion Rotation, Vector3 Joint, Vector3 Axis, float Bore);

/// <summary>Snap-socket joining (ENGINE-CAPABILITY-INSTANCES D15), a pure main-thread query (never a worker, never a command). Sockets
/// are package data: each declared socket's kind and capture, and its `Loc_Socket_&lt;Id&gt;` locator's position, outward local +X and
/// bore. Two joinable sockets with compatible bores join within the smaller of their capture distances and the smaller of their capture
/// angles; an outlet never joins. The query creates no network edge and mutates nothing.</summary>
public static class SnapSockets
{
    /// <summary>A socket is occupied when another part's joinable socket meets it within 1e-4 m, facing opposite; an outlet never occupies.</summary>
    public const float JoinedDistance = 1e-4f;
    public const float JoinedDot = -.9999f;

    private readonly record struct WorldSocket(LocalSnapSocketId Id, Vector3 Position, Vector3 Outward, float Bore, float Capture,
        float Angle);

    private readonly record struct Candidate(float Distance, float Angle, GpuBodyId Target, LocalSnapSocketId TargetSocket,
        LocalSnapSocketId MoverSocket, Vector3 TargetPosition, Vector3 TargetOutward, float Bore, Vector3 MoverOutward, Vector3 MoverLocal);

    public static SnapJoin? Find(IReadOnlyDictionary<PartId, PartDefinition> definitions, IReadOnlyList<IWorkshopInstance> placed,
        SnapMover mover, Vector3 position, Quaternion rotation)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        ArgumentNullException.ThrowIfNull(placed);
        if (mover.Locked || !definitions.TryGetValue(mover.Part, out var moverDefinition)) return null;
        var moverSockets = Joinable(moverDefinition, mover.Parameters);
        if (moverSockets.Count == 0) return null;
        rotation = rotation.Normalized();

        // Every other placed part's joinable sockets in world space; the mover's own committed pose takes no part.
        var others = new List<(GpuBodyId Body, WorldSocket Socket)>(16);
        foreach (var instance in placed)
        {
            if (instance.Id == mover.Body) continue;
            foreach (var socket in InTheWorld(definitions, instance)) others.Add((instance.Id, socket));
        }

        Candidate? best = null;
        foreach (var (body, target) in others)
        {
            if (Occupied(others, body, target)) continue;
            foreach (var socket in moverSockets)
            {
                if (!PhysicalTolerance.CompatibleBoreRadii(socket.BoreRadius, target.Bore)) continue;
                var moverLocal = Local(socket);
                var moverAt = position + rotation * moverLocal;
                var moverOutward = Outward(rotation * Turn(socket));
                var distance = moverAt.DistanceTo(target.Position);
                var angle = moverOutward.AngleTo(-target.Outward);
                // A pair captures within the smaller of its two captures (D15).
                if (distance > MathF.Min(socket.CaptureDistance, target.Capture) || angle > MathF.Min(socket.CaptureAngle, target.Angle))
                    continue;
                var candidate = new Candidate(distance, angle, body, target.Id, socket.Id, target.Position, target.Outward,
                    target.Bore, moverOutward, moverLocal);
                if (best is not { } current || Precedes(candidate, current)) best = candidate;
            }
        }
        if (best is not { } chosen) return null;

        // The shortest arc turns the mover's socket to face the target's: it removes only the misalignment and keeps the roll.
        var aligned = (new Quaternion(chosen.MoverOutward, -chosen.TargetOutward) * rotation).Normalized();
        return new(chosen.Target, chosen.TargetSocket, chosen.MoverSocket, chosen.TargetPosition - aligned * chosen.MoverLocal, aligned,
            chosen.TargetPosition, chosen.TargetOutward, chosen.Bore);
    }

    /// <summary>Whether two placed parts are joined: a joinable socket of one meets one of the other that it fits.</summary>
    public static bool AreJoined(IReadOnlyDictionary<PartId, PartDefinition> definitions, IWorkshopInstance one, IWorkshopInstance other)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        ArgumentNullException.ThrowIfNull(one);
        ArgumentNullException.ThrowIfNull(other);
        var theirs = InTheWorld(definitions, other);
        return InTheWorld(definitions, one).Exists(socket =>
            theirs.Exists(met => Meets(socket, met) && PhysicalTolerance.CompatibleBoreRadii(socket.Bore, met.Bore)));
    }

    /// <summary>The joinable sockets of a placed part, where they are in the world.</summary>
    private static List<WorldSocket> InTheWorld(IReadOnlyDictionary<PartId, PartDefinition> definitions, IWorkshopInstance instance)
    {
        if (!definitions.TryGetValue(instance.PartId, out var definition)) return [];
        var (at, turn) = Pose(instance);
        return Joinable(definition, ((WorkshopGenericInstance)instance).Parameters).ConvertAll(socket => new WorldSocket(socket.Id,
            at + turn * Local(socket), Outward(turn * Turn(socket)), socket.BoreRadius, socket.CaptureDistance, socket.CaptureAngle));
    }

    private static bool Meets(WorldSocket one, WorldSocket other) =>
        one.Position.DistanceTo(other.Position) <= JoinedDistance && one.Outward.Dot(other.Outward) < JoinedDot;

    private static bool Occupied(List<(GpuBodyId Body, WorldSocket Socket)> sockets, GpuBodyId owner, WorldSocket socket)
    {
        foreach (var (body, other) in sockets)
            if (body != owner && Meets(other, socket)) return true;
        return false;
    }

    /// <summary>The nearest wins, then the smaller angle, then the lower part id, then the ordinally lower target socket id, then the
    /// ordinally lower mover socket id: a tie is decided by declared ids, never by list order.</summary>
    private static bool Precedes(Candidate a, Candidate b) =>
        a.Distance != b.Distance ? a.Distance < b.Distance
        : a.Angle != b.Angle ? a.Angle < b.Angle
        : a.Target != b.Target ? a.Target.Value < b.Target.Value
        : a.TargetSocket != b.TargetSocket ? string.CompareOrdinal(a.TargetSocket.Value, b.TargetSocket.Value) < 0
        : string.CompareOrdinal(a.MoverSocket.Value, b.MoverSocket.Value) < 0;

    private static List<SnapSocket> Joinable(PartDefinition definition, InstanceParameterCollection? parameters)
    {
        var sockets = new List<SnapSocket>(4);
        foreach (var socket in definition.Sockets(parameters))
            if (socket.Kind == SnapSocketKind.Joinable) sockets.Add(socket);
        return sockets;
    }

    private static Vector3 Local(SnapSocket socket) => new(socket.Position.X, socket.Position.Y, socket.Position.Z);
    private static Quaternion Turn(SnapSocket socket) => new(socket.Rotation.X, socket.Rotation.Y, socket.Rotation.Z, socket.Rotation.W);
    private static Vector3 Outward(Quaternion rotation) => (rotation * Vector3.Right).Normalized();

    /// <summary>The committed pose of a placed part: (cell + local) / 16 and its canonical f32 rotation.</summary>
    internal static (Vector3 Position, Quaternion Rotation) Pose(IWorkshopInstance instance) =>
        (new((float)((instance.Cell.X + instance.Local.X) / 16), (float)((instance.Cell.Y + instance.Local.Y) / 16),
            (float)((instance.Cell.Z + instance.Local.Z) / 16)),
         new Quaternion(instance.Rotation.X, instance.Rotation.Y, instance.Rotation.Z, instance.Rotation.W).Normalized());
}
