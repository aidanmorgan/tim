using Godot;
using System;
using System.Collections.Immutable;
using System.Linq;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>How one kind of connection is named and drawn (visual-and-ux-design.md, "Connection Kinds"). The outline and the lines of the
/// symbol lie around the middle of the mark, in layout units. A kind with a gap has two strands that far apart.</summary>
/// <param name="Word">The name of the kind, as on its tool.</param>
/// <param name="Strand">What one connection of the kind is called in a sentence, behind "a", "the" or "every".</param>
internal readonly record struct ConnectionKind(string Word, string Strand, Color Colour, ImmutableArray<Vector2> Outline,
    ImmutableArray<ImmutableArray<Vector2>> Symbol, float StrandWidth, float StrandGap)
{
    /// <summary>In metres. About 50 units of the page show one metre in the opening view, so a finished strand is as thick there as it was in
    /// hand.</summary>
    public float StrandRadius => StrandWidth / 100;
}

/// <summary>The one table of the kinds. It knows no part.</summary>
internal static class ConnectionKinds
{
    // The navy edge of a mark is 2 units wide, half of it outside the outline, which makes the mark 28 wide.
    private const float Reach = 13;

    private static readonly ConnectionKind Power = new("Power", "power wire", new("#de7058"), RoundedSquare(11, 4),
        [[new(2, -8), new(-4, 1), new(4, -1), new(-2, 8)]], 7, 0);
    private static readonly ConnectionKind Signal = new("Signal", "signal wire", new("#f7cb52"), Polygon(4, 0),
        [Arc(new(-5, 0), 1, 0, 360), Arc(new(-5, 0), 5, -45, 45), Arc(new(-5, 0), 9, -40, 40)], 3, 0);
    private static readonly ConnectionKind Rope = new("Rope", "rope", new("#9c743f"), Polygon(32, 0),
        [[new(-4, -9), .. Arc(new(0, 2), 5, -35, 215), new(4, -9)]], 5, 0);
    private static readonly ConnectionKind Belt = new("Belt", "belt", new("#293954"), Polygon(6, 0),
        [Arc(Vector2.Zero, 4.5f, -190, 60), [new(6, 4.2f), new(2.25f, 3.9f), new(3.9f, .5f)]], 2, 7);

    /// <summary>The kinds in the order of their tools and of the keys that take them.</summary>
    public static ImmutableArray<WorkshopConnectionDomain> InToolOrder { get; } =
        [WorkshopConnectionDomain.Rope, WorkshopConnectionDomain.Electrical, WorkshopConnectionDomain.Activation, WorkshopConnectionDomain.Mechanical];

    public static ConnectionKind Of(WorkshopConnectionDomain domain) => domain switch
    {
        WorkshopConnectionDomain.Electrical => Power,
        WorkshopConnectionDomain.Activation => Signal,
        WorkshopConnectionDomain.Rope => Rope,
        WorkshopConnectionDomain.Mechanical => Belt,
        _ => throw new ArgumentOutOfRangeException(nameof(domain))
    };

    /// <summary>What a row of a part's panel takes away. Every kind but a rope has a side that gives.</summary>
    /// <param name="gives">Whether the part of the panel is the one that gives.</param>
    /// <param name="other">The name of the part at the other end.</param>
    public static string RemoveLabel(WorkshopConnectionDomain domain, bool gives, string other) =>
        $"Remove {Of(domain).Word.ToLowerInvariant()} {(gives || domain == WorkshopConnectionDomain.Rope ? "to" : "from")} {other}";

    private static ImmutableArray<Vector2> Polygon(int corners, float turned) =>
        [.. Enumerable.Range(0, corners).Select(i => Vector2.FromAngle(Mathf.DegToRad(turned + 360f * i / corners)) * Reach)];

    private static ImmutableArray<Vector2> RoundedSquare(float reach, float round) =>
        [.. Enumerable.Range(0, 4).Select(turn => 90 * turn).SelectMany(corner =>
            Arc(new Vector2(reach - round, reach - round).Rotated(Mathf.DegToRad(corner)), round, corner, corner + 90))];

    private static ImmutableArray<Vector2> Arc(Vector2 middle, float radius, float from, float to)
    {
        var steps = Mathf.CeilToInt(Mathf.Abs(to - from) / 15);
        return [.. Enumerable.Range(0, steps + 1).Select(i => middle + Vector2.FromAngle(Mathf.DegToRad(Mathf.Lerp(from, to, (float)i / steps))) * radius)];
    }
}
