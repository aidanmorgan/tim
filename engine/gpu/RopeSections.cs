using System.Linq;
using System.Numerics;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>How long the way of a rope is while its parts stand where they are placed. It is the path that is drawn and solved
/// (<see cref="RopeGeometry.EvaluateRoute"/>): straight between the wheels and along the arc on each.</summary>
public static class RopeSections
{
    /// <summary>The way of each leg of a rope in metres, in the order of its spans; together they are the way of the rope. The arc on a
    /// guide belongs half to the leg on each side of it. A rope that ends at a guide goes straight to its socket.</summary>
    public static float[] Ways(WorkshopInstances instances, RopeTopology.Route route)
    {
        WorkshopGenericInstance Part(RopeTopology.Endpoint point) => (WorkshopGenericInstance)instances.Single(part => part.Id == point.Body);
        Vector3 Point(RopeTopology.Endpoint point)
        {
            var (body, local) = Start(Part(point), point.Socket);
            return body.Position + Vector3.Transform(local, body.Orientation);
        }

        var workspace = new RopeRouteWorkspace();
        var guides = workspace.PrepareGuides(route.Spans.Length - 1);
        for (var i = 0; i < guides.Length; i++)
        {
            var part = Part(route.Attachments[i + 1]);
            var port = DeclaredPorts.Current.Of(part.PartId).ToArray().Single(port => port.Id == route.Attachments[i + 1].Socket);
            var (body, _) = Start(part, port.Id);
            guides[i] = new(body.Position, body.Orientation, port.GuideRadius, port.GuideOffset);
        }
        var (from, to) = (Point(route.Attachments[0]), Point(route.Attachments[^1]));
        var arcs = RopeGeometry.EvaluateRoute(from, to, guides, workspace).Arcs.Span;
        var ways = new float[route.Spans.Length];
        for (var i = 0; i < ways.Length; i++)
        {
            var (begin, before) = i == 0 ? (from, 0f) : (arcs[i - 1].Exit, arcs[i - 1].Length);
            var (end, after) = i == arcs.Length ? (to, 0f) : (arcs[i].Entry, arcs[i].Length);
            ways[i] = Vector3.Distance(begin, end) + .5f * (before + after);
        }
        return ways;
    }

    /// <summary>A rope of one leg between two points, as long as its way. It says nothing of whether the rope fits.</summary>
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
        return ends with { RopeLength = Ways(instances, new([new(ends.Source, ends.Output), new(ends.Target, ends.Input)], [ends], Complete: false))[0] };
    }

    /// <summary>The body that carries a socket as the machine starts, and the socket in its frame. A jointed body starts where the
    /// compiled scene puts it: at its joint.</summary>
    private static (WorkshopPhysicsCompiler.InitialPose Body, Vector3 Local) Start(WorkshopGenericInstance part, PortId socket)
    {
        var (body, local) = DeclaredPorts.Current.Anchor(part, socket);
        var mechanical = DeclaredPhysics.Of(part.PartId).Mechanical;
        return (WorkshopPhysicsCompiler.AssembleInitialBodies(new(part.Cell, part.Local, part.Rotation),
            DeclaredPhysics.Parameters(part), mechanical?.Sliders ?? [], mechanical?.Hinges ?? []).Slots[body.Value], local);
    }
}
