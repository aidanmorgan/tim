using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.BundleElements.Tests;

public sealed class SceneGeometryExtractorTests
{
    private const string BoxScene = """
        [gd_scene format=3]
        [sub_resource type="BoxShape3D" id="Box"]
        size = Vector3(2, 4, 6)
        [node name="Root" type="Node3D"]
        [node name="Visual" type="Node3D" parent="."]
        position = Vector3(3, 0, 0)
        [node name="col_box" type="CollisionShape3D" parent="Visual"]
        position = Vector3(0, 2, 0)
        shape = SubResource("Box")
        """;
    private static readonly MaterialProperties Surface = new(.1f, .3f, 0f, .1f);
    private static BundleEntry Empty => BundleSchema.Entry(new Fixture());
    private static BundleEntry Bake(string text) => SceneGeometryExtractor.Bake(text, Empty, [new(".", Surface)]);
    /// <summary>The scene with its collision-shape proxy authored as a hidden <c>col_</c> mesh instead (the hidden-proxy convention).</summary>
    private static string MeshProxy(string scene) =>
        scene.Replace("CollisionShape3D", "MeshInstance3D").Replace("shape =", "visible = false\nmesh =");

    [Fact]
    public void BakesF32GeometryAndAccumulatesParentTransforms()
    {
        var collider = Assert.Single(Bake(BoxScene).Colliders);
        Assert.Equal(new Vector3(1, 2, 3), collider.HalfExtents);
        Assert.Equal(new Vector3(3, 2, 0), collider.Offset);
        Assert.Equal(Quaternion.Identity, collider.Rotation);
        Assert.Equal(Surface, collider.Material);
    }

    [Fact]
    public void NamedBoxAndSphereMeshesAreBuildTimeProxies()
    {
        var box = MeshProxy(BoxScene.Replace("BoxShape3D", "BoxMesh"));
        Assert.Equal(new Vector3(1, 2, 3), Assert.Single(Bake(box).Colliders).HalfExtents);
        var sphere = box.Replace("BoxMesh", "SphereMesh").Replace("size = Vector3(2, 4, 6)", "radius = 0.34");
        Assert.Equal(ColliderShapeKind.Sphere, Assert.Single(Bake(sphere).Colliders).ShapeKind);
        Assert.Equal(new Vector3(.34f), Assert.Single(Bake(sphere).Colliders).HalfExtents);
    }

    /// <summary>Q2 (ENGINE-CAPABILITY-INSTANCES D4): a <c>col_</c> mesh proxy that would be drawn is refused as
    /// <see cref="BundleErrorCode.VisibleColliderProxy"/> with a reason naming the node, whether it states no visibility or states
    /// <c>visible = true</c>; the same mesh hidden bakes its box (excluded defect: visible art taken as collision geometry). Control: a
    /// <c>CollisionShape3D</c> proxy, which is never drawn, bakes without a visibility line.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("visible = true\n")]
    public void AColliderProxyMeshThatWouldBeDrawnIsRefused(string visibility)
    {
        var hidden = MeshProxy(BoxScene.Replace("BoxShape3D", "BoxMesh"));
        Assert.Equal(ColliderShapeKind.Box, Assert.Single(Bake(hidden).Colliders).ShapeKind);
        Assert.DoesNotContain("visible", BoxScene, StringComparison.Ordinal);
        Assert.Equal(ColliderShapeKind.Box, Assert.Single(Bake(BoxScene).Colliders).ShapeKind);

        var drawn = hidden.Replace("visible = false\n", visibility);
        Assert.NotEqual(hidden, drawn);
        var refusal = Assert.Throws<SceneGeometryRefusalException>(() => Bake(drawn));
        Assert.Equal(BundleErrorCode.VisibleColliderProxy, refusal.Code);
        Assert.Contains("Visual/col_box", refusal.Message, StringComparison.Ordinal);
    }

    /// <summary>A collider proxy is named only by its <c>col_</c> prefix: a box mesh named with a <c>-col_</c> infix, which an older
    /// rule baked as a proxy, is refused as <see cref="BundleErrorCode.ProxyNameInfix"/> with a reason naming the node, in either case;
    /// the same mesh named <c>col_box</c> bakes, and so does a prefixed name that also carries the infix (<c>col_box-col_b</c>).</summary>
    [Theory]
    [InlineData("Box-col_box")]
    [InlineData("Box-COL_box")]
    public void ANodeNamedWithAColInfixInsteadOfThePrefixIsRefused(string name)
    {
        var mesh = MeshProxy(BoxScene.Replace("BoxShape3D", "BoxMesh"));
        Assert.Single(Bake(mesh).Colliders);
        Assert.Single(Bake(mesh.Replace("name=\"col_box\"", "name=\"col_box-col_b\"")).Colliders);
        var refusal = Assert.Throws<SceneGeometryRefusalException>(() => Bake(mesh.Replace("name=\"col_box\"", $"name=\"{name}\"")));
        Assert.Equal(BundleErrorCode.ProxyNameInfix, refusal.Code);
        Assert.Contains("Visual/" + name, refusal.Message, StringComparison.Ordinal);
        // The scene root (path ".") is refused under its own name.
        var root = Assert.Throws<SceneGeometryRefusalException>(() => Bake(mesh.Replace("name=\"Root\"", $"name=\"{name}\"")));
        Assert.Equal(BundleErrorCode.ProxyNameInfix, root.Code);
        Assert.EndsWith(": " + name, root.Message, StringComparison.Ordinal);
    }

    /// <summary>The code of the refusal <paramref name="bake"/> raises; it fails unless the extractor refuses with its typed refusal.</summary>
    private static BundleErrorCode RefusalCode(Func<BundleEntry> bake) => Assert.Throws<SceneGeometryRefusalException>(() => bake()).Code;

    /// <summary>Geometry the bake cannot take is refused under the code of its kind. The shape reference <c>SubResource(")</c>, whose
    /// two delimiters overlap, is not a local sub-resource reference and is refused as one, not read past its end.</summary>
    [Theory]
    [InlineData("size = Vector3(2, 4, 6)", "size = Vector3(0, 4, 6)", BundleErrorCode.OutOfRange)]
    [InlineData("size = Vector3(2, 4, 6)", "size = Vector3(-2, 4, 6)", BundleErrorCode.OutOfRange)]
    [InlineData("size = Vector3(2, 4, 6)", "size = Vector3(NaN, 4, 6)", BundleErrorCode.NonFinite)]
    [InlineData("position = Vector3(0, 2, 0)", "scale = Vector3(-1, 1, 1)", BundleErrorCode.OutOfRange)]
    [InlineData("position = Vector3(3, 0, 0)", "scale = Vector3(1, 0, 1)", BundleErrorCode.OutOfRange)]
    [InlineData("size = Vector3(2, 4, 6)", "", BundleErrorCode.UnsupportedColliderProxy)]
    [InlineData("shape = SubResource(\"Box\")", "shape = SubResource(\")", BundleErrorCode.UnsupportedColliderProxy)]
    [InlineData("type=\"Node3D\" parent=\".\"", "type=\"Node3D\" parent=\"missing\"", BundleErrorCode.UnresolvedReference)]
    [InlineData("name=\"Root\" type=\"Node3D\"", "name=\"Root\" type=\"Node\"", BundleErrorCode.MalformedScene)]
    public void MalformedGeometryIsRejected(string before, string after, BundleErrorCode code) =>
        Assert.Equal(code, RefusalCode(() => Bake(BoxScene.Replace(before, after))));

    /// <summary>Scene text the parser cannot read is refused under its own code, one case per parser refusal: a value stated twice; a
    /// section attribute stated twice; a reused sub-resource id; a sub-resource without its id; a sub-resource without its type; a node
    /// without a name; a node name containing '/' (which would make its path ambiguous with a body root's); a line that is not a one-line
    /// <c>key = value</c> (<c>position=Vector3(…)</c>, which an older parser dropped, baking the proxy at its default pose); a value
    /// continued onto a later line (Godot's multi-line dictionary form, which no shipped scene uses); a value line before the first
    /// section (which an older parser dropped); and a section header without its closing bracket.</summary>
    [Theory]
    [InlineData("size = Vector3(2, 4, 6)", "size = Vector3(2, 4, 6)\nsize = Vector3(2, 4, 6)", BundleErrorCode.MalformedScene)]
    [InlineData("[node name=\"Visual\" type=\"Node3D\" parent=\".\"]", "[node name=\"Visual\" type=\"Node3D\" type=\"Node3D\" parent=\".\"]",
        BundleErrorCode.MalformedScene)]
    [InlineData("[node name=\"Root\" type=\"Node3D\"]", "[sub_resource type=\"BoxShape3D\" id=\"Box\"]\nsize = Vector3(1, 1, 1)\n[node name=\"Root\" type=\"Node3D\"]",
        BundleErrorCode.DuplicateId)]
    [InlineData("[sub_resource type=\"BoxShape3D\" id=\"Box\"]", "[sub_resource type=\"BoxShape3D\"]", BundleErrorCode.MalformedScene)]
    [InlineData("[sub_resource type=\"BoxShape3D\" id=\"Box\"]", "[sub_resource id=\"Box\"]", BundleErrorCode.MalformedScene)]
    [InlineData("[node name=\"Visual\" type=\"Node3D\" parent=\".\"]", "[node type=\"Node3D\" parent=\".\"]", BundleErrorCode.MalformedScene)]
    [InlineData("name=\"col_box\"", "name=\"A/col_box\"", BundleErrorCode.MalformedScene)]
    [InlineData("position = Vector3(0, 2, 0)", "position=Vector3(0, 2, 0)", BundleErrorCode.MalformedScene)]
    [InlineData("position = Vector3(3, 0, 0)", "position = Vector3(3, 0, 0)\nmetadata/rows = {\n\"a\": 1\n}", BundleErrorCode.MalformedScene)]
    [InlineData("[gd_scene format=3]", "position = Vector3(1, 2, 3)\n[gd_scene format=3]", BundleErrorCode.MalformedScene)]
    [InlineData("[node name=\"Visual\" type=\"Node3D\" parent=\".\"]", "[node name=\"Visual\" type=\"Node3D\" parent=\".\"", BundleErrorCode.MalformedScene)]
    public void UnreadableSceneTextIsRefusedUnderItsCode(string before, string after, BundleErrorCode code)
    {
        Assert.Contains(before, BoxScene, StringComparison.Ordinal);
        Assert.Equal(code, RefusalCode(() => Bake(BoxScene.Replace(before, after))));
    }

    // Story 10.1: a Godot cylinder proxy (axis local +Y) bakes as the true Cylinder (r, height / 2, r).
    private const string CylinderScene = """
        [gd_scene format=3]
        [sub_resource type="CylinderShape3D" id="Wheel"]
        radius = 0.4
        height = 0.17
        [node name="Root" type="Node3D"]
        [node name="col_cylinder" type="CollisionShape3D" parent="."]
        position = Vector3(0, 0.5, 0)
        shape = SubResource("Wheel")
        """;

    [Fact]
    public void CylinderShapesAndUntaperedMeshesBakeAsTrueCylinders()
    {
        var collider = Assert.Single(Bake(CylinderScene).Colliders);
        Assert.Equal(ColliderShapeKind.Cylinder, collider.ShapeKind);
        Assert.Equal(new Vector3(.4f, .085f, .4f), collider.HalfExtents);
        Assert.Equal(new Vector3(0, .5f, 0), collider.Offset);

        var mesh = MeshProxy(CylinderScene.Replace("CylinderShape3D", "CylinderMesh")
            .Replace("radius = 0.4", "top_radius = 0.4\nbottom_radius = 0.4"));
        Assert.Equal(new Vector3(.4f, .085f, .4f), Assert.Single(Bake(mesh).Colliders).HalfExtents);

        var closed = Assert.Single(Bake(mesh.Replace("height = 0.17", "height = 0.17\ncap_top = true\ncap_bottom = true")).Colliders);
        Assert.Equal(ColliderShapeKind.Cylinder, closed.ShapeKind);
        Assert.Equal(new Vector3(.4f, .085f, .4f), closed.HalfExtents);
        Assert.Equal(BundleErrorCode.MalformedScene, RefusalCode(() => Bake(mesh.Replace("height = 0.17", "height = 0.17\ncap_top = invalid"))));

        // The height scales by scale.Y, the radius by the equal radial scale.
        var scaled = Assert.Single(Bake(CylinderScene.Replace("position = Vector3(0, 0.5, 0)", "scale = Vector3(2, 3, 2)")).Colliders);
        Assert.Equal(new Vector3(.8f, .085f * 3, .8f), scaled.HalfExtents);
    }

    [Theory]
    [InlineData("radius = 0.4", "", BundleErrorCode.UnsupportedColliderProxy)]
    [InlineData("height = 0.17", "", BundleErrorCode.UnsupportedColliderProxy)]
    [InlineData("radius = 0.4", "radius = 0", BundleErrorCode.OutOfRange)]
    [InlineData("height = 0.17", "height = -1", BundleErrorCode.OutOfRange)]
    [InlineData("radius = 0.4", "radius = NaN", BundleErrorCode.NonFinite)]
    [InlineData("position = Vector3(0, 0.5, 0)", "scale = Vector3(2, 1, 1)", BundleErrorCode.UnsupportedColliderProxy)]
    [InlineData("name=\"col_cylinder\"", "name=\"col_capsule\"", BundleErrorCode.UnsupportedColliderProxy)]
    [InlineData("name=\"col_cylinder\"", "name=\"col_hull\"", BundleErrorCode.UnsupportedColliderProxy)]
    [InlineData("CylinderShape3D", "CapsuleShape3D", BundleErrorCode.UnsupportedColliderProxy)]
    public void MalformedCylindersAreRejected(string before, string after, BundleErrorCode code)
    {
        Assert.Contains(before, CylinderScene, StringComparison.Ordinal);
        Assert.Equal(code, RefusalCode(() => Bake(CylinderScene.Replace(before, after))));
    }

    [Theory]
    [InlineData("top_radius = 0.4\nbottom_radius = 0.3")]
    [InlineData("top_radius = 0.4")]
    [InlineData("bottom_radius = 0.4")]
    public void ATaperedOrUnstatedCylinderMeshIsRejected(string radii)
    {
        var mesh = MeshProxy(CylinderScene.Replace("CylinderShape3D", "CylinderMesh").Replace("radius = 0.4", radii));
        Assert.Equal(BundleErrorCode.UnsupportedColliderProxy, RefusalCode(() => Bake(mesh)));
    }

    [Fact]
    public void ACylinderMeshThatIsNoProxyStaysArt()
    {
        var scene = BoxScene.Replace("[node name=\"Root\" type=\"Node3D\"]",
            "[sub_resource type=\"CylinderMesh\" id=\"Collar\"]\ntop_radius = 0.5\nbottom_radius = 0.2\n[node name=\"Root\" type=\"Node3D\"]") +
            "\n[node name=\"Collar\" type=\"MeshInstance3D\" parent=\".\"]\nmesh = SubResource(\"Collar\")";
        Assert.Equal(ColliderShapeKind.Box, Assert.Single(Bake(scene).Colliders).ShapeKind);
    }

    /// <summary>The scene ownership names the base at the scene root, then each moving body once, at disjoint roots; otherwise the bake
    /// is refused as <see cref="BundleErrorCode.SceneColliderOwnership"/>: a list of the wrong count (two bodies for a part with no
    /// moving body), a first root other than ".", or a moving root nested under another. Control:
    /// <see cref="MovingSubtreeBelongsOnlyToItsDeclaredBody"/>, which bakes a valid base and slider ownership.</summary>
    [Theory]
    [InlineData(0, ".", "Visual")]
    [InlineData(0, "Visual")]
    [InlineData(2, ".", "Visual", "Visual/col_box")]
    public void AnOwnershipThatDoesNotNameTheBaseAndEachMovingBodyOnceIsRefused(int sliders, params string[] roots)
    {
        var entry = Empty with { Mechanical = Empty.Mechanical! with { Sliders = Enumerable.Repeat(Fixture.Slider(), sliders).ToArray() } };
        Assert.Equal(BundleErrorCode.SceneColliderOwnership,
            RefusalCode(() => SceneGeometryExtractor.Bake(BoxScene, entry, roots.Select(root => new SceneBodyGeometry(root, Surface)).ToArray())));
    }

    [Fact]
    public void MovingSubtreeBelongsOnlyToItsDeclaredBody()
    {
        var scene = BoxScene + """

            [node name="BaseCollider" type="CollisionShape3D" parent="."]
            shape = SubResource("Box")
            """;
        var entry = Empty with { Mechanical = Empty.Mechanical! with { Sliders = [Fixture.Slider()] } };
        var baked = SceneGeometryExtractor.Bake(scene, entry, [new(".", Surface), new("Visual", Surface)]);
        Assert.Single(baked.Colliders);
        var moving = Assert.Single(Assert.Single(baked.Mechanical!.MovingBodyColliders));
        Assert.Equal(new Vector3(0, 2, 0), moving.Offset);
        Assert.Equal(BundleErrorCode.SceneColliderOwnership,
            RefusalCode(() => SceneGeometryExtractor.Bake(scene, entry, [new(".", Surface), new(".", Surface)])));
        Assert.Equal(BundleErrorCode.UnresolvedReference,
            RefusalCode(() => SceneGeometryExtractor.Bake(scene, entry, [new(".", Surface), new("missing", Surface)])));
        Assert.Equal(BundleErrorCode.BodyWithoutCollider,
            RefusalCode(() => SceneGeometryExtractor.Bake(BoxScene, entry, [new(".", Surface), new("Visual", Surface)])));
    }

    /// <summary>R2: a slider's and a hinge's colliders are baked from their own scene roots into the payload's moving-body collider
    /// lists, one list per moving body in the order of the ownership (sliders, then hinges), and the base keeps only the proxy outside
    /// every moving root. Naming the hinge's root before the slider's swaps the two lists, so a list belongs to its position in the
    /// ownership, not to its shape. Control: the base's one box.</summary>
    [Fact]
    public void ASliderAndAHingeBakeTheirOwnRootsIntoTheirListsInBodyOrder()
    {
        const string scene = """
            [gd_scene format=3]
            [sub_resource type="BoxShape3D" id="Box"]
            size = Vector3(2, 4, 6)
            [sub_resource type="SphereShape3D" id="Ball"]
            radius = 0.25
            [node name="Root" type="Node3D"]
            [node name="Base" type="CollisionShape3D" parent="."]
            shape = SubResource("Box")
            [node name="Slide" type="Node3D" parent="."]
            [node name="col_box" type="CollisionShape3D" parent="Slide"]
            position = Vector3(0, 2, 0)
            shape = SubResource("Box")
            [node name="Arm" type="Node3D" parent="."]
            [node name="col_ball" type="CollisionShape3D" parent="Arm"]
            shape = SubResource("Ball")
            """;
        var hinge = default(RevoluteHingeDescriptor) with { MovingBody = new(Fixture.Slider().MovingBody.MassFrame) };
        var entry = Empty with { Mechanical = Empty.Mechanical! with { Sliders = [Fixture.Slider()], Hinges = [hinge] } };
        var baked = SceneGeometryExtractor.Bake(scene, entry, [new(".", Surface), new("Slide", Surface), new("Arm", Surface)]);
        var block = Assert.Single(baked.Colliders);
        Assert.Equal((ColliderShapeKind.Box, Vector3.Zero), (block.ShapeKind, block.Offset));
        var lists = baked.Mechanical!.MovingBodyColliders;
        Assert.Equal(2, lists.Count);
        var slider = Assert.Single(lists[0]);
        Assert.Equal((ColliderShapeKind.Box, new Vector3(0, 2, 0)), (slider.ShapeKind, slider.Offset));
        var arm = Assert.Single(lists[1]);
        Assert.Equal((ColliderShapeKind.Sphere, new Vector3(.25f)), (arm.ShapeKind, arm.HalfExtents));
        var swapped = SceneGeometryExtractor.Bake(scene, entry, [new(".", Surface), new("Arm", Surface), new("Slide", Surface)]);
        Assert.Equal([ColliderShapeKind.Sphere, ColliderShapeKind.Box],
            swapped.Mechanical!.MovingBodyColliders.Select(body => Assert.Single(body).ShapeKind));
    }

    private static string Locator(string name, string pose = "position = Vector3(1, 0, 0)", string bore = "metadata/bore_radius = 0.1",
        string parent = ".") => $"\n[node name=\"{name}\" type=\"Node3D\" parent=\"{parent}\"]\n{pose}\n{bore}\n";

    /// <summary>The <see cref="SnapSocketFixture"/>'s scene: a locator for each declared socket and for its immersed port.</summary>
    private static readonly string SocketScene = BoxScene + Locator("Loc_Socket_a") +
        Locator("Loc_Socket_b", "transform = Transform3D(0, 1, 0, -1, 0, 0, 0, 0, 1, 0.702944, -1.787056, 0)") + Locator("Loc_Socket_drain") +
        Locator("Loc_Immersed_inlet", "position = Vector3(0, -2, 0)", "");

    /// <summary>Contract row Q13 (ENGINE-CAPABILITY-INSTANCES D15): each socket's and immersed port's locator reaches the written bundle
    /// under its declared id with its scene pose, a socket with its bore. A Godot transform's text states basis rows, so <c>b</c>'s
    /// local +X, its outward axis, is −Y (failure: rows read as columns → +Y). Control: a part without the capability is valid.</summary>
    [Fact]
    public void SocketAndImmersedPortLocatorsAreBakedUnderTheirDeclaredIds()
    {
        var generated = Generate(new SnapSocketFixture(), SocketScene);
        Assert.Empty(generated.Errors);
        var entry = Assert.Single(BundleSchema.Read(generated.Json!).Elements);
        var payload = entry.SnapSockets!;
        Assert.Equal(["a", "b", "drain"], payload.SocketLocators.Select(locator => locator.Id.Value));
        Assert.All(payload.SocketLocators, locator => Assert.Equal(.1f, locator.BoreRadius));
        var turned = payload.SocketLocators[1];
        Assert.Equal(new Vector3(.702944f, -1.787056f, 0), turned.Position);
        Assert.True(Vector3.Distance(Vector3.Transform(Vector3.UnitX, turned.Rotation), -Vector3.UnitY) < 1e-6f);
        var inlet = Assert.Single(entry.ImmersedPorts!.Locators);
        Assert.Equal((new LocalImmersedPortId("inlet"), new Vector3(0, -2, 0)), (inlet.Id, inlet.Position));

        var plain = Generate(new SceneOwnedFixture(), BoxScene);
        Assert.Empty(plain.Errors);
        var without = Assert.Single(BundleSchema.Read(plain.Json!).Elements);
        Assert.True(without is { SnapSockets: null, ImmersedPorts: null });
    }

    /// <summary>Immersed ports are a capability of their own (contract D15): a part with two of them and no snap socket, as a wick is, is
    /// admitted with both locators. failure: immersed ports admitted only beside a socket → refused.</summary>
    [Fact]
    public void APartWithImmersedPortsAndNoSocketIsAdmitted()
    {
        var generated = Generate(new ImmersedPortFixture(), BoxScene + Locator("Loc_Immersed_start", bore: "") + Locator("Loc_Immersed_end", bore: ""));
        Assert.Empty(generated.Errors);
        var entry = Assert.Single(BundleSchema.Read(generated.Json!).Elements);
        Assert.Null(entry.SnapSockets);
        Assert.Equal(["start", "end"], entry.ImmersedPorts!.Locators.Select(locator => locator.Id.Value));
    }

    /// <summary>The declared bound on one part's sockets, outlets included, admits eight; nine are refused by
    /// <see cref="AMisdeclaredSnapSocketIsRefusedNamingItsField"/>.</summary>
    [Fact]
    public void EightSnapSocketsAreAdmitted()
    {
        var generated = Generate(new SnapSocketFixture { SnapSockets = Sockets(8) }, SocketScene + FurtherLocators(8));
        Assert.Empty(generated.Errors);
        Assert.Equal(8, Assert.Single(BundleSchema.Read(generated.Json!).Elements).SnapSockets!.Sockets.Count);
    }

    /// <summary>The fixture's three sockets and further outlets, <paramref name="count"/> in all.</summary>
    private static IReadOnlyList<SnapSocketDescriptor> Sockets(int count) =>
        [.. new SnapSocketFixture().SnapSockets, .. Further(count).Select(id => SnapSocketFixture.Socket(id, SnapSocketKind.Outlet))];

    private static string FurtherLocators(int count) => string.Concat(Further(count).Select(id => Locator("Loc_Socket_" + id)));

    private static IEnumerable<string> Further(int count) => Enumerable.Range(4, count - 3).Select(number => "outlet_" + number);

    /// <summary>The ways a part misdeclares its snap sockets or immersed ports, each one change to <see cref="SnapSocketFixture"/>.</summary>
    public enum SocketDefect
    {
        EmptyList, NineSockets, SocketWithoutLocator, DuplicateSocketIds, InvalidSocketId, UndefinedKind, NoCaptureDistance,
        ObtuseCaptureAngle, EmptyImmersedList, ImmersedPortWithoutLocator, DuplicateImmersedPortIds, InvalidImmersedPortId,
        HalfExtentBinding, RadiusBinding, UndeclaredSocketBinding, UndeclaredParameterBinding
    }

    private static SnapSocketFixture Misdeclared(SocketDefect defect)
    {
        SnapSocketDescriptor a = SnapSocketFixture.Socket("a"), b = SnapSocketFixture.Socket("b"), drain = SnapSocketFixture.Socket("drain", SnapSocketKind.Outlet);
        static SnapSocketFixture Bound(string socket, GeometryComponent component, string parameter) =>
            new() { SocketBindings = [new(new(socket), component, parameter, 1f, 0f)] };
        return defect switch
        {
            SocketDefect.EmptyList => new() { SnapSockets = [], SocketBindings = [] },
            SocketDefect.NineSockets => new() { SnapSockets = Sockets(9) },
            SocketDefect.SocketWithoutLocator => new() { SnapSockets = [a, b, drain, SnapSocketFixture.Socket("spout")] },
            SocketDefect.DuplicateSocketIds => new() { SnapSockets = [a, b, drain, a] },
            SocketDefect.InvalidSocketId => new() { SnapSockets = [a, b, drain, SnapSocketFixture.Socket("no locator")] },
            SocketDefect.UndefinedKind => new() { SnapSockets = [a, b, drain with { Kind = (SnapSocketKind)9 }] },
            SocketDefect.NoCaptureDistance => new() { SnapSockets = [a, b with { CaptureDistance = 0f }, drain] },
            SocketDefect.ObtuseCaptureAngle => new() { SnapSockets = [a, b with { CaptureAngle = 2f }, drain] },
            SocketDefect.EmptyImmersedList => new() { ImmersedPorts = [] },
            SocketDefect.ImmersedPortWithoutLocator => new() { ImmersedPorts = [new("inlet"), new("outlet")] },
            SocketDefect.DuplicateImmersedPortIds => new() { ImmersedPorts = [new("inlet"), new("inlet")] },
            SocketDefect.InvalidImmersedPortId => new() { ImmersedPorts = [new("inlet"), new("no locator")] },
            SocketDefect.HalfExtentBinding => Bound("a", GeometryComponent.HalfExtentX, "reach"),
            SocketDefect.RadiusBinding => Bound("a", GeometryComponent.Radius, "reach"),
            SocketDefect.UndeclaredSocketBinding => Bound("spout", GeometryComponent.OffsetX, "reach"),
            SocketDefect.UndeclaredParameterBinding => Bound("a", GeometryComponent.OffsetX, "missing"),
            _ => throw new ArgumentOutOfRangeException(nameof(defect))
        };
    }

    /// <summary>Contract row Q13's typed refusals of a declaration: one error, under its own code, naming the field, and no bundle
    /// written. Control: <see cref="SocketAndImmersedPortLocatorsAreBakedUnderTheirDeclaredIds"/>, the fixture unchanged.</summary>
    [Theory]
    [InlineData(SocketDefect.EmptyList, BundleErrorCode.DeclarationCount, "SnapSockets.Sockets")]
    [InlineData(SocketDefect.NineSockets, BundleErrorCode.DeclarationCount, "SnapSockets.Sockets")]
    [InlineData(SocketDefect.SocketWithoutLocator, BundleErrorCode.MissingPortLocator, "SnapSockets.SocketLocators.spout")]
    [InlineData(SocketDefect.DuplicateSocketIds, BundleErrorCode.DuplicateId, "SnapSockets.Sockets.Id")]
    [InlineData(SocketDefect.InvalidSocketId, BundleErrorCode.OutOfRange, "SnapSockets.Sockets.Id")]
    [InlineData(SocketDefect.UndefinedKind, BundleErrorCode.UndefinedEnum, "SnapSockets.Sockets.Kind")]
    [InlineData(SocketDefect.NoCaptureDistance, BundleErrorCode.OutOfRange, "SnapSockets.Sockets.CaptureDistance")]
    [InlineData(SocketDefect.ObtuseCaptureAngle, BundleErrorCode.OutOfRange, "SnapSockets.Sockets.CaptureAngle")]
    [InlineData(SocketDefect.EmptyImmersedList, BundleErrorCode.DeclarationCount, "ImmersedPorts.Ports")]
    [InlineData(SocketDefect.ImmersedPortWithoutLocator, BundleErrorCode.MissingPortLocator, "ImmersedPorts.Locators.outlet")]
    [InlineData(SocketDefect.DuplicateImmersedPortIds, BundleErrorCode.DuplicateId, "ImmersedPorts.Ports")]
    [InlineData(SocketDefect.InvalidImmersedPortId, BundleErrorCode.OutOfRange, "ImmersedPorts.Ports")]
    [InlineData(SocketDefect.HalfExtentBinding, BundleErrorCode.SocketBindingComponentNotOffset, "SnapSockets.Bindings.Component")]
    [InlineData(SocketDefect.RadiusBinding, BundleErrorCode.SocketBindingComponentNotOffset, "SnapSockets.Bindings.Component")]
    [InlineData(SocketDefect.UndeclaredSocketBinding, BundleErrorCode.UnresolvedReference, "SnapSockets.Bindings.Socket")]
    [InlineData(SocketDefect.UndeclaredParameterBinding, BundleErrorCode.UnresolvedReference, "SnapSockets.Bindings.Parameter")]
    public void AMisdeclaredSnapSocketIsRefusedNamingItsField(SocketDefect defect, BundleErrorCode code, string field)
    {
        var scene = defect switch
        {
            SocketDefect.EmptyList => BoxScene + Locator("Loc_Immersed_inlet"),
            SocketDefect.NineSockets => SocketScene + FurtherLocators(9),
            SocketDefect.EmptyImmersedList => SocketScene.Replace(Locator("Loc_Immersed_inlet", "position = Vector3(0, -2, 0)", ""), ""),
            _ => SocketScene
        };
        var refused = Generate(Misdeclared(defect), scene);
        Assert.Null(refused.Json);
        Assert.Equal(new BundleError(code, "fixture." + field), Assert.Single(refused.Errors));
    }

    /// <summary>A locator the declaration does not account for is refused: a socket or immersed port it does not declare, a second
    /// locator of one it does, and any such locator in a part without that capability, whether or not it has the other. A locator's
    /// prefix is matched with its case, so <c>loc_socket_drain</c> leaves <c>drain</c> without one.</summary>
    [Fact]
    public void ASceneLocatorWithoutItsDeclarationIsRefused()
    {
        BundleErrorCode Refused(IPuzzleElementDeclaration declaration, string scene) => Assert.Single(Generate(declaration, scene).Errors).Code;
        Assert.Equal(BundleErrorCode.UndeclaredPortLocator, Refused(new SnapSocketFixture(), SocketScene + Locator("Loc_Socket_spout")));
        Assert.Equal(BundleErrorCode.UndeclaredPortLocator, Refused(new SnapSocketFixture(), SocketScene + Locator("Loc_Immersed_spout")));
        Assert.Equal(BundleErrorCode.UndeclaredPortLocator, Refused(new SnapSocketFixture(), SocketScene + Locator("Loc_Socket_a", parent: "Visual")));
        Assert.Equal(BundleErrorCode.UndeclaredPortLocator, Refused(new SceneOwnedFixture(), BoxScene + Locator("Loc_Socket_a")));
        Assert.Equal(BundleErrorCode.UndeclaredPortLocator, Refused(new SceneOwnedFixture(), BoxScene + Locator("Loc_Immersed_inlet")));
        Assert.Equal(BundleErrorCode.UndeclaredPortLocator, Refused(new ImmersedPortFixture(),
            BoxScene + Locator("Loc_Immersed_start") + Locator("Loc_Immersed_end") + Locator("Loc_Socket_a")));
        Assert.Equal(BundleErrorCode.MissingPortLocator, Refused(new SnapSocketFixture(), SocketScene.Replace("Loc_Socket_drain", "loc_socket_drain")));
    }

    [Theory]
    [InlineData("metadata/bore_radius = 0", BundleErrorCode.OutOfRange)]
    [InlineData("metadata/bore_radius = -1", BundleErrorCode.OutOfRange)]
    [InlineData("metadata/bore_radius = NaN", BundleErrorCode.NonFinite)]
    [InlineData("metadata/bore_radius = \"0.1\"", BundleErrorCode.MalformedScene)]
    [InlineData("", BundleErrorCode.MalformedScene)]
    public void ASocketLocatorWithoutAPositiveBoreIsRefused(string bore, BundleErrorCode code)
    {
        var refused = Generate(new SnapSocketFixture(), SocketScene.Replace(Locator("Loc_Socket_a"), Locator("Loc_Socket_a", bore: bore)));
        Assert.Null(refused.Json);
        Assert.Equal(code, Assert.Single(refused.Errors).Code);
    }

    [Fact]
    public void GeometryBindingsRejectUnknownOutOfRangeAndDuplicateTargets()
    {
        var entry = FixtureBake.Entry(new Fixture()) with
        {
            ColliderBindings = [new(0, GeometryComponent.HalfExtentX, "missing", .5f, 0f)]
        };
        Assert.NotEmpty(BundleValidator.Validate([new("Fixture", entry)]));
        entry = entry with { ColliderBindings = [new(50, (GeometryComponent)255, "missing", float.NaN, 0f)] };
        Assert.NotEmpty(BundleValidator.Validate([new("Fixture", entry)]));
        var binding = new ColliderParameterBinding(0, GeometryComponent.OffsetX, "stiffness", 0f, 0f);
        entry = FixtureBake.Entry(new Fixture { Parameters = Fixture.SpringParameters }) with { ColliderBindings = [binding, binding] };
        Assert.NotEmpty(BundleValidator.Validate([new("Fixture", entry)]));
    }

    [Theory]
    [InlineData(0f, false)]
    [InlineData(2f, false)]
    [InlineData(1f, true)]
    public void ASocketLocatorsRotationMustBeUnitLength(float w, bool accepted)
    {
        var entry = FixtureBake.Entry(new Fixture()) with
        {
            SnapSockets = new([SnapSocketFixture.Socket("a")], []) { SocketLocators = [new(new("a"), Vector3.UnitX, new Quaternion(0, 0, 0, w), .65f)] }
        };
        Assert.Equal(accepted, BundleValidator.Validate([new("Fixture", entry)]).Count == 0);
    }

    [Fact]
    public void FixedAndParameterMechanicalValuesRejectAmbiguousOrMissingInputs()
    {
        Assert.Equal(14f, MechanicalValue.Fixed(14f).Evaluate(new Dictionary<string, float>()));
        Assert.Equal(400f, MechanicalValue.FromParameter("stiffness").Evaluate(new Dictionary<string, float> { ["stiffness"] = 400f }));
        Assert.Throws<ArgumentException>(() => MechanicalValue.FromParameter("missing").Evaluate(new Dictionary<string, float>()));
        Assert.Throws<ArgumentException>(() => new MechanicalValue(MechanicalValueSource.Constant, 14f, "stiffness").Evaluate(new Dictionary<string, float>()));
    }

    // engine-hollow-shapes: an open cylinder mesh proxy with its wall bakes as a Tube or Frustum, a torus mesh proxy as a Torus.
    private const string OpenScene = """
        [gd_scene format=3]
        [sub_resource type="CylinderMesh" id="Shell"]
        top_radius = 0.7
        bottom_radius = 0.7
        height = 3.6
        cap_top = false
        cap_bottom = false
        [node name="Root" type="Node3D"]
        [node name="col_shell" type="MeshInstance3D" parent="."]
        visible = false
        position = Vector3(0, 0.5, 0)
        mesh = SubResource("Shell")
        metadata/wall_thickness = 0.05
        """;

    private const string TorusScene = """
        [gd_scene format=3]
        [sub_resource type="TorusMesh" id="Collar"]
        inner_radius = 0.65
        outer_radius = 0.78
        [node name="Root" type="Node3D"]
        [node name="col_collar" type="MeshInstance3D" parent="."]
        visible = false
        position = Vector3(1.8, 0, 0)
        mesh = SubResource("Collar")
        """;

    [Fact]
    public void AnOpenCylinderProxyWithItsWallBakesAsATubeAndATaperedOneAsAFrustum()
    {
        // Tube: radius lane the outer 0.7, lanes (inner 0.7 − 0.05, half-length 1.8, 0).
        var tube = Assert.Single(Bake(OpenScene).Colliders);
        Assert.Equal((ColliderShapeKind.Tube, .7f, new Vector3(.7f - .05f, 1.8f, 0f), new Vector3(0, .5f, 0)),
            (tube.ShapeKind, tube.Radius, tube.HalfExtents, tube.Offset));
        // Frustum: radius lane the outer 1.35 at −Y (the bottom), lanes (wall 0.05, half-length 1.8, outer 0.7 at +Y).
        var frustum = Assert.Single(Bake(OpenScene.Replace("bottom_radius = 0.7", "bottom_radius = 1.35")).Colliders);
        Assert.Equal((ColliderShapeKind.Frustum, 1.35f, new Vector3(.05f, 1.8f, .7f)), (frustum.ShapeKind, frustum.Radius, frustum.HalfExtents));
        // A uniform scale scales every lane.
        var scaled = Assert.Single(Bake(OpenScene.Replace("position = Vector3(0, 0.5, 0)", "scale = Vector3(2, 2, 2)")).Colliders);
        Assert.Equal((1.4f, new Vector3((.7f - .05f) * 2f, 3.6f, 0f)), (scaled.Radius, scaled.HalfExtents));
    }

    [Fact]
    public void ATorusProxyBakesAsAFullSolidTorusOrItsDeclaredSegmentAndWall()
    {
        // Centreline (0.65 + 0.78) / 2, tube (0.78 − 0.65) / 2, solid, the full turn.
        var full = Assert.Single(Bake(TorusScene).Colliders);
        Assert.Equal((ColliderShapeKind.Torus, (.65f + .78f) * .5f, new Vector3(0f, (.78f - .65f) * .5f, MathF.Tau), new Vector3(1.8f, 0, 0)),
            (full.ShapeKind, full.Radius, full.HalfExtents, full.Offset));
        var segment = Assert.Single(Bake(TorusScene.Replace("inner_radius = 0.65\nouter_radius = 0.78", "inner_radius = 1.7\nouter_radius = 3.1")
            .Replace("mesh = SubResource(\"Collar\")", "mesh = SubResource(\"Collar\")\nmetadata/sweep_degrees = 45.0\nmetadata/wall_thickness = 0.05")).Colliders);
        Assert.Equal((2.4f, new Vector3((3.1f - 1.7f) * .5f - .05f, (3.1f - 1.7f) * .5f, 45f * (MathF.PI / 180f))),
            (segment.Radius, segment.HalfExtents));
    }

    [Theory]
    [InlineData("cap_top = false\n", "", BundleErrorCode.UnsupportedColliderProxy)] // one cap open
    [InlineData("cap_bottom = false\n", "", BundleErrorCode.UnsupportedColliderProxy)]
    [InlineData("cap_top = false", "cap_top = true", BundleErrorCode.UnsupportedColliderProxy)]
    [InlineData("metadata/wall_thickness = 0.05", "", BundleErrorCode.UnsupportedColliderProxy)] // an open cylinder states its wall
    [InlineData("metadata/wall_thickness = 0.05", "metadata/wall_thickness = NaN", BundleErrorCode.NonFinite)]
    [InlineData("position = Vector3(0, 0.5, 0)", "scale = Vector3(1, 2, 1)", BundleErrorCode.UnsupportedColliderProxy)] // nonuniform scale
    public void AMalformedOpenCylinderProxyIsRejected(string before, string after, BundleErrorCode code)
    {
        Assert.Contains(before, OpenScene, StringComparison.Ordinal);
        Assert.Equal(code, RefusalCode(() => Bake(OpenScene.Replace(before, after))));
    }

    [Theory]
    [InlineData("inner_radius = 0.65\n", "")] // a torus states both radii
    [InlineData("outer_radius = 0.78\n", "")]
    [InlineData("position = Vector3(1.8, 0, 0)", "scale = Vector3(1, 1, 2)")] // nonuniform scale
    public void AMalformedTorusProxyIsRejected(string before, string after)
    {
        Assert.Contains(before, TorusScene, StringComparison.Ordinal);
        Assert.Equal(BundleErrorCode.UnsupportedColliderProxy, RefusalCode(() => Bake(TorusScene.Replace(before, after))));
    }

    /// <summary>The result of <paramref name="act"/> on a temporary repository root holding one package, <c>Fixture</c>, whose scene is
    /// <paramref name="scene"/>, with its icon.</summary>
    private static T InPackage<T>(string scene, Func<string, T> act)
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var package = Path.Combine(root, "elements", "Fixture");
        Directory.CreateDirectory(package);
        try
        {
            File.WriteAllText(Path.Combine(package, "fixture.tscn"), scene);
            File.WriteAllText(Path.Combine(package, "icon.svg"), "<svg xmlns=\"http://www.w3.org/2000/svg\"/>");
            return act(root);
        }
        finally { Directory.Delete(root, true); }
    }

    /// <summary>The generator's result for the one package <paramref name="declaration"/>, named <c>Fixture</c>, whose scene is
    /// <paramref name="scene"/>, in a temporary repository root.</summary>
    private static GeneratedBundle Generate(IPuzzleElementDeclaration declaration, string scene) =>
        InPackage(scene, root => BundleGenerator.Generate(new CuriousContraptions.Bundle.BundleServices(), root,
            new DiscoveryResult([new BundlePackage("Fixture", declaration)], [])));

    /// <summary>Coordinator decision 3: an extractor refusal reaches the build under the code of its kind, reported against the package
    /// (the detail starts "Fixture: ", which the validator's own errors, naming a field as "Fixture.Colliders", never do) and naming the
    /// refused node or value where the refusal has one, and no bundle is written; one case for each code the extractor raises through
    /// the generator. Control: the unedited scene generates a bundle with no error.</summary>
    [Theory]
    [InlineData("name=\"col_box\"", "name=\"Box-col_box\"", BundleErrorCode.ProxyNameInfix, "Visual/Box-col_box")]
    [InlineData("name=\"col_box\" type=\"CollisionShape3D\"", "name=\"Box\" type=\"Node3D\"", BundleErrorCode.BodyWithoutCollider, null)]
    [InlineData("[node name=\"Visual\" type=\"Node3D\" parent=\".\"]",
        "[node name=\"Visual\" type=\"Node3D\" parent=\".\"]\n[node name=\"Visual\" type=\"Node3D\" parent=\".\"]", BundleErrorCode.DuplicateId, "Visual")]
    [InlineData("size = Vector3(2, 4, 6)", "size = Vector3(NaN, 4, 6)", BundleErrorCode.NonFinite, null)]
    [InlineData("size = Vector3(2, 4, 6)", "size = Vector3(0, 4, 6)", BundleErrorCode.OutOfRange, null)]
    [InlineData("shape = SubResource(\"Box\")", "shape = SubResource(\"Missing\")", BundleErrorCode.UnresolvedReference, "Visual/col_box")]
    [InlineData("position = Vector3(3, 0, 0)", "position = Vector3(3, 0)", BundleErrorCode.MalformedScene, null)]
    [InlineData("BoxShape3D", "CapsuleShape3D", BundleErrorCode.UnsupportedColliderProxy, "CapsuleShape3D")]
    public void AnExtractorRefusalReachesTheBuildUnderTheCodeOfItsKind(string before, string after, BundleErrorCode code, string? names)
    {
        var control = Generate(new SceneOwnedFixture(), BoxScene);
        Assert.Empty(control.Errors);
        Assert.NotNull(control.Json);
        Assert.Contains(before, BoxScene, StringComparison.Ordinal);
        var refused = Generate(new SceneOwnedFixture(), BoxScene.Replace(before, after));
        Assert.Null(refused.Json);
        var error = Assert.Single(refused.Errors);
        Assert.Equal(code, error.Code);
        Assert.StartsWith("Fixture: ", error.Detail, StringComparison.Ordinal);
        if (names is not null) Assert.Contains(names, error.Detail, StringComparison.Ordinal);
    }
}
