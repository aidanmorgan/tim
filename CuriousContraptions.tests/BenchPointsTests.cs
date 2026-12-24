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
    /// <summary>The windows of 412 × 915, 915 × 412, 740 × 360, 568 × 320, 320 × 568 and 1440 × 900 CSS pixels.</summary>
    public enum Window { Upright, Sideways, LowSideways, SmallSideways, SmallUpright, Wide }
    private enum Hand { Empty, Strand }

    // The names are written 14 units high (visual-and-ux-design.md).
    private const int NameSize = 14;
    private const float OpeningZoom = 16.6f, NearestZoom = 8f, FarthestZoom = 22f;
    private const float TooClose = 16;

    /// <summary>The camera of the opening view (visual-and-ux-design.md, "Orthographic Camera"). A page with a standing parts panel
    /// moves the bench aside; a page with a drawer moves it down by half its top row, so that the row hides no part.</summary>
    private sealed record View(Vector2 Page, float Zoom, bool Drawer, float Turned = 0)
    {
        private static readonly Vector3 Focus = new(0, 1.9f, 0);
        private static readonly Basis Camera = Basis.FromEuler(new(-.48f, .6f, 0));

        public Vector2 On(Vector3 point)
        {
            var seen = Basis.FromEuler(new(-.48f, .6f + Turned, 0)).Inverse() * (point - Focus);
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
        var page = window switch
        {
            Window.Upright => new Vector2(412, 915),
            Window.Sideways => new(915, 412),
            Window.LowSideways => new(740, 360),
            Window.SmallSideways => new(568, 320),
            Window.SmallUpright => new(320, 568),
            _ => throw new ArgumentOutOfRangeException(nameof(window))
        } / 1.2f;
        // The Run row and the status line stand clear of the place of the parts drawer where both fit side by side.
        var clear = page.X >= 600 ? 236f : 8f;
        var words = MathF.Min(480, page.X - clear - 8);
        var middle = MathF.Max(page.X / 2, clear + words / 2);
        var run = new Rect2(middle - 60, page.Y - 92, 200, 46);
        var row = hand == Hand.Empty ? ToolRow.Place(page, run, 5) : ToolRow.Place(page, run, 1, ToolRow.CancelWidth);
        return (new(page, [new(8, 8, 44, 44), new(60, 8, MathF.Min(350, page.X - 174), 44), new(page.X - 106, 8, 98, 44),
            row.Run, new(middle - words / 2, page.Y - 38, words, 30), .. row.Tools]), row.Tools[0].Position.Y, new(page, zoom, true));
    }

    /// <summary>A14 and A25. Nothing leaves the page or covers another control, with every number of tools, with Cancel, and with a panel
    /// open; and Run stands still while the tools come and go.</summary>
    [Theory]
    [InlineData(Window.Upright), InlineData(Window.Sideways), InlineData(Window.LowSideways), InlineData(Window.SmallSideways), InlineData(Window.SmallUpright)]
    public void TheToolsAndRunStandOnThePageAndCoverNothing(Window window)
    {
        var (seen, _, _) = Look(window, Hand.Empty);
        var run = seen.Panels[3];
        foreach (var (count, width) in new[] { (1, ToolRow.ToolWidth), (3, ToolRow.ToolWidth), (4, ToolRow.ToolWidth), (5, ToolRow.ToolWidth), (1, ToolRow.CancelWidth) })
        {
            var row = ToolRow.Place(seen.Size, run, count, width);
            Assert.Equal(run, row.Run);
            Assert.Equal(count, row.Tools.Length);
            Assert.All(row.Tools, tool => Assert.True(tool.Size.X >= ToolRow.NarrowestTool && tool.Size.Y >= 40));
            Rect2[] all = [.. seen.Panels.Take(5), .. row.Tools, new(8, 60, 220, row.PanelsEnd - 60)];
            for (var i = 0; i < all.Length; i++)
            {
                Assert.True(new Rect2(Vector2.Zero, seen.Size).Encloses(all[i]), $"{all[i]} leaves the page {seen.Size}");
                for (var j = 0; j < i; j++) Assert.False(all[i].Intersects(all[j].Grow(-.01f)), $"{all[i]} covers {all[j]}");
            }
        }
        output.WriteLine($"{window}: {seen.Size}, tools {ToolRow.Place(seen.Size, run, 5).Tools[0]}, Run {run}");
    }

    /// <summary>Failure excluded: on some narrow pages rounding leaves five tools no place, and selecting a part throws.</summary>
    [Fact]
    public void TheToolsFindAPlaceOnEveryNarrowPage()
    {
        for (var pixels = 240; pixels <= 460; pixels++)
            for (var count = 1; count <= 5; count++)
            {
                var width = pixels / 1.2f;
                var row = ToolRow.Place(new(width, 763), new(width / 2 - 60, 671, 200, 46), count);
                Assert.Equal(count, row.Tools.Length);
                Assert.InRange(row.Tools[0].Position.X, 8, width);
                Assert.InRange(row.Tools[^1].End.X, 0, width - 7.9f);
            }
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
        [.. sockets.Select(socket => new SocketView(view.On(socket.At) + moved, BenchDrawing.NameBox(socket.Name, view.Page.X)))];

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
        if (layout.List is { } list)
        {
            // The list stands for all points, or the player could not tell which of them are missing.
            Assert.Empty(layout.Points);
            Assert.True(page.IsFree(list) && list.Size.Y >= 40, $"{where}: the list at {list} is covered, off the page or too low");
            Assert.True(layout.Middle is not { } part || !list.HasPoint(part), $"{where}: the list covers the part");
            return;
        }
        Assert.Equal(Enumerable.Range(0, sockets.Length), layout.Points.Select(point => point.Socket));
        for (var i = 0; i < sockets.Length; i++)
        {
            var (_, at, name) = layout.Points[i];
            Assert.True(page.IsFree(at), $"{where}: point {i} at {at} cannot be pressed");
            // 0.5 less than 48: the places are worked out with sines, and a press cannot tell so little.
            Assert.True(at.DistanceTo(layout.Middle!.Value) >= 47.5f, $"{where}: point {i} takes the middle of its part");
            Assert.True(page.IsFree(name), $"{where}: name {i} at {name} is covered or off the page");
            Assert.True(name.Size.Y >= NameSize, $"{where}: name {i} is too low");
            Assert.All(layout.Points, point => Assert.False(name.HasPoint(point.At), $"{where}: name {i} covers a point"));
            for (var j = 0; j < i; j++)
            {
                Assert.True(at.DistanceTo(layout.Points[j].At) >= 47.5f, $"{where}: points {j} and {i} are too close");
                Assert.False(name.Intersects(layout.Points[j].Name), $"{where}: names {j} and {i} overlap");
            }
        }
    }

    private static Vector2[] Places(PointLayout layout) => [.. layout.Points.Select(point => point.At)];

    /// <summary>A2. Every part of the catalogue at the opening view, in the middle of the bench and at each edge and corner of the page.</summary>
    [Theory]
    [InlineData(Window.Upright), InlineData(Window.Sideways), InlineData(Window.Wide)]
    [InlineData(Window.LowSideways), InlineData(Window.SmallSideways), InlineData(Window.SmallUpright)]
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
                var sockets = Views(part.Sockets, view, moved);
                var layout = BenchPoints.Place(page, tools, shape, sockets, [], []);
                AssertLayout(layout, page, sockets, where);
                var points = Places(layout);
                if (shape.Middle is { } middle) Assert.Equal(new(BenchTarget.Part, 0), BenchPoints.Press(middle, points, [shape]));
                for (var i = 0; i < points.Length; i++) Assert.Equal(new(BenchTarget.Point, i), BenchPoints.Press(points[i], points, [shape]));
                places++;
                if (layout.List is null) continue;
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
            var layout = BenchPoints.Place(page, tools, shapes[selected], sockets, Others(shapes, selected), []);
            AssertLayout(layout, page, sockets, parts[selected].Title);
            // The list covers the bench like a panel.
            var bench = layout.List is { } list ? page with { Panels = page.Panels.Add(list) } : page;
            var leaves = 0;
            for (var x = BenchPoints.Reach; x < page.Size.X; x += BenchPoints.Reach)
                for (var y = BenchPoints.Reach; y < page.Size.Y; y += BenchPoints.Reach)
                    if (bench.IsFree(new Vector2(x, y)) &&
                        BenchPoints.Press(new(x, y), Places(layout), shapes).Target == BenchTarget.Bench) leaves++;
            Assert.True(leaves > 0, $"{parts[selected].Title}: no empty bench to tap");
            if (layout.List.HasValue) output.WriteLine($"{lesson} {window} {parts[selected].Title}: list");
        }
    }

    /// <summary>On the pages smaller than the two phones every part of every lesson can be connected too. The log names the parts that the
    /// controls hide at the opening view.</summary>
    [Theory]
    [InlineData(Window.LowSideways), InlineData(Window.SmallSideways), InlineData(Window.SmallUpright)]
    public void EveryPartOfALessonShowsItsSocketsOnTheSmallestPages(Window window)
    {
        var (page, tools, view) = Look(window, Hand.Empty);
        var registry = Registry();
        foreach (var lesson in PuzzleCatalogue.Playable)
        {
            var parts = Draw(registry, Answer(lesson));
            var shapes = parts.Select(part => Shape(part, page, view)).ToArray();
            for (var part = 0; part < parts.Length; part++)
            {
                var where = $"{lesson.Value} {window}: {parts[part].Title}";
                if (shapes[part].Middle is null)
                {
                    // Turning alone, as one finger does, or zooming alone brings it into sight.
                    var turns = Enumerable.Range(-6, 13).Select(step => view with { Turned = Mathf.DegToRad(15 * step) });
                    var seen = turns.Append(view with { Zoom = FarthestZoom }).Append(view with { Zoom = NearestZoom })
                        .Where(look => Shape(parts[part], page, look).Middle.HasValue).ToArray();
                    output.WriteLine($"{where} is hidden; seen after {string.Join(", ", seen.Select(look => $"{Mathf.RadToDeg(look.Turned):0} degrees at {look.Zoom}"))}");
                    Assert.True(seen.Length > 0, $"{where} stays hidden");
                }
                var sockets = Views(parts[part].Sockets, view);
                AssertLayout(BenchPoints.Place(page, tools, shapes[part], sockets, Others(shapes, part), []), page, sockets, where);
            }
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
        var (strands, spreads, _) = AssertStrands($"{lesson} {window}", (page, tools, view), parts, shapes, construction);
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
        var (strands, spreads, lists) = (0, 0, 0);
        foreach (var from in connecting)
            foreach (var to in connecting)
            {
                DrawnPart[] parts = [Moved(drawn[from], 1, -2), Moved(drawn[to], 2, 2)];
                var target = Shape(parts[1], look.Page, look.View).Middle!.Value;
                BenchShape[] shapes = [.. parts.Select(part => Shape(part, look.Page, look.View)),
                    .. new Vector2[] { new(34, 0), new(0, 34), new(0, -34), new(-24, 24) }.Select(step => Square(look.Page, target + step, 5))];
                var (more, spread, list) = AssertStrands($"{window}, {from} to {to}", look, parts, shapes, Bench((from, -2), (to, 2)));
                (strands, spreads, lists) = (strands + more, spreads + spread, lists + list);
            }
        output.WriteLine($"{window}: {connecting.Length} parts, {strands} strands, {spreads} spreads, {lists} of them as a list");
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

    private static (int Strands, int Spreads, int Lists) AssertStrands(string bench, (BenchPage Page, float ToolsTop, View View) look, DrawnPart[] parts,
        BenchShape[] shapes, WorkshopConstruction construction)
    {
        var (page, tools, view) = look;
        var admission = ConnectionAdmission.Prepare(RuntimeTestServices.Core.Supply, construction);
        var (strands, spreads, lists) = (0, 0, 0);
        for (var start = 0; start < parts.Length; start++)
        {
            if (parts[start].Sockets.Length == 0) continue;
            var resting = BenchPoints.Place(page, tools, shapes[start], Views(parts[start].Sockets, view), Others(shapes, start), []);
            for (var held = 0; held < parts[start].Sockets.Length; held++)
            {
                strands++;
                var from = $"{bench}, {parts[start].Title}: {parts[start].Sockets[held].Name}";
                var fits = admission.Offers(parts[start].Sockets[held].End).Where(offer => offer.Answer.Fits).Select(offer => offer.Other).ToHashSet();
                Vector2[] lit = [.. resting.Points.Where(point => fits.Contains(parts[start].Sockets[point.Socket].End)).Select(point => point.At)];
                Vector2[] standing = [.. resting.Points.Where(point => point.Socket == held).Select(point => point.At).Concat(lit).Distinct()];
                for (var i = 0; i < lit.Length; i++) AssertTakes(new(BenchTarget.Point, i), lit[i], lit, shapes, from);
                for (var part = 0; part < parts.Length; part++)
                {
                    var where = $"{from} to {parts[part].Title}";
                    var middle = shapes[part].Middle!.Value;
                    AssertTakes(new(BenchTarget.Part, part), middle, lit, shapes, where);
                    DrawnSocket[] fitting = [.. parts[part].Sockets.Where(socket => fits.Contains(socket.End))];
                    if (part == start || fitting.Length < 2) continue;
                    spreads++;
                    var sockets = Views(fitting, view);
                    var spread = BenchPoints.Place(page, tools, shapes[part], sockets, Others(shapes, part), standing);
                    AssertLayout(spread, page, sockets, where);
                    Vector2[] all = [.. Places(spread), .. lit];
                    for (var i = 0; i < all.Length; i++) AssertTakes(new(BenchTarget.Point, i), all[i], all, shapes, where);
                    AssertTakes(new(BenchTarget.Part, part), middle, all, shapes, where);
                    if (spread.List is not { } list) continue;
                    lists++;
                    Assert.All(standing, at => Assert.False(list.HasPoint(at), $"{where}: the list covers a point that stands"));
                }
            }
        }
        return (strands, spreads, lists);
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
    // A name that fits nowhere, so the list is needed.
    private static readonly SocketView Unnamed = Above with { Name = new(1000, 20) };
    private static PointLayout Place(BenchPage page, BenchShape part, SocketView[] sockets, Vector2[]? others = null) =>
        BenchPoints.Place(page, 600, part, sockets, others, []);
    private static BenchShape Square(BenchPage page, Vector2 middle, float half) => BenchPoints.Shape(page,
        [middle + new Vector2(-half, -half), middle + new Vector2(half, -half), middle + new Vector2(half, half), middle + new Vector2(-half, half)]);

    [Theory]
    [InlineData(10, 48)] // A small part: half a finger of its own, and half a finger of the point.
    [InlineData(60, 80)] // A large part: its outline and 20 units.
    public void APointStandsOnTheSideOfItsSocketOutsideTheOutline(float half, float distance)
    {
        var point = Assert.Single(Place(Clear, Square(Clear, Centre, half), [Above]).Points).At;
        Assert.Equal(Centre.X, point.X, 1f);
        Assert.Equal(Centre.Y - distance, point.Y, 1f);
    }

    [Fact]
    public void APointLeavesAPlaceUnderAPanel()
    {
        var panel = new Rect2(Centre.X - 40, 250, 80, 80);
        var page = Clear with { Panels = [panel] };
        Assert.False(panel.HasPoint(Assert.Single(Place(page, Square(page, Centre, 10), [Above]).Points).At));
    }

    [Fact]
    public void APointLeavesTheMiddleOfANeighbourButKeepsItsSide()
    {
        var neighbour = Centre + new Vector2(0, -48);
        var point = Assert.Single(Place(Clear, Square(Clear, Centre, 10), [Above], [neighbour]).Points).At;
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
        var points = Places(Place(Clear, parts[0], [Above], crowd));
        var lit = Assert.Single(points);
        Assert.Equal(new(BenchTarget.Point, 0), BenchPoints.Press(lit, points, parts));
        Assert.Equal(BenchTarget.Part, BenchPoints.Press(lit, [], parts).Target);
        Assert.Equal(new(BenchTarget.Part, 0), BenchPoints.Press(Centre, points, parts));
    }

    /// <summary>In the front view parts stand exactly behind each other. The player sees the front one, so the press is for that.</summary>
    [Fact]
    public void AtOneDistanceTheFrontPointAndTheFrontPartAreTaken()
    {
        BenchShape[] parts = [Square(Clear, Centre, 10), Square(Clear, Centre, 30)];
        Assert.Equal(new(BenchTarget.Part, 0), BenchPoints.Press(Centre, [], parts));
        Assert.Equal(new(BenchTarget.Point, 0), BenchPoints.Press(Centre, [Centre, Centre], parts));
    }

    /// <summary>The list shows every row it has room for. It stands clear of the part's middle and of the points of another part, wherever
    /// they are, on the narrowest page too.</summary>
    [Theory]
    [InlineData(267, 470, 325), InlineData(343, 763, 615), InlineData(473, 267, 175), InlineData(762, 343, 251)]
    public void TheListCoversNeitherThePartNorAStandingPoint(float width, float height, float low)
    {
        var page = new BenchPage(new(width, height), [new(0, 0, width, 52), new(0, low, width, height - low)]);
        for (var x = 24f; x < width; x += 24)
            for (var y = 64f; y < low; y += 24)
                foreach (var step in new Vector2[] { new(48, 0), new(-80, 0), new(0, 60) })
                {
                    var middle = new Vector2(x, y);
                    var standing = middle + step;
                    var list = BenchPoints.Place(page, low, Square(page, middle, 10), [Unnamed, Unnamed, Unnamed], [], [standing]).List!.Value;
                    Assert.True(page.IsFree(list), $"{list} leaves the bench of {page.Size}");
                    Assert.False(list.HasPoint(middle) || list.HasPoint(standing), $"{list} covers {middle} or {standing}");
                    Assert.True(list.Size.Y >= BenchPoints.RowHeight);
                }
    }

    /// <summary>On a small sideways phone the only clear place for a list can be between the points. failure: the list covers a point of the
    /// part that the strand comes from, although there is room beside it.</summary>
    [Fact]
    public void AListStandsBetweenThePointsWhereItHasRoom()
    {
        var (page, low, _) = Look(Window.SmallSideways, Hand.Strand);
        Vector2 middle = new(166, 144);
        Vector2[] standing = [new(225, 154), new(313, 165), new(65, 97), new(325, 104)];
        var list = BenchPoints.Place(page, low, Square(page, middle, 10), [Unnamed], [], standing).List!.Value;
        Assert.True(page.IsFree(list), $"{list} leaves the bench");
        Assert.All([middle, .. standing], at => Assert.False(list.HasPoint(at), $"{list} covers {at}"));
    }

    /// <summary>A point is covered only when no place is clear: wherever a search over the whole bench finds one, the list has one too.</summary>
    [Theory]
    [InlineData(Window.Upright), InlineData(Window.Sideways), InlineData(Window.SmallSideways), InlineData(Window.SmallUpright)]
    public void TheListCoversAPointOnlyWhereNoPlaceIsClear(Window window)
    {
        var (page, low, _) = Look(window, Hand.Strand);
        var random = new Random(1);
        Vector2 Somewhere() => new(24 + random.NextSingle() * (page.Size.X - 48), 64 + random.NextSingle() * (low - 88));
        bool Clear(Rect2 list, Vector2[] points) =>
            page.IsFree(list) && list.End.Y <= low && !points.Any(list.Grow(BenchPoints.MarkReach).HasPoint);
        var clear = 0;
        for (var i = 0; i < 200; i++)
        {
            var middle = Somewhere();
            Vector2[] points = [middle, .. Enumerable.Range(0, 5).Select(_ => Somewhere())];
            var list = BenchPoints.Place(page, low, Square(page, middle, 10), [Unnamed], [], points.AsSpan(1)).List!.Value;
            Assert.False(list.HasPoint(middle), $"{list} covers its part at {middle}");
            var found = Enumerable.Range(0, (int)page.Size.X / 4).SelectMany(x => Enumerable.Range(15, (int)low / 4)
                .Select(y => new Rect2(4 * x, 4 * y, list.Size.X, BenchPoints.RowHeight))).Any(place => Clear(place, points));
            if (!found) continue;
            clear++;
            Assert.All(points, at => Assert.False(list.HasPoint(at), $"{list} covers {at} of {string.Join(' ', points)}"));
        }
        output.WriteLine($"{window}: {clear} of 200 have a clear place");
        Assert.InRange(clear, 20, 200);
    }

    /// <summary>The places that are looked at are counted. failure: a part with many sockets at one place, or many points on the page, stops
    /// the page while it looks for a place.</summary>
    [Fact]
    public void TheWorkStaysSmallWithManySocketsAndPoints()
    {
        var page = new BenchPage(new(1000, 1000), []);
        var part = Square(page, page.Size / 2, 10);
        PointLayout Shown(int count) => Place(page, part, [.. Enumerable.Repeat(new SocketView(part.Middle!.Value, new(20, 10)), count)]);
        Assert.Equal(16, Shown(16).Points.Length);
        Assert.InRange(Shown(16).Looks, Shown(8).Looks, 2 * Shown(8).Looks);

        // Nowhere on this page is a list clear of all points, so every place is looked at: beside each point with above or below each.
        int Listed(int copies) => BenchPoints.Place(Clear, 600, Square(Clear, Centre, 10), [Unnamed], [],
            [.. Enumerable.Range(0, 36 * copies).Select(i => new Vector2(i % 3 * 200 + i / 36, i / 3 % 12 * 60))]).Looks;
        Assert.InRange(Listed(2), Listed(1), 4.5 * Listed(1));
    }

    /// <summary>Where other points stand everywhere the list covers some of them, and where the panels leave a strip too narrow for it, a
    /// panel; never the middle of its own part, which would take the part from the player.</summary>
    [Theory]
    [InlineData(70), InlineData(171), InlineData(172), InlineData(273)]
    public void AListWithoutAClearPlaceStillLeavesThePartsMiddleFree(float x)
    {
        const float low = 615;
        var middle = new Vector2(x, low - 28); // Where the lowest row of a list stands.
        var full = new BenchPage(new(343, 763), [new(0, 0, 343, 52), new(0, low, 343, 148)]);
        Vector2[] everywhere = [.. Enumerable.Range(0, 9 * 16).Select(i => new Vector2(i % 9 * 40, i / 9 * 40))];
        var crowded = BenchPoints.Place(full, low, Square(full, middle, 10), [Unnamed], [], everywhere).List!.Value;
        Assert.True(full.IsFree(crowded), "it covers a panel although the bench has room");
        Assert.False(crowded.HasPoint(middle));

        var strip = full with { Panels = [new(0, 0, x - 40, 763), new(x + 40, 0, 343 - x - 40, 763)] };
        Assert.False(BenchPoints.Place(strip, low, Square(strip, middle, 10), [Unnamed], [], []).List!.Value.HasPoint(middle));
    }

    [Theory]
    [InlineData(600, 2, 80)]
    [InlineData(150, 4, 80)] // Only two rows fit under the top row: the list scrolls.
    public void TheListIsAsHighAsItsRowsOrItsRoom(float low, int count, float height) =>
        Assert.Equal(height, BenchPoints.Place(Clear, low, Square(Clear, Centre, 10), Enumerable.Repeat(Unnamed, count).ToArray(), [], []).List!.Value.Size.Y);

    /// <summary>A selected part can always be connected, also when a panel covers it or nothing of it is drawn.</summary>
    [Fact]
    public void APartThatCannotBeSeenShowsItsList()
    {
        var page = Clear with { Panels = [new(Centre.X - 5, 0, 200, 700)] };
        foreach (var hidden in new[] { Square(page, Centre + new Vector2(80, 0), 10), BenchPoints.Shape(page, []) })
        {
            Assert.Null(hidden.Middle);
            Assert.True(page.IsFree(Place(page, hidden, [Above]).List!.Value));
        }
        Assert.Equal(BenchTarget.Bench, BenchPoints.Press(Centre, [], [BenchPoints.Shape(page, [])]).Target);
    }

    /// <summary>While the view moves, the points stay points and the list stays a list, whatever finds room.</summary>
    [Fact]
    public void AMovementOfTheViewKeepsTheFormAndLeavesOutWhatDoesNotFit()
    {
        var part = Square(Clear, Centre, 10);
        SocketView below = new(Centre + new Vector2(0, 8), new(60, 20));
        var points = Place(Clear, part, [Above, below]);
        Assert.Equal(2, points.Points.Length);
        var moved = BenchPoints.Follow(Clear, part, [Unnamed, below], [], [], points);
        Assert.Null(moved.List);
        Assert.Equal(1, Assert.Single(moved.Points).Socket);

        var list = Place(Clear, part, [Unnamed, below]);
        var kept = BenchPoints.Follow(Clear, Square(Clear, Centre + new Vector2(30, 0), 10), [Above, below], [], [], list);
        Assert.Equal(list.List, kept.List);
        Assert.Empty(kept.Points);
    }

    /// <summary>A small turn of the view leaves the point where it is beside its part, and a large one brings it to the socket's new side (A4).</summary>
    [Theory]
    [InlineData(12, false)]
    [InlineData(60, true)]
    public void APointChangesItsSideOnlyWhenItsSocketDoes(float degrees, bool leaves)
    {
        var part = Square(Clear, Centre, 10);
        var first = Place(Clear, part, [Above]);
        var turned = Above with { Socket = Centre + (Above.Socket - Centre).Rotated(Mathf.DegToRad(degrees)) };
        var then = Assert.Single(BenchPoints.Follow(Clear, part, [turned], [], [], first).Points).At;
        Assert.Equal(leaves, then.DistanceTo(Assert.Single(first.Points).At) > 1);
        if (leaves) Assert.True((then - Centre).AngleTo(turned.Socket - Centre) is > -.2f and < .2f);
    }

    [Fact]
    public void TheMiddleOfAHalfHiddenPartIsWhereItCanBeSeen()
    {
        var page = Clear with { Panels = [new(Centre.X - 5, 0, 200, 700)] };
        var half = Square(page, Centre, 40).Middle;
        Assert.True(half?.X < Centre.X - 5);
    }
}
