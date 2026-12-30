using System;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;
using Xunit;

namespace CuriousContraptions.Tests;

public sealed partial class MechanicalLinkPresentationTests
{
    private static readonly PartId Motor = new("motor");
    private static readonly PartId Reverse = new("reverse_transmission");
    internal static WorkshopConstruction Construction(Quaternion q, Vector3 at, PartId? target = null) =>
        new(new(2), WorkshopCadenceSettings.Default(),
            new(PlacedParts.Battery(new(1), -8f, 4f, 0f),
                WorkshopInput.Generic(RuntimeTestServices.Bundle, Motor, new(2), -5f, 4f, 0f, 0f, 0f, 0f, 1f),
                WorkshopInput.Generic(RuntimeTestServices.Bundle, target ?? Reverse, new(3), at.X, at.Y, at.Z, q.X, q.Y, q.Z, q.W)),
            Connections: new(ReverseTransmissionTests.Power(2), ReverseTransmissionTests.Drive(2, 3)));

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task DeclaredRimsProduceClosedTangentRoutesAndCommittedMarkers(int placement)
    {
        var q = placement == 1 ? Quaternion.CreateFromYawPitchRoll(.4f, .7f, .3f) : Quaternion.Identity;
        // Case2 aligns the support centres along the source rim normal.
        var at = placement == 2 ? new Vector3(-4.64f, 4f, 3f) : new Vector3(0f, 4f, 0f);
        await using var h = await WorkshopIntegrationHarness.Running(Construction(q, at));
        await h.Advance(60);
        var geometry = Assert.Single(h.CommittedLinks());
        var link = Assert.Single(h.Simulation.Scene.MechanicalLinks);
        var a = new Vector3(-5f, 4f, .605f);
        var b = at + Vector3.Transform(new(-.36f, 0f, .39f), q);
        var towards = b - a; towards.Z = 0f;
        var u = towards.Length() > 0f ? Vector3.Normalize(towards) : Vector3.UnitX;
        var expectedStart = a + .3f * Vector3.Cross(Vector3.UnitZ, u);
        Assert.True(Vector3.Distance(expectedStart, geometry.Points[0]) <= .01f, "Strand must meet the declared visible rim.");
        Assert.True(Vector3.Distance(geometry.Points[0], geometry.Points[^1]) <= .01f);
        var distinct = geometry.Points.First(point => Vector3.Distance(point, geometry.Points[0]) > .01f);
        Assert.True(Vector3.Dot(distinct - geometry.Points[0], u) > 0f, "Connector must leave in the rim tangent direction.");
        Assert.All(geometry.Points, point => Assert.True(MechanicalRimDescriptor.Finite(point)));
        var normalB = Vector3.Transform(Vector3.UnitZ, q);
        var projectedB = a - b - normalB * Vector3.Dot(a - b, normalB);
        var radialB = projectedB.Length() > 0f ? Vector3.Normalize(projectedB) : Vector3.Transform(Vector3.UnitX, q);
        var transverseB = Vector3.Cross(normalB, radialB);
        var bm = b - .32f * transverseB; var bp = b + .32f * transverseB;
        var startWrap = Enumerable.Range(0, geometry.Points.Length).First(index => Vector3.Distance(geometry.Points[index], bm) <= .01f);
        var endWrap = Enumerable.Range(startWrap + 1, geometry.Points.Length - startWrap - 1)
            .First(index => Vector3.Distance(geometry.Points[index], bp) <= .01f);
        foreach (var point in geometry.Points.Skip(startWrap).Take(endWrap - startWrap + 1))
        {
            Assert.InRange(Vector3.Distance(point, b), .31f, .33f);
            Assert.InRange(Vector3.Dot(point - b, normalB), -.01f, .01f);
            Assert.True(Vector3.Dot(point - b, radialB) <= .01f, "The wrap follows the exposed outer semicircle.");
        }
        var coordinate = Assert.Single(h.Committed.Presentation.Actuators.ToArray(),
            row => row.Drive.RevoluteJoint == link.Source.Joint);
        Assert.True(MathF.Abs(coordinate.Coordinate) > .1f);
        Assert.True(Vector3.Distance(geometry.SourceMarker, geometry.Points[0]) > .01f, "Moving shaft must move its witness.");

        // The same committed read evaluated again: holding cannot integrate speed into invented travel.
        Assert.Equal(geometry.SourceMarker, Assert.Single(h.CommittedLinks()).SourceMarker);
        await h.Require(WorkshopCommandKind.Reset);
        var reset = Assert.Single(h.CommittedLinks());
        Assert.Equal(reset.Points[0], reset.SourceMarker);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RemovingCosmeticsKeepsTheSamePhysicalReversal(bool cosmetics)
    {
        await using var h = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        var template = TestBundle.Entry(Reverse);
        var entry = template with { Metadata = template.Metadata with { Id = "unfamiliar_reverse" } };
        if (!cosmetics) entry = entry with { Ports = entry.Ports.Select(port => port with { MechanicalRim = null }).ToArray() };
        using var declarations = DeclaredPhysics.Scoped([entry]);
        using var ports = DeclaredPorts.Scoped(ElementPortCatalogue.FromBundle(DeclaredPhysics.Entries.Values));
        await h.Require(WorkshopCommandKind.Construct, Construction(Quaternion.Identity, new(0f, 4f, 0f), new(entry.Metadata.Id)));
        await h.Run(); await h.Advance(120);
        var ids = h.Construction.Instances.Identities[new(3)];
        var input = Assert.Single(h.Committed.Presentation.Actuators.ToArray(), row => row.Drive.RevoluteJoint == ids.Hinges[0].Joint);
        var output = Assert.Single(h.Committed.Presentation.Actuators.ToArray(), row => row.Drive.RevoluteJoint == ids.Hinges[1].Joint);
        Assert.True(input.Speed < -.1f);
        Assert.True(output.Speed > .1f);
        Assert.InRange(input.Speed + output.Speed, -.05f, .05f);
        Assert.Equal(cosmetics ? 1 : 0, h.CommittedLinks().Count);
    }

    public enum InvalidRim { ZeroRadius, NonfiniteRadius, MissingSupport, InvalidFrame, WrongDomain }
    [Theory]
    [InlineData(InvalidRim.ZeroRadius)]
    [InlineData(InvalidRim.NonfiniteRadius)]
    [InlineData(InvalidRim.MissingSupport)]
    [InlineData(InvalidRim.InvalidFrame)]
    [InlineData(InvalidRim.WrongDomain)]
    public void InvalidOptionalMetadataIsRefused(InvalidRim defect)
    {
        var entry = TestBundle.Entry(Motor);
        var ports = entry.Ports.ToArray();
        var index = Array.FindIndex(ports, port => port.Id == new PortId("Drive"));
        var rim = ports[index].MechanicalRim!.Value;
        rim = defect switch
        {
            InvalidRim.ZeroRadius => rim with { Radius = 0f },
            InvalidRim.NonfiniteRadius => rim with { Radius = float.NaN },
            InvalidRim.MissingSupport => rim with { Support = new(99) },
            InvalidRim.InvalidFrame => rim with { Frame = default },
            InvalidRim.WrongDomain => rim,
            _ => throw new ArgumentOutOfRangeException(nameof(defect))
        };
        ports[index] = ports[index] with { MechanicalRim = rim };
        if (defect == InvalidRim.WrongDomain) ports[0] = ports[0] with { MechanicalRim = rim };
        var errors = BundleValidator.Validate([new("probe", entry with { Ports = ports })]);
        Assert.Contains(errors, error => error.Code == BundleErrorCode.OutOfRange);
    }

    public enum BadCompiledRim { ForeignSupport, MissingJoint, Radius, DuplicateTarget }
    [Theory]
    [InlineData(BadCompiledRim.ForeignSupport)]
    [InlineData(BadCompiledRim.MissingJoint)]
    [InlineData(BadCompiledRim.Radius)]
    [InlineData(BadCompiledRim.DuplicateTarget)]
    public async Task InvalidCompiledGeometryCannotReplaceTheInstalledScene(BadCompiledRim defect)
    {
        await using var h = await WorkshopIntegrationHarness.Running(Construction(Quaternion.Identity, new(0f, 4f, 0f)));
        await h.Advance(12);
        var installed = h.Simulation.Scene;
        var link = Assert.Single(installed.MechanicalLinks);
        var bad = defect switch
        {
            BadCompiledRim.ForeignSupport => link with { Source = link.Source with { Support = new(3) } },
            BadCompiledRim.MissingJoint => link with { Source = link.Source with { Joint = new(ulong.MaxValue) } },
            BadCompiledRim.Radius => link with { Source = link.Source with { Radius = 0f } },
            _ => link
        };
        Assert.Throws<ArgumentException>(() => new WorkshopCompiledScene(installed.Identity, installed.Revision,
            installed.Settings, installed.Physics, installed.Activation, installed.Presentation, installed.Owners,
            installed.RunControls, defect == BadCompiledRim.DuplicateTarget ? [link, bad] : [bad]));
        Assert.Same(installed, h.Simulation.Scene);
        await h.Advance(12);
        Assert.Contains(h.Committed.Presentation.Actuators.ToArray(), row => MathF.Abs(row.Speed) > .1f);
    }

}
