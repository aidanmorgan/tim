using System.Collections.Generic;
using System.Linq;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

internal static class MechanicalLinkCompiler
{
    /// <summary>The connections that are drawn as links, in the order of their targets.</summary>
    public static IEnumerable<WorkshopConnection> DrawnLinks(WorkshopConstruction construction)
    {
        var parts = construction.Instances.ToDictionary(part => part.Id, part => part.PartId);
        return construction.Connections.Where(link => link.Domain == WorkshopConnectionDomain.Mechanical && HasRim(link.Source, link.Output) && HasRim(link.Target, link.Input));

        bool HasRim(GpuBodyId owner, PortId id) => PortOf(parts[owner], id).MechanicalRim is not null;
    }

    private static WorkshopPort PortOf(PartId part, PortId id) => DeclaredPorts.Current.Of(part).ToArray().Single(port => port.Id == id);

    public static IReadOnlyList<CompiledMechanicalLink> Compile(WorkshopConstruction construction, IPhysicsSceneDeclaration physics)
    {
        var links = new List<CompiledMechanicalLink>();
        foreach (var link in DrawnLinks(construction))
            links.Add(new(new(MechanicalLinkGeometry.TargetBase + (ulong)links.Count), Resolve(link.Source, link.Output), Resolve(link.Target, link.Input)));
        return links;

        CompiledMechanicalRim Resolve(GpuBodyId owner, PortId id)
        {
            var part = construction.Instances.Single(instance => instance.Id == owner);
            var parameters = DeclaredPhysics.Parameters(part);
            var port = PortOf(part.PartId, id);
            var rim = port.MechanicalRim!.Value;
            var joint = construction.Instances.Identities[owner].Hinges[port.Coordinate!.Value.Index].Joint;
            var support = physics.Revolutes.ToArray().Single(row => row.Id == joint).BodyA;
            return new(construction.Instances.Identities.Body(owner, rim.Support), joint, support,
                GeometryPositions.Resolve(DeclaredPhysics.Of(part.PartId).GeometryBindings, GeometryTarget.ForRim(id), rim.Centre,
                    key => parameters[key.Value]), rim.Frame, rim.Radius, rim.AnglePerCoordinate);
        }
    }
}
