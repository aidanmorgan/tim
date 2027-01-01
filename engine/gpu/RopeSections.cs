using System;
using System.Linq;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Gpu;

/// <summary>How long the way of a rope is while its parts stand where they are placed. It is the path that is solved
/// (<see cref="ICoreGeometry.EvaluateRopeRoute"/>): straight between the wheels and along the arc on each.</summary>
public static class RopeSections
{
    /// <summary>The way of each leg of a rope in metres, in the order of its spans; together they are the way of the rope. The arc on a
    /// guide belongs half to the leg on each side of it. A rope that ends at a guide goes straight to its socket.</summary>
    public static float[] Ways(ICoreGeometry geometry, WorkshopConstruction construction, RopeTopology.Route route)
    {
        var instances = construction.Instances;
        var guides = route.Attachments[1..^1].Select(end =>
        {
            var part = Part(instances, end);
            var port = DeclaredPorts.Current.Of(part.PartId).ToArray().Single(port => port.Id == end.Socket);
            var (body, socket) = Start(part, port.Id);
            return (Guide: new RouteGuide(body.Position + Vector3.Transform(port.GuideOffset, body.Orientation), port.GuideRadius, port.GuideGroove.Turned(body.Orientation)),
                Mark: Vector3.Transform(socket - port.GuideOffset, body.Orientation));
        }).ToArray();
        var (from, to) = (Point(instances, route.Attachments[0]), Point(instances, route.Attachments[^1]));
        var laid = geometry.EvaluateRopeRoute(from, to, [.. guides.Select(guide => guide.Guide)], [.. guides.Select(guide => guide.Mark)],
            route.Complete ? new(Falls(construction, route.Attachments[0]), Falls(construction, route.Attachments[^1])) : default);
        var legs = laid.Legs.Span;
        var arcs = laid.Arcs.Span;
        var ways = new float[route.Spans.Length];
        for (var i = 0; i < ways.Length; i++)
            ways[i] = legs[i] + .5f * ((i == 0 ? 0f : arcs[i - 1].Length) + (i == arcs.Length ? 0f : arcs[i].Length));
        return ways;
    }

    private static bool Falls(WorkshopConstruction construction, RopeTopology.Endpoint end)
    {
        var part = Part(construction.Instances, end);
        if (DeclaredPhysics.Of(part.PartId).Mechanical is not { KinematicMode: KinematicMode.Dynamic } mechanical) return false;
        var values = DeclaredPhysics.Parameters(part).ToDictionary(pair => new ParameterId(pair.Key), pair => pair.Value);
        var air = AtmosphereBoundary.For(construction.Atmosphere).RelativePressure;
        return FallingEnds.Falls(mechanical.MassFrame.Gravity.Evaluate(values).Y,
            mechanical.AmbientLoads.Where(load => load.Body.Value == 0).Sum(load => load.Acceleration.Evaluate(values).Y * air));
    }

    /// <summary>The length of each leg as the machine starts. A rope between two ends is never shorter than its way: where the stored
    /// lengths are together shorter, each leg gets its way, within the limits of a leg. What is stored does not change. A rope with an
    /// open end holds nothing and keeps its lengths.</summary>
    internal static float[] StartLengths(ICoreGeometry geometry, WorkshopConstruction construction, RopeTopology.Route route)
    {
        var stored = route.Spans.Select(span => span.RopeLength!.Value).ToArray();
        if (!route.Complete) return stored;
        var ways = AsShortAsFits(geometry, construction, route);
        return stored.Sum() < ways.Sum() ? ways : stored;
    }

    /// <summary>The way of each leg within the limits of a leg: the shortest lengths that this rope can have.</summary>
    internal static float[] AsShortAsFits(ICoreGeometry geometry, WorkshopConstruction construction, RopeTopology.Route route) =>
        [.. Ways(geometry, construction, route).Select(way => Math.Clamp(way, RopeTopology.Admission.Shortest, RopeTopology.Admission.Longest))];

    /// <summary>A rope of one leg on its own, as long as its way, which is straight: no wheel lies between its two points. It says nothing
    /// of whether the rope fits.</summary>
    public static WorkshopConnection Leg(WorkshopInstances instances, WorkshopConnection ends)
    {
        void Require(GpuBodyId owner, PortId socket)
        {
            if (instances.SingleOrDefault(part => part.Id == owner) is not WorkshopGenericInstance instance)
                throw new WorkshopEditRejectedException(WorkshopEditRejection.MalformedConnection, "Absent rope endpoint.");
            if (!DeclaredPorts.Current.Has(instance.PartId, socket, WorkshopConnectionDomain.Rope, WorkshopPortDirection.Bidirectional))
                throw new WorkshopEditRejectedException(WorkshopEditRejection.MalformedConnection, "Absent or incompatible rope socket.");
        }
        Require(ends.Source, ends.Output);
        Require(ends.Target, ends.Input);
        return ends with { RopeLength = Vector3.Distance(Point(instances, new(ends.Source, ends.Output)), Point(instances, new(ends.Target, ends.Input))) };
    }

    private static WorkshopGenericInstance Part(WorkshopInstances instances, RopeTopology.Endpoint end) =>
        (WorkshopGenericInstance)instances.Single(part => part.Id == end.Body);

    private static Vector3 Point(WorkshopInstances instances, RopeTopology.Endpoint end)
    {
        var (body, local) = Start(Part(instances, end), end.Socket);
        return body.Position + Vector3.Transform(local, body.Orientation);
    }

    /// <summary>The body that carries a socket as the machine starts, and the socket in its frame. A jointed body starts where the
    /// compiled scene puts it: at its joint.</summary>
    private static (WorkshopPhysicsCompiler.InitialPose Body, Vector3 Local) Start(WorkshopGenericInstance part, PortId socket)
    {
        var (body, local) = DeclaredPorts.Current.Anchor(part, socket);
        var entry = DeclaredPhysics.Of(part.PartId);
        var parameters = DeclaredPhysics.Parameters(part);
        return (WorkshopPhysicsCompiler.AssembleInitialBodies(new(part.Cell, part.Local, part.Rotation),
            parameters, entry.Mechanical?.Sliders ?? [], GeometryPositions.Hinges(entry, parameters)).Slots[body.Value], local);
    }
}
