using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>Machines of anchors, pulleys and Weights on one rope, placed by their eyes. Every place is given from the centre of the first
/// wheel, in the depth of its groove.</summary>
internal static class WheelRopes
{
    /// <summary>The Pulley's radius at which its rope lies.</summary>
    public const float Radius = .4f;
    public const float Gravity = 9.81f;
    private static readonly PortId Tie = new("Tie");

    /// <summary>6 m above the bench, so that nothing here touches it.</summary>
    public static readonly Vector3 Wheel = new(0, WorkshopConstruction.WorkbenchSurface.Value + 6f, 0);

    public static WorkshopGenericInstance Anchor(ulong body, Vector3 eye)
    {
        WorkshopGenericInstance Placed(Vector3 at) => WorkshopInput.Generic(RuntimeTestServices.Bundle, new("rope_anchor"), new(body), at.X, at.Y, at.Z, 0, 0, 0, 1);
        return Placed(Wheel + eye - DeclaredPorts.Current.LocalPosition(Placed(default), Tie));
    }
    public static WorkshopGenericInstance Weight(ulong body, Vector3 eye, float mass)
    {
        var at = Wheel + eye - DeclaredPorts.Current.LocalPosition(WeightTests.Placed(body, 0, 0, 0, mass), Tie);
        return WeightTests.Placed(body, at.X, at.Y, at.Z, mass);
    }
    /// <summary>A pulley that the rope is laid over, or under if it stands upside down.</summary>
    public static WorkshopGenericInstance Pulley(ulong body, Vector3 centre, bool upsideDown = false)
    {
        var at = Wheel + centre;
        return WorkshopInput.Generic(RuntimeTestServices.Bundle, new("pulley"), new(body), at.X, at.Y, at.Z, 0, 0, upsideDown ? 1 : 0, upsideDown ? 0 : 1);
    }

    /// <summary>One rope through the parts in their order, as short as fits.</summary>
    public static WorkshopConstruction Roped(params WorkshopGenericInstance[] parts)
    {
        var links = parts.Zip(parts.Skip(1), (from, to) =>
            new WorkshopConnection(from.Id, Tie, to.Id, Tie, WorkshopConnectionDomain.Rope, 1f)).ToArray();
        var machine = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(),
            new WorkshopInstances(parts.Cast<IWorkshopInstance>().ToArray()), Connections: new(links));
        var route = Assert.Single(RopeTopology.Compile(links, end =>
            DeclaredPorts.Current.Attachment(parts.Single(part => part.Id == end.Body).PartId, end.Socket)));
        var ways = RopeSections.Ways(RuntimeTestServices.Core.Geometry, machine, route);
        return machine with { Connections = new(route.Spans.Select((span, leg) => span with { RopeLength = ways[leg] }).ToArray()) };
    }

    public static Vector3 LastEye(WorkshopRead read) => read.Presentation.Ropes[^1].AttachmentB - Wheel;

    public static Vector3 Velocity(WorkshopRead read, WorkshopGenericInstance weight)
    {
        var velocity = Body(read, weight).Body.Velocity;
        return new(velocity.X, velocity.Y, velocity.Z);
    }

    /// <summary>The height of a Weight's centre of mass and that of its motion, in metres: what it has to spend.</summary>
    public static float Worth(WorkshopRead read, WorkshopGenericInstance weight)
    {
        var body = Body(read, weight);
        var centre = (body.Body.Cell.Y + body.Body.Local.Y) / 16f + Vector3.Transform(
            new Vector3(body.LocalCentreOfMass.X, body.LocalCentreOfMass.Y, body.LocalCentreOfMass.Z),
            new Quaternion(body.Rotation.X, body.Rotation.Y, body.Rotation.Z, body.Rotation.W)).Y;
        return centre + Velocity(read, weight).LengthSquared() / (2f * Gravity);
    }

    private static PhysicsBodyRead Body(WorkshopRead read, WorkshopGenericInstance weight)
    {
        Assert.True(read.Bodies.TryGet(weight.Id, out var body));
        return body;
    }

    /// <summary>What the Weights of a machine have to spend together, in joules above the bottom of the world.</summary>
    public static float Energy(WorkshopRead read, params (WorkshopGenericInstance Weight, float Mass)[] weights) =>
        weights.Sum(item => item.Mass * Gravity * Worth(read, item.Weight));

    /// <summary>What the turning of these Weights is worth, in joules. A Weight that a rope swings about turns too, and gives that back.</summary>
    public static Func<WorkshopRead, float> Spin(WorkshopConstruction machine, params WorkshopGenericInstance[] weights)
    {
        var bodies = CompiledSceneFixture.Compile(machine).Physics.Bodies.ToArray();
        var turned = weights.Select(weight => (Weight: weight, Mass: bodies.Single(body => body.Id == weight.Id).MassProperties)).ToArray();
        return read => turned.Sum(item =>
        {
            var (mass, body) = (item.Mass, Body(read, item.Weight));
            var frame = new Quaternion(body.Rotation.X, body.Rotation.Y, body.Rotation.Z, body.Rotation.W) *
                new Quaternion(mass.PrincipalFrame.X, mass.PrincipalFrame.Y, mass.PrincipalFrame.Z, mass.PrincipalFrame.W);
            var turning = Vector3.Transform(new Vector3(body.AngularVelocity.X, body.AngularVelocity.Y, body.AngularVelocity.Z), Quaternion.Conjugate(frame));
            return (mass.X.Moment * turning.X * turning.X + mass.Y.Moment * turning.Y * turning.Y + mass.Z.Moment * turning.Z * turning.Z) / 2f;
        });
    }

    /// <summary>Where the middle of the rope's arc on a wheel lies, as a direction from the wheel's centre.</summary>
    public static Vector3 Side(RopeLay lay) => Vector3.Normalize(
        Vector3.Transform(lay.End - lay.Centre, Quaternion.CreateFromAxisAngle(lay.Axis, lay.Sweep / 2f)));
}
