using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>What a press on the bench takes, and where the marks of the points stand (player-experience.md, rules 1 and 5; PLAY-TOOLS: T5,
/// T9 and T13). Everything here is worked out from places on the page alone.</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class BenchPointsTests(ITestOutputHelper output)
{
    private static readonly BenchPage Clear = new(new(1366, 650), []);
    private static readonly Vector2 Centre = new(700, 320);

    private static BenchShape Square(BenchPage page, Vector2 middle, float half) => BenchPoints.Shape(page,
        [middle + new Vector2(-half, -half), middle + new Vector2(half, -half), middle + new Vector2(half, half), middle + new Vector2(-half, half)]);

    /// <summary>A press beside a mark is for the mark, also over the middle of a part. failure: the player presses a lit point and the part
    /// behind it takes the press.</summary>
    [Fact]
    public void AMarkWinsOverThePartUnderIt()
    {
        BenchShape[] parts = [Square(Clear, Centre, 30)];
        Vector2[] marks = [Centre + new Vector2(20, 0)];
        Assert.Equal(new(BenchTarget.Point, 0), BenchPoints.Press(Centre, marks, parts));
        Assert.Equal(new(BenchTarget.Part, 0), BenchPoints.Press(Centre - new Vector2(10, 0), marks, parts));
        Assert.Equal(new(BenchTarget.Part, 0), BenchPoints.Press(Centre, [], parts));
    }

    /// <summary>A small part is taken 20 units from its middle and not 40, a large one on its outline. failure: a small ball cannot be
    /// hit, or a press on the empty bench takes the nearest part.</summary>
    [Fact]
    public void APressTakesWhatLiesUnderItOrCloseToItsMiddle()
    {
        BenchShape[] parts = [Square(Clear, Centre, 6), Square(Clear, Centre + new Vector2(300, 0), 60)];
        Assert.Equal(new(BenchTarget.Part, 0), BenchPoints.Press(Centre + new Vector2(20, 0), [], parts));
        Assert.Equal(BenchTarget.Bench, BenchPoints.Press(Centre + new Vector2(40, 0), [], parts).Target);
        Assert.Equal(new(BenchTarget.Part, 1), BenchPoints.Press(Centre + new Vector2(245, 0), [], parts));
        Assert.Equal(BenchTarget.Bench, BenchPoints.Press(Centre + new Vector2(200, 0), [], parts).Target);
    }

    /// <summary>In the front view parts stand exactly behind each other. The player sees the front one, so the press is for that.</summary>
    [Fact]
    public void AtOneDistanceTheFrontPointAndTheFrontPartAreTaken()
    {
        BenchShape[] parts = [Square(Clear, Centre, 10), Square(Clear, Centre, 30)];
        Assert.Equal(new(BenchTarget.Part, 0), BenchPoints.Press(Centre, [], parts));
        Assert.Equal(new(BenchTarget.Point, 0), BenchPoints.Press(Centre, [Centre, Centre], parts));
    }

    /// <summary>failure: a part half behind a panel cannot be pressed, because its middle lies under the panel.</summary>
    [Fact]
    public void TheMiddleOfAHalfHiddenPartIsWhereItCanBeSeen()
    {
        var page = Clear with { Panels = [new(Centre.X - 5, 0, 300, 650)] };
        Assert.True(Square(page, Centre, 40).Middle?.X < Centre.X - 5);
        Assert.Null(Square(page, Centre + new Vector2(80, 0), 10).Middle);
        Assert.Equal(BenchTarget.Bench, BenchPoints.Press(Centre, [], [BenchPoints.Shape(page, [])]).Target);
    }

    /// <summary>A mark with room stands on its socket, and one that a panel covers is not shown. failure: the player presses Goal and starts
    /// a rope behind it.</summary>
    [Fact]
    public void AMarkStandsOnItsSocketAndNeverUnderAPanel()
    {
        var page = Clear with { Panels = [new(0, 0, 300, 650)] };
        var mark = Assert.Single(SocketMarks.Place(page, [new(0, Centre), new(1, new(150, 200)), new(1, new(1400, 200))]));
        Assert.Equal(Centre, mark.At);
        Assert.Equal([0], mark.Sockets);
    }

    /// <summary>T9. Every delivered part beside every other, their middles 34 units apart, with the points of each kind. failure: of two
    /// points on top of each other the player can only reach one.</summary>
    [Fact]
    public void EveryPointOfCloseNeighboursCanBePressed()
    {
        // The angled view at its opening distance: a metre is about 45 units.
        var turned = Basis.FromEuler(new(-.48f, .6f, 0)).Inverse();
        Vector2 On(System.Numerics.Vector3 at) => turned * new Vector3(at.X, at.Y, at.Z) is var seen ? new Vector2(seen.X, -seen.Y) * 45 : default;
        var ports = DeclaredPorts.Current;
        var (pairs, most) = (0, 0f);
        foreach (var domain in Enum.GetValues<WorkshopConnectionDomain>())
        {
            var parts = TestBundle.Entries.Select(entry => new PartId(entry.Metadata.Id)).Order().Select(id =>
            {
                var part = WorkshopInput.Generic(RuntimeTestServices.Bundle, id, new(1), 0, 3, 0, 0, 0, 0, 1);
                return ports.Of(id).ToArray().Where(port => port.Domain == domain && port.IsAvailable(part)).Select(port => On(ports.LocalPosition(part, port.Id))).ToArray();
            }).Where(sockets => sockets.Length > 0).ToArray();
            Assert.NotEmpty(parts);
            foreach (var one in parts)
                foreach (var other in parts)
                    foreach (var step in new Vector2[] { new(34, 0), new(0, 34) })
                    {
                        pairs++;
                        SocketSpot[] sockets = [.. one.Select(at => new SocketSpot(0, Centre + at)), .. other.Select(at => new SocketSpot(1, Centre + step + at))];
                        var marks = SocketMarks.Place(Clear, sockets);
                        AssertPressable(marks, sockets.Length);
                        most = marks.Where(mark => mark.Sockets.Length == 1).Select(mark => mark.At.DistanceTo(sockets[mark.Sockets[0]].At)).Append(most).Max();
                    }
        }
        output.WriteLine($"{pairs} pairs; the farthest mark stands {most} from its socket");
        Assert.InRange(most, 0, 96.01f);
    }

    /// <summary>Points without room for each become one mark with their number, and have a place each when the player asks for them.
    /// failure: a crowd of points hides one that the player needs.</summary>
    [Fact]
    public void AMarkForSeveralPointsSpreadsThem()
    {
        SocketSpot[] sockets = [.. Enumerable.Repeat(new SocketSpot(0, Centre), 12),
            .. Enumerable.Range(0, 49).Select(i => new SocketSpot(1 + i, Centre + new Vector2(i % 7 - 3, i / 7 - 3) * 50 + new Vector2(25, 25)))];
        var together = SocketMarks.Place(Clear, sockets);
        AssertPressable(together, sockets.Length);
        Assert.Equal(Enumerable.Range(0, 12), Assert.Single(together, mark => mark.Sockets.Length > 1).Sockets);

        var spread = SocketMarks.Place(Clear, sockets, spread: 0);
        AssertPressable(spread, sockets.Length);
        Assert.All(Enumerable.Range(0, 12), socket => Assert.Single(spread, mark => mark.Sockets is [var only] && only == socket));
    }

    /// <summary>Names stand beside their marks and cover neither a mark nor each other. failure: the player cannot read which point is
    /// which.</summary>
    [Fact]
    public void TheNamesOfAPartStandClearOfEachOther()
    {
        SocketSpot[] sockets = [.. Enumerable.Range(0, 4).Select(i => new SocketSpot(0, Centre + new Vector2(i % 2 * 20, i / 2 * 20)))];
        var marks = SocketMarks.Place(Clear, sockets, spread: 0);
        var names = SocketMarks.Names(Clear, marks, Enumerable.Range(0, 4).Select(i => new NameWish(i, new(150, 26))).ToArray());
        AssertReadable(Clear, marks, names, "four points in a square");
    }

    /// <summary>P7. The names of every part with several points of a kind, from the opening angle all round, from above, from below and from the
    /// front, in the middle of the page and at its edge. failure: on the Reload shuttle "Send" covers "Power in", or a name stands at the
    /// mark of another point.</summary>
    [Fact]
    public void TheNamesOfEveryPartCanBeReadFromEveryAngle()
    {
        var angles = Enumerable.Range(0, 8).SelectMany(turn => new[] { .48f, 1.1f, -.2f }.Select(rise => (Turn: .6f + turn * MathF.PI / 4, Rise: rise)))
            .Append((Turn: 0f, Rise: 0f)).ToArray();
        var ports = DeclaredPorts.Current;
        var (seen, inTheCorner) = (0, 0);
        foreach (var entry in TestBundle.Entries)
            foreach (var domain in Enum.GetValues<WorkshopConnectionDomain>())
            {
                var part = WorkshopInput.Generic(RuntimeTestServices.Bundle, new(entry.Metadata.Id), new(1), 0, 3, 0, 0, 0, 0, 1);
                var own = ports.Of(part.PartId).ToArray().Where(port => port.Domain == domain && port.IsAvailable(part)).ToArray();
                if (own.Length < 2) continue;
                foreach (var (turn, rise) in angles)
                    foreach (var middle in new Vector2[] { Centre, new(Clear.Size.X - 60, 60) })
                    {
                        var turned = Basis.FromEuler(new(-rise, turn, 0)).Inverse();
                        SocketSpot[] sockets = [.. own.Select(port =>
                        {
                            var at = ports.LocalPosition(part, port.Id);
                            var on = turned * new Vector3(at.X, at.Y, at.Z);
                            return new SocketSpot(0, middle + new Vector2(on.X, -on.Y) * 45);
                        })];
                        var marks = SocketMarks.Place(Clear, sockets, spread: 0);
                        // About as large as the page writes them: a letter is 8 units wide.
                        var words = marks.Select((mark, i) => (i, Socket: mark.Sockets[0])).Select(row =>
                            new NameWish(row.i, new(12 + 8 * $"{entry.Metadata.DisplayName}: {own[row.Socket].Presentation.Label}".Length, 26))).ToArray();
                        var where = $"{entry.Metadata.Id}, {domain}, turned {turn}, from {rise}, at {middle}";
                        var placed = SocketMarks.Names(Clear, marks, words);
                        AssertReadable(Clear, marks, placed, where);
                        var under = LinesUnderNames(marks, placed);
                        Assert.True(under == 0 || middle != Centre, $"{where}: {under} lines run under another name");
                        inTheCorner += under;
                        seen++;
                    }
            }
        Assert.True(seen > 100, $"only {seen} pictures");
        // In the corner of the page a name can be left without a clear place. The player moves the view.
        output.WriteLine($"{inTheCorner} lines under another name in {seen / 2} pictures in the corner of the page");
    }

    /// <summary>P7. The camera goes once round every part with several points of a kind, half a degree at a time. failure: a name jumps from one
    /// side of its mark to the other and back while the player turns the view, and he loses the one he was reading. A name that never kept its side
    /// did so three times in a turn, and those of the Linear pusher jumped every 16 degrees. It cannot stand still for a whole turn, because the
    /// other marks pass on both of its sides.</summary>
    [Fact]
    public void ANameStaysOnItsSideWhileTheViewTurns()
    {
        // A jump is a move by a line of text, seen from the mark. Two within 5 degrees, a short pull with the mouse, are a flicker.
        const int Steps = 720, Soon = 10, OnceIn30Degrees = 12;
        const float Jump = 24;
        var ports = DeclaredPorts.Current;
        var (names, flickers) = (0, 0);
        foreach (var entry in TestBundle.Entries)
            foreach (var domain in Enum.GetValues<WorkshopConnectionDomain>())
            {
                var part = WorkshopInput.Generic(RuntimeTestServices.Bundle, new(entry.Metadata.Id), new(1), 0, 3, 0, 0, 0, 0, 1);
                var own = ports.Of(part.PartId).ToArray().Where(port => port.Domain == domain && port.IsAvailable(part)).ToArray();
                if (own.Length < 2) continue;
                foreach (var rise in new[] { .35f, .48f, 1.1f })
                {
                    var (stood, kept) = (new Vector2?[own.Length], new int?[own.Length]);
                    var (jumps, last) = (0, new int?[own.Length]);
                    for (var step = 0; step <= Steps; step++)
                    {
                        var turned = Basis.FromEuler(new(-rise, .6f + step * MathF.Tau / Steps, 0)).Inverse();
                        SocketSpot[] sockets = [.. own.Select(port =>
                        {
                            var at = ports.LocalPosition(part, port.Id);
                            var on = turned * new Vector3(at.X, at.Y, at.Z);
                            return new SocketSpot(0, Centre + new Vector2(on.X, -on.Y) * 45);
                        })];
                        var marks = SocketMarks.Place(Clear, sockets, spread: 0);
                        var placed = SocketMarks.Names(Clear, marks, marks.Select((mark, i) =>
                            new NameWish(i, new(12 + 8 * $"{entry.Metadata.DisplayName}: {own[mark.Sockets[0]].Presentation.Label}".Length, 26), kept[i])).ToArray());
                        AssertReadable(Clear, marks, placed, $"{entry.Metadata.Id}, {domain}, from {rise}, step {step}");
                        Assert.Equal(0, LinesUnderNames(marks, placed));
                        for (var i = 0; i < placed.Length; i++)
                        {
                            kept[i] = placed[i].Direction;
                            var beside = placed[i].Place.GetCenter() - marks[i].At;
                            if (stood[i] is { } before && before.DistanceTo(beside) > Jump)
                            {
                                jumps++;
                                if (step - last[i] <= Soon) flickers++;
                                last[i] = step;
                            }
                            stood[i] = beside;
                        }
                    }
                    Assert.True(jumps <= OnceIn30Degrees * own.Length, $"{entry.Metadata.Id}, {domain}, from {rise}: {jumps} jumps of {own.Length} names");
                    names += own.Length;
                }
            }
        output.WriteLine($"{flickers} flickers of {names} names in a full turn each");
        Assert.True(flickers < names, $"{flickers} flickers of {names} names in a full turn each");
    }

    /// <summary>Each name is on the page, over no mark and no other name. One that is not plainly beside its own mark has a line to it.</summary>
    private static void AssertReadable(BenchPage page, IReadOnlyList<SocketMark> marks, IReadOnlyList<SocketName> names, string where)
    {
        static float Away(Rect2 place, Vector2 at) => at.DistanceTo(at.Clamp(place.Position, place.End));
        for (var i = 0; i < names.Count; i++)
        {
            var place = names[i].Place;
            Assert.True(page.IsFree(place), $"{where}: name {i} at {place} is not on the page");
            for (var mark = 0; mark < marks.Count; mark++)
            {
                Assert.True(Away(place, marks[mark].At) >= 14, $"{where}: name {i} at {place} covers the mark at {marks[mark].At}");
                Assert.True(mark == i || names[i].Lead is not null || Away(place, marks[i].At) < Away(place, marks[mark].At),
                    $"{where}: name {i} at {place} stands at the mark {mark}");
            }
            for (var j = 0; j < i; j++) Assert.False(place.Intersects(names[j].Place), $"{where}: {place} covers {names[j].Place}");
            if (names[i].Lead is { } lead) Assert.True(Away(place, lead) < 1, $"{where}: the line to name {i} ends at {lead}, away from {place}");
        }
    }

    /// <summary>How many lines go in under the name of another point. Such a line reads as the line of that one.</summary>
    private static int LinesUnderNames(IReadOnlyList<SocketMark> marks, IReadOnlyList<SocketName> names) =>
        Enumerable.Range(0, names.Count).Count(i => names[i].Lead is { } lead && Enumerable.Range(0, 33).Any(along =>
            Enumerable.Range(0, names.Count).Any(other => other != i && names[other].Place.HasPoint(marks[i].At.Lerp(lead, along / 32f)))));

    /// <summary>Every socket has its mark, and a press on the middle of a mark is for that mark.</summary>
    private static void AssertPressable(IReadOnlyList<SocketMark> marks, int sockets)
    {
        Assert.Equal(Enumerable.Range(0, sockets), marks.SelectMany(mark => mark.Sockets).Order());
        Vector2[] places = [.. marks.Select(mark => mark.At)];
        for (var i = 0; i < places.Length; i++)
        {
            Assert.Equal(new(BenchTarget.Point, i), BenchPoints.Press(places[i], places, []));
            // 48 units give each its own place to press; a little less is the rounding of the sines.
            for (var j = 0; j < i; j++) Assert.True(places[i].DistanceTo(places[j]) >= 47.9f, $"{places[i]} and {places[j]} are too close");
        }
    }
}
