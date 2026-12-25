using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>The dashed outlines of the parts on the bench and on the walls, read from the lines that the page draws.</summary>
public sealed partial class PalettePlacementTests
{
    public enum ArtworkChange { Moved, Turned, Heavier, Reset }

    /// <summary>failure: the dashed outline on the bench stays where the part was, or keeps the size that it had. A heavier weight is
    /// larger, though the part declares no sizes.</summary>
    [Theory]
    [InlineData(ArtworkChange.Moved)]
    [InlineData(ArtworkChange.Turned)]
    [InlineData(ArtworkChange.Heavier)]
    [InlineData(ArtworkChange.Reset)]
    public void TheOutlineOnTheBenchFollowsItsPart(ArtworkChange change)
    {
        var (scene, _) = BenchScene(new PartId("ball"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(Cancel(scene));
            Install(scene, scene.World.Construction with
            {
                Instances = new(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("weight"), new(90), 0f, 3f, 0f, 0f, 0f, 0f, 1f))
            });
            Frame(scene);
            var weight = Assert.Single(scene.World.Parts);
            var before = OutlineOnTheBench(scene);

            switch (change)
            {
                case ArtworkChange.Moved: DragSelectedPreview(scene, weight, ActiveSelectedPreview.Slide); break;
                case ArtworkChange.Turned: DragSelectedPreview(scene, weight, ActiveSelectedPreview.GizmoRotate); break;
                case ArtworkChange.Heavier: Assert.Empty(Apply(scene, weight.AuthoredId, new([new(new("mass"), 8f)]))); break;
                case ArtworkChange.Reset: Phase(scene, WorkshopSimulationPhase.Running); Frame(scene); Phase(scene, WorkshopSimulationPhase.Building); break;
                default: throw new ArgumentOutOfRangeException(nameof(change));
            }
            Frame(scene);

            var outline = OutlineOnTheBench(scene);
            if (change != ArtworkChange.Reset) Assert.False(outline.IsEqualApprox(before), "the change does not change the outline");
            var artwork = Assert.IsType<Aabb>(PlacementShadows.ArtworkBounds(scene.World.Parts.Single()));
            Assert.True(outline.IsEqualApprox(new Rect2(artwork.Position.X, artwork.Position.Z, artwork.Size.X, artwork.Size.Z)),
                $"the outline is {outline}, the part {artwork}");
        }
        finally { Release(scene); }
        Assert.Empty(godot.Errors.Drain());
    }

    /// <summary>The ends of all dashes that the page draws around its parts.</summary>
    private static Vector3[] DashEnds(Workshop scene) => DashEnds(Assert.Single(Descendants<PlacementShadows>(scene)));

    internal static Vector3[] DashEnds(PlacementShadows shadows) => shadows.IsVisibleInTree()
        ? [.. shadows.GetChildren().OfType<MeshInstance3D>().Where(lines => lines.IsVisibleInTree() && lines.Mesh.GetSurfaceCount() > 0)
            .SelectMany(lines => lines.Mesh.SurfaceGetArrays(0)[(int)Mesh.ArrayType.Vertex].AsVector3Array())] : [];

    private static Rect2 OutlineOnTheBench(Workshop scene)
    {
        var bench = PlacementShadows.Project(Vector3.Zero, 0).Y;
        var ends = DashEnds(scene).Where(end => Mathf.IsEqualApprox(end.Y, bench)).Select(end => new Vector2(end.X, end.Z)).ToArray();
        Assert.NotEmpty(ends);
        return ends.Aggregate(new Rect2(ends[0], Vector2.Zero), (box, end) => box.Expand(end));
    }
}
