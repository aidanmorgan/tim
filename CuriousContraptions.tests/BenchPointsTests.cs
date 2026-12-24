using System.Collections.Immutable;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>Where the points of a part stand, and what a press takes, with the real artwork of every part and every lesson's answer
/// (PLAY-CONNECT-1b: A2, A33, A34, A38). The page does not use the placing yet: its panels and its camera stand here as the design gives
/// them.</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class BenchPointsTests(NativeSceneFixture godot, ITestOutputHelper output)
{
    public enum Window { Upright, Sideways, Wide }
    private enum Hand { Empty, Strand }

    // The names are written 14 units high (visual-and-ux-design.md), in a box with a little room around them.
    private const int NameSize = 14;
    private static readonly Vector2 NameRoom = new(12, 6);
    private const float OpeningZoom = 16.6f, NearestZoom = 8f;
    private const float TooClose = 16;

    /// <summary>The camera of the opening view (visual-and-ux-design.md, "Orthographic Camera"). A page with a standing parts panel
    /// moves the bench aside; a page with a drawer moves it down by half its top row, so that the row hides no part.</summary>
    private sealed record View(Vector2 Page, float Zoom, bool Drawer)
    {
        private static readonly Vector3 Focus = new(0, 1.9f, 0);
        private static readonly Basis Camera = Basis.FromEuler(new(-.48f, .6f, 0));

        public Vector2 On(Vector3 point)
        {
            var seen = Camera.Inverse() * (point - Focus);
            var scale = Page.Y / (Zoom * MathF.Max(1, 1.6f * Page.Y / Page.X));
            return Page / 2 + new Vector2(seen.X + (Drawer ? 0 : .1355f * Zoom), -seen.Y) * scale + new Vector2(0, Drawer ? 26 : 0);
        }

        public static float Nearness(Vector3 point) => (Camera.Inverse() * point).Z;
    }

    /// <summary>The page of a window. Where the parts list is a drawer one unit is 1.2 CSS pixels, so a phone of 412 × 915 has a page of
    /// 343 × 763 units.</summary>
    private static (BenchPage Page, float ToolsTop, View View) Look(Window window, Hand hand, float zoom = OpeningZoom)
    {
        if (window == Window.Wide)
        {
            var wide = new Vector2(1440, 900);
            return (new(wide, [new(24, 94, 220, 782), new(wide.X / 2 - 175, 24, 350, 42), new(1318, 24, 98, 44), new(wide.X / 2 - 240, 812, 480, 88)]),
                812, new(wide, zoom, false));
        }
        var page = (window == Window.Upright ? new Vector2(412, 915) : new Vector2(915, 412)) / 1.2f;
        // The Run row and the status line stand clear of the place of the parts drawer where both fit side by side.
        var clear = page.X >= 600 ? 236f : 8f;
        var words = MathF.Min(480, page.X - clear - 8);
        var middle = MathF.Max(page.X / 2, clear + words / 2);
        // Five tools 48 units high in one row, or the one button Cancel: directly above Run, or on a low page to its left.
        var tools = new Vector2(hand == Hand.Empty ? 5 * 60 : 96, 48);
        var at = page.Y < 500 ? new Vector2(middle - 68 - tools.X, page.Y - 92) : new(middle - tools.X / 2, page.Y - 100 - tools.Y);
        return (new(page, [new(8, 8, 44, 44), new(60, 8, MathF.Min(350, page.X - 174), 44), new(page.X - 106, 8, 98, 44),
            new(middle - 60, page.Y - 92, 200, 46), new(middle - words / 2, page.Y - 38, words, 30),
            new(at, tools)]), at.Y, new(page, zoom, true));
    }

    private sealed record DrawnSocket(ConnectionEnd End, Vector3 At, string Name);
    private sealed record DrawnPart(GpuBodyId Id, string Title, bool Locked, Vector3 Origin, Vector3[] Drawn, DrawnSocket[] Sockets);

    private static PartRegistry Registry()
    {
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load();
        return registry;
    }

    /// <summary>The parts of a machine as the game draws them, front to back.</summary>
    private DrawnPart[] Draw(PartRegistry registry, WorkshopConstruction construction)
    {
        var bodies = WorkshopPhysicalPresentation.IndexInitialBodies(CompiledSceneFixture.Compile(construction).Physics);
        var drawn = new List<DrawnPart>();
        foreach (var instance in construction.Instances.Cast<WorkshopGenericInstance>())
        {
            var part = registry.Create(instance.PartId);
            try
            {
                godot.Tree.Root.AddChild(part);
                part.AuthoredId = instance.Id;
                part.StageInstalledPresentation(instance, construction.Instances.Identities, bodies, Transform3D.Identity)();
                var places = new HashSet<Vector3>();
                foreach (var mesh in part.AuthoredRenderMeshes)
                    if (mesh.IsVisibleInTree())
                        foreach (var corner in mesh.Mesh.GetFaces()) places.Add(mesh.GlobalTransform * corner);
                var frame = WorkshopPhysicalPresentation.BodyTransform(instance.Cell, instance.Local, instance.Rotation);
                DrawnSocket[] sockets = [.. DeclaredPorts.Current.Of(instance.PartId).ToArray().Where(port => port.IsAvailable(instance)).Select(port =>
                {
                    var at = DeclaredPorts.Current.LocalPosition(instance, port.Id);
                    return new DrawnSocket(new(instance.Id, port.Id), frame * new Vector3(at.X, at.Y, at.Z), port.Presentation.Label);
                })];
                drawn.Add(new(instance.Id, part.Definition.Title, instance.Locked, frame.Origin, [.. places], sockets));
            }
            finally { part.Free(); }
        }
        return [.. drawn.OrderByDescending(part => View.Nearness(part.Origin))];
    }

    private static BenchShape Shape(DrawnPart part, BenchPage page, View view, Vector2 moved = default) =>
        BenchPoints.Shape(page, [.. Geometry2D.ConvexHull([.. part.Drawn.Select(corner => view.On(corner) + moved)]).Distinct()]);

    private static SocketView[] Views(IEnumerable<DrawnSocket> sockets, View view, Vector2 moved = default) =>
        [.. sockets.Select(socket => new SocketView(view.On(socket.At) + moved, NameBox(socket.Name)))];

    private static Vector2 NameBox(string name) =>
        ThemeDB.Singleton.FallbackFont.GetStringSize(name, HorizontalAlignment.Left, -1, NameSize) + NameRoom;

    private static Vector2[] Others(BenchShape[] shapes, int part) =>
        [.. shapes.Where((shape, i) => i != part && shape.Middle.HasValue).Select(shape => shape.Middle!.Value)];

    private static WorkshopConstruction Answer(PuzzleId lesson) => PuzzleCatalogue.CreateSolution(RuntimeTestServices.Core.Supply,
        RuntimeTestServices.Bundle, lesson, new(1), WorkshopCadenceSettings.Default(), new(1), new(.45f));

    public static TheoryData<string, Window> Lessons()
    {
        var data = new TheoryData<string, Window>();
        foreach (var lesson in PuzzleCatalogue.Playable)
            foreach (var window in new[] { Window.Upright, Window.Sideways }) data.Add(lesson.Value, window);
        return data;
    }

    private static void AssertLayout(PointLayout layout, BenchPage page, SocketView[] sockets, string where)
    {
        Assert.Equal(sockets.Length, layout.Points.Length);
        for (var i = 0; i < sockets.Length; i++)
        {
            Assert.True(page.IsFree(layout.Points[i]), $"{where}: point {i} at {layout.Points[i]} cannot be pressed");
            // 0.5 less than 48: the places are worked out with sines, and a press cannot tell so little.
            Assert.True(layout.Points[i].DistanceTo(layout.Middle) >= 47.5f, $"{where}: point {i} takes the middle of its part");
            for (var j = 0; j < i; j++)
                Assert.True(layout.Points[i].DistanceTo(layout.Points[j]) >= 47.5f, $"{where}: points {j} and {i} are too close");
        }
        // The names or the list, never both and never neither.
        Assert.Contains((layout.Names.Length, layout.Rows.Length), new[] { (sockets.Length, 0), (0, sockets.Length) });
        var words = layout.Names.AddRange(layout.Rows);
        for (var i = 0; i < words.Length; i++)
        {
            Assert.True(page.IsFree(words[i]), $"{where}: name {i} at {words[i]} is covered or off the page");
            Assert.True(words[i].Size.Y >= (layout.Rows.IsEmpty ? NameSize : 40), $"{where}: name {i} is too low");
            Assert.All(layout.Points, point => Assert.False(words[i].HasPoint(point), $"{where}: name {i} covers a point"));
            for (var j = 0; j < i; j++) Assert.False(words[i].Intersects(words[j]), $"{where}: names {j} and {i} overlap");
        }
    }

    /// <summary>A2. Every part of the catalogue at the opening view, in the middle of the bench and at each edge and corner of the page.</summary>
    [Theory]
    [InlineData(Window.Upright), InlineData(Window.Sideways), InlineData(Window.Wide)]
    public void EveryPartShowsPointsThatCanBePressedAndRead(Window window)
    {
        var (page, tools, view) = Look(window, Hand.Empty);
        var registry = Registry();
        var (lists, places, withPoints) = (0, 0, 0);
        foreach (var id in registry.Definitions.Keys.Order())
        {
            var placed = WorkshopInput.Generic(RuntimeTestServices.Bundle, id, new(1), 0, 3, 0, 0, 0, 0, 1);
            var part = Assert.Single(Draw(registry, new(new(1), WorkshopCadenceSettings.Default(), new(placed))));
            if (part.Sockets.Length == 0) continue;
            withPoints++;
            var centre = Shape(part, page, view).Middle!.Value;
            foreach (var edge in new Vector2[] { new(-1, -1), new(0, -1), new(1, -1), new(-1, 0), new(0, 0), new(1, 0), new(-1, 1), new(0, 1), new(1, 1) })
            {
                // The middle of the part stands 30 units inside the page's edge; the middle case leaves the part where the bench has it.
                var wanted = page.Size / 2 + edge * (page.Size / 2 - new Vector2(30, 30));
                var moved = edge == Vector2.Zero ? Vector2.Zero : wanted - centre;
                var where = $"{id} {window} {edge}";
                var shape = Shape(part, page, view, moved);
                if (shape.Middle is null) continue;
                var sockets = Views(part.Sockets, view, moved);
                var found = BenchPoints.Place(page, tools, shape, sockets, [], []);
                Assert.True(found.HasValue, $"{where}: no room for the points");
                var layout = found.Value;
                AssertLayout(layout, page, sockets, where);
                BenchShape[] bench = [shape with { Middle = layout.Middle }];
                Assert.Equal(new(BenchTarget.Part, 0), BenchPoints.Press(layout.Middle, layout.Points.AsSpan(), bench));
                for (var i = 0; i < sockets.Length; i++)
                    Assert.Equal(new(BenchTarget.Point, i), BenchPoints.Press(layout.Points[i], layout.Points.AsSpan(), bench));
                places++;
                if (layout.Rows.IsEmpty) continue;
                lists++;
                if (edge == Vector2.Zero) output.WriteLine($"{where}: list");
            }
        }
        output.WriteLine($"{window}: {withPoints} parts with points, {places} places, {lists} lists");
        Assert.True(withPoints > 1);
        // On a phone the edges of the page leave no room for the names of every part, so the list was needed.
        if (window != Window.Wide) Assert.True(lists > 0);
    }

    /// <summary>A33. With any movable part selected there is empty bench to tap, and after that tap each neighbour can be selected.</summary>
    [Theory, MemberData(nameof(Lessons))]
    public void ASelectedPartCanBeLeftForAnyNeighbour(string lesson, Window window)
    {
        var (page, tools, view) = Look(window, Hand.Empty);
        var parts = Draw(Registry(), Answer(new(lesson)));
        var shapes = parts.Select(part => Shape(part, page, view)).ToArray();
        for (var part = 0; part < parts.Length; part++)
        {
            Assert.True(shapes[part].Middle.HasValue, $"{parts[part].Title} cannot be seen");
            Assert.Equal(new(BenchTarget.Part, part), BenchPoints.Press(shapes[part].Middle!.Value, [], shapes));
        }
        for (var selected = 0; selected < parts.Length; selected++)
        {
            if (parts[selected].Locked) continue;
            var sockets = Views(parts[selected].Sockets, view);
            var found = BenchPoints.Place(page, tools, shapes[selected], sockets, Others(shapes, selected), []);
            Assert.True(found.HasValue, $"{parts[selected].Title}: no room for the points");
            var layout = found.Value;
            AssertLayout(layout, page, sockets, parts[selected].Title);
            var leaves = 0;
            for (var x = BenchPoints.Reach; x < page.Size.X; x += BenchPoints.Reach)
                for (var y = BenchPoints.Reach; y < page.Size.Y; y += BenchPoints.Reach)
                    if (page.IsFree(new Vector2(x, y)) &&
                        BenchPoints.Press(new(x, y), layout.Points.AsSpan(), shapes).Target == BenchTarget.Bench) leaves++;
            Assert.True(leaves > 0, $"{parts[selected].Title}: no empty bench to tap");
            if (!layout.Rows.IsEmpty) output.WriteLine($"{lesson} {window} {parts[selected].Title}: list");
        }
    }

    /// <summary>A34 and A38. With a strand in hand from each point in turn, a press on the middle of a part is for that part. A part
    /// with several points that fit spreads: each lit point takes its own press, and the middle leads back.</summary>
    [Theory, MemberData(nameof(Lessons))]
    public void APressWithAStrandInHandTakesWhatThePlayerSees(string lesson, Window window)
    {
        var construction = Answer(new(lesson)) with { Connections = WorkshopConnections.Empty };
        if (!PuzzleCatalogue.AllowsConnections(construction.Puzzle)) return;
        var (page, tools, view) = Look(window, Hand.Strand);
        var (nearPage, _, near) = Look(window, Hand.Strand, NearestZoom);
        var parts = Draw(Registry(), construction);
        var shapes = parts.Select(part => Shape(part, page, view)).ToArray();
        LogClosePairs(lesson, window, parts, shapes, part => Shape(part, nearPage with { Size = nearPage.Size * 10, Panels = [] }, near));
        var (strands, spreads) = AssertStrands($"{lesson} {window}", (page, tools, view), parts, shapes, construction);
        output.WriteLine($"{lesson} {window}: {strands} strands, {spreads} spreads");
    }

    /// <summary>A34 and A38 for the parts that no lesson has. Each delivered part stands beside each other one that it may connect to,
    /// with neighbours at the distance that is usual on a phone (34 units).</summary>
    [Theory]
    [InlineData(Window.Upright), InlineData(Window.Sideways)]
    public void EveryPartSpreadsAmongCloseNeighbours(Window window)
    {
        var look = Look(window, Hand.Strand);
        var registry = Registry();
        static WorkshopConstruction Bench(params (PartId Part, float X)[] parts) => new(new(1), WorkshopCadenceSettings.Default(),
            new([.. parts.Select((row, i) => WorkshopInput.Generic(RuntimeTestServices.Bundle, row.Part, new((ulong)i + 1), row.X, 3, 0, 0, 0, 0, 1))]));
        PartId[] connecting = [.. registry.Definitions.Keys.Where(id => DeclaredPorts.Current.Of(id).Length != 0).Order()];
        var drawn = connecting.ToDictionary(id => id, id => Assert.Single(Draw(registry, Bench((id, 0)))));
        var (strands, spreads) = (0, 0);
        foreach (var from in connecting)
            foreach (var to in connecting)
            {
                DrawnPart[] parts = [Moved(drawn[from], 1, -2), Moved(drawn[to], 2, 2)];
                var target = Shape(parts[1], look.Page, look.View).Middle!.Value;
                BenchShape[] shapes = [.. parts.Select(part => Shape(part, look.Page, look.View)),
                    .. new Vector2[] { new(34, 0), new(0, 34), new(0, -34), new(-24, 24) }.Select(step => Square(look.Page, target + step, 5))];
                var (more, spread) = AssertStrands($"{window}, {from} to {to}", look, parts, shapes, Bench((from, -2), (to, 2)));
                (strands, spreads) = (strands + more, spreads + spread);
            }
        output.WriteLine($"{window}: {connecting.Length} parts, {strands} strands, {spreads} spreads");
        Assert.True(spreads > 0);
    }

    private static DrawnPart Moved(DrawnPart part, ulong id, float x)
    {
        var step = new Vector3(x, 0, 0);
        return part with
        {
            Id = new(id), Origin = part.Origin + step, Drawn = [.. part.Drawn.Select(corner => corner + step)],
            Sockets = [.. part.Sockets.Select(socket => socket with { End = new(new(id), socket.End.Socket), At = socket.At + step })]
        };
    }

    private (int Strands, int Spreads) AssertStrands(string bench, (BenchPage Page, float ToolsTop, View View) look, DrawnPart[] parts,
        BenchShape[] shapes, WorkshopConstruction construction)
    {
        var (page, tools, view) = look;
        var admission = ConnectionAdmission.Prepare(RuntimeTestServices.Core.Supply, construction);
        var (strands, spreads) = (0, 0);
        for (var start = 0; start < parts.Length; start++)
        {
            if (parts[start].Sockets.Length == 0) continue;
            var resting = BenchPoints.Place(page, tools, shapes[start], Views(parts[start].Sockets, view), Others(shapes, start), []);
            Assert.True(resting.HasValue, $"{parts[start].Title}: no room for the points");
            for (var held = 0; held < parts[start].Sockets.Length; held++)
            {
                strands++;
                var from = $"{bench}, {parts[start].Title}: {parts[start].Sockets[held].Name}";
                var fits = admission.Offers(parts[start].Sockets[held].End).Where(offer => offer.Answer.Fits).Select(offer => offer.Other).ToHashSet();
                Vector2[] lit = [.. resting.Value.Points.Where((_, i) => fits.Contains(parts[start].Sockets[i].End))];
                Vector2[] standing = [.. lit.Append(resting.Value.Points[held]).Distinct()];
                for (var i = 0; i < lit.Length; i++) AssertTakes(new(BenchTarget.Point, i), lit[i], lit, shapes, from);
                for (var part = 0; part < parts.Length; part++)
                {
                    var where = $"{from} to {parts[part].Title}";
                    var middle = shapes[part].Middle!.Value;
                    if (BenchPoints.Press(middle, lit, shapes).Target == BenchTarget.Point)
                        output.WriteLine($"{where}: the middle is covered by a point of the starting part");
                    else AssertTakes(new(BenchTarget.Part, part), middle, lit, shapes, where);
                    DrawnSocket[] fitting = [.. parts[part].Sockets.Where(socket => fits.Contains(socket.End))];
                    if (part == start || fitting.Length < 2) continue;
                    spreads++;
                    var sockets = Views(fitting, view);
                    var found = BenchPoints.Place(page, tools, shapes[part], sockets, Others(shapes, part), standing);
                    Assert.True(found.HasValue, $"{where}: no room to spread");
                    var spread = found.Value;
                    AssertLayout(spread, page, sockets, where);
                    Vector2[] all = [.. spread.Points, .. lit];
                    for (var i = 0; i < all.Length; i++) AssertTakes(new(BenchTarget.Point, i), all[i], all, shapes, where);
                    BenchShape[] shown = [.. shapes];
                    shown[part] = shapes[part] with { Middle = spread.Middle };
                    AssertTakes(new(BenchTarget.Part, part), spread.Middle, all, shown, where);
                    if (!spread.Rows.IsEmpty) output.WriteLine($"{where}: list");
                }
            }
        }
        return (strands, spreads);
    }

    private static void AssertTakes(BenchPress expected, Vector2 at, Vector2[] points, BenchShape[] shapes, string where)
    {
        var press = BenchPoints.Press(at, points, shapes);
        Assert.True(press == expected, $"{where}: the press at {at} takes {press}, not {expected}");
    }

    private void LogClosePairs(string lesson, Window window, DrawnPart[] parts, BenchShape[] shapes, Func<DrawnPart, BenchShape> nearest)
    {
        for (var a = 0; a < parts.Length; a++)
            for (var b = 0; b < a; b++)
            {
                var distance = shapes[a].Middle!.Value.DistanceTo(shapes[b].Middle!.Value);
                if (distance >= TooClose) continue;
                var apart = Middle(nearest(parts[a])).DistanceTo(Middle(nearest(parts[b])));
                output.WriteLine($"{lesson} {window}: {parts[a].Title} and {parts[b].Title} are {distance:0} apart, {apart:0} at the nearest zoom");
            }
        static Vector2 Middle(BenchShape shape) => shape.Outline.Aggregate((a, b) => a + b) / shape.Outline.Length;
    }

    private static readonly BenchPage Clear = new(new(400, 700), []);
    private static readonly Vector2 Centre = new(200, 350);
    private static readonly SocketView Above = new(Centre + new Vector2(0, -8), new(60, 20));
    private static BenchShape Square(BenchPage page, Vector2 middle, float half) => BenchPoints.Shape(page,
        [middle + new Vector2(-half, -half), middle + new Vector2(half, -half), middle + new Vector2(half, half), middle + new Vector2(-half, half)]);

    [Theory]
    [InlineData(10, 48)] // A small part: half a finger of its own, and half a finger of the point.
    [InlineData(60, 80)] // A large part: its outline and 20 units.
    public void APointStandsOnTheSideOfItsSocketOutsideTheOutline(float half, float distance)
    {
        var point = Assert.Single(BenchPoints.Place(Clear, 600, Square(Clear, Centre, half), [Above], [], [])!.Value.Points);
        Assert.Equal(Centre.X, point.X, 1f);
        Assert.Equal(Centre.Y - distance, point.Y, 1f);
    }

    [Fact]
    public void APointLeavesAPlaceUnderAPanel()
    {
        var panel = new Rect2(Centre.X - 40, 250, 80, 80);
        var page = Clear.With(panel);
        Assert.False(panel.HasPoint(Assert.Single(BenchPoints.Place(page, 600, Square(page, Centre, 10), [Above], [], [])!.Value.Points)));
    }

    [Fact]
    public void APointLeavesTheMiddleOfANeighbourButKeepsItsSide()
    {
        var neighbour = Centre + new Vector2(0, -48);
        var point = Assert.Single(BenchPoints.Place(Clear, 600, Square(Clear, Centre, 10), [Above], [neighbour], [])!.Value.Points);
        Assert.True(point.DistanceTo(neighbour) >= BenchPoints.Reach);
        Assert.True(point.Y < Centre.Y, "the point left its side");
    }

    /// <summary>A38, the row that shows the difference: where no place is free of other middles, the point the player sees still wins.</summary>
    [Fact]
    public void ALitPointWinsOverTheMiddleOfAPartUnderIt()
    {
        Vector2[] crowd = [.. Enumerable.Range(0, 20).SelectMany(x => Enumerable.Range(0, 35).Select(y => new Vector2(10 + x * 20, 10 + y * 20)))
            .Where(at => at.DistanceTo(Centre) > 30)];
        BenchShape[] parts = [Square(Clear, Centre, 10), .. crowd.Select(at => Square(Clear, at, 5))];
        var layout = BenchPoints.Place(Clear, 600, parts[0], [Above], crowd, [])!.Value;
        Assert.Equal(new(BenchTarget.Point, 0), BenchPoints.Press(layout.Points[0], layout.Points.AsSpan(), parts));
        Assert.Equal(BenchTarget.Part, BenchPoints.Press(layout.Points[0], [], parts).Target);
        Assert.Equal(new(BenchTarget.Part, 0), BenchPoints.Press(layout.Middle, layout.Points.AsSpan(), parts));
    }

    [Theory]
    [InlineData(600, 2, false)]
    [InlineData(150, 4, true)] // Only two rows fit under the top row.
    public void NamesWithoutRoomGiveWayToTheListAboveTheTools(float toolsTop, int count, bool besideEachOther)
    {
        var name = Above with { Name = new(500, 20) };
        var layout = BenchPoints.Place(Clear, toolsTop, Square(Clear, Centre, 10), Enumerable.Repeat(name, count).ToArray(), [], [])!.Value;
        Assert.Empty(layout.Names);
        Assert.Equal(count, layout.Rows.Length);
        Assert.All(layout.Rows, row => Assert.True(row.End.Y <= toolsTop && row.Position.Y >= 52, "the list covers the tools or the top row"));
        Assert.Equal(besideEachOther, layout.Rows.Select(row => row.Position.X).Distinct().Count() > 1);
    }

    [Fact]
    public void TheMiddleOfAHalfHiddenPartIsWhereItCanBeSeen()
    {
        var page = Clear.With(new(Centre.X - 5, 0, 200, 700));
        var half = Square(page, Centre, 40).Middle;
        Assert.True(half?.X < Centre.X - 5);
        Assert.Null(Square(page, Centre + new Vector2(80, 0), 10).Middle);
    }
}
