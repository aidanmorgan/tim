using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

[Collection<NativeSceneCollectionDefinition>]
public sealed class DominoArtTests(NativeSceneFixture godot)
{
    /// <summary>The Domino's two pips are navy discs of 4.5 cm radius, 25 cm above and below the middle of its +X face, printed: the outer
    /// side of each stands between 0.1 mm, so that it does not flicker against the face, and 0.5 mm in front of it, the bound of every
    /// printed mark. Failure excluded: dots that look solid. The former spheres stood 60 mm proud, and a Domino lying on them
    /// balanced on two points.</summary>
    [Fact]
    public void BothPipsArePrintedFlatOnTheBroadFace()
    {
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load();
        var part = registry.Create(new("domino"));
        try
        {
            godot.Tree.Root.AddChild(part);
            part.EnsureConstructed();
            var face = VisibleSolidColliderTests.VerticesInRoot(part, part.GetNode<MeshInstance3D>("Visual/Visual_Body")).Max(v => v.X);
            foreach (var (name, height) in new[] { ("Visual_Pip1", -.25f), ("Visual_Pip2", .25f) })
            {
                var pip = part.GetNode<MeshInstance3D>("Visual/" + name);
                Assert.Equal(new Color(.22f, .278f, .341f), Assert.IsType<StandardMaterial3D>(pip.GetActiveMaterial(0)).AlbedoColor);
                var vertices = VisibleSolidColliderTests.VerticesInRoot(part, pip);
                var outer = vertices.Max(v => v.X);
                Assert.InRange(outer - face, .0001f, .0005f);
                var front = vertices.Chunk(3).Where(triangle => triangle.All(v => outer - v.X < .00001f)).SelectMany(triangle => triangle).ToArray();
                VisibleSolidColliderTests.AssertFaces(front, Vector3.Right, name);
                Assert.InRange(front.Max(v => new Vector2(v.Y - height, v.Z).Length()), .0445f, .0455f);
            }
            Assert.Empty(godot.Errors.Drain());
        }
        finally
        {
            part.GetParent()?.RemoveChild(part); part.Free();
        }
    }
}
