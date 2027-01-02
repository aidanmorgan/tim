using System.Numerics;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Simulation.Rows;

/// <summary>A taut strand resists being turned where it is held (Constraints §4, strand friction): with at most the moment
/// lever × tension (N·m) against the turning of what holds it relative to the strand's own straight piece. The lever (m) is declared for
/// each place (<see cref="StrandHold"/>), and the law never asks what holds the strand. Each place is a <c>Coulomb</c> block over the
/// span's own row, so the friction only ever takes energy, fades with the tension and is 0 on a slack strand. A body that turns with its
/// strand, as a pendulum does, meets none of it.</summary>
internal static class StrandFriction
{
    /// <summary>The block that resists twist is the strand's first; the blocks of its places follow.</summary>
    private const int TwistPlace = 0;

    /// <summary>A place that holds the strand: its body, the point where the straight piece begins, and its lever (m). A wheel resists
    /// one turning, out of <paramref name="Plane"/>, given by the normal of the strand's plane on it: along the wheel the strand runs
    /// free. An end, with no plane, resists every turning across the strand.</summary>
    private readonly record struct Holder(SimBody Body, Vector3 Point, float Lever, Vector3 Plane);

    /// <summary>Adds the friction rows of a taut route whose path is <paramref name="path"/> and whose span row is
    /// <paramref name="span"/>.</summary>
    public static void Add(RowTable table, SimTensileRoute route, int slot, int span, EvaluatedRopeRoute path, ref int nextBlock)
    {
        var arcs = path.Arcs.Span;
        var start = new Holder(route.A, route.PointA, route.HoldA, Vector3.Zero);
        var place = TwistPlace + 1;
        for (var i = 0; i <= arcs.Length; i++)
        {
            if (i < arcs.Length && !(arcs[i].Sweep > 0f)) continue;
            var end = i < arcs.Length
                ? new Holder(route.Guides[i].Body, arcs[i].Entry, route.Guides[i].Hold, arcs[i].Normal)
                : new Holder(route.B, route.PointB, route.HoldB, Vector3.Zero);
            Held(table, slot, span, place++, start, end, ref nextBlock);
            Held(table, slot, span, place++, end, start, ref nextBlock);
            if (i < arcs.Length) start = end with { Point = arcs[i].Exit };
        }
        Twist(table, route, slot, span, arcs, ref nextBlock);
    }

    /// <summary>The friction of <paramref name="held"/> against the straight piece that leads from it to <paramref name="far"/>. The
    /// piece turns with the line between its two points, so for a turning about e the row's velocity is
    /// ω_held·e − (v_far − v_held)·(e × u)/L, u the piece's direction and L its length (m). Its forces and moments add up to nothing.
    /// A piece no longer than the lever is left alone: on it the friction would push harder than the strand pulls.</summary>
    private static void Held(RowTable table, int slot, int span, int place, Holder held, Holder far, ref int nextBlock)
    {
        var way = far.Point - held.Point;
        var length = way.Length();
        if (!(held.Lever > 0f) || !(length > held.Lever)) return;
        way /= length;
        var block = nextBlock++;
        if (held.Plane != Vector3.Zero)
        {
            Turning(table, slot, span, place, 0, held, far, way, length, Vector3.Normalize(Vector3.Cross(way, held.Plane)), block);
            return;
        }
        var least = Vector3.Abs(way);
        var across = least.X <= least.Y && least.X <= least.Z ? Vector3.UnitX : least.Y <= least.Z ? Vector3.UnitY : Vector3.UnitZ;
        var first = Vector3.Normalize(Vector3.Cross(way, across));
        Turning(table, slot, span, place, 0, held, far, way, length, first, block);
        Turning(table, slot, span, place, 1, held, far, way, length, Vector3.Cross(way, first), block);
    }

    private static void Turning(RowTable table, int slot, int span, int place, int index, Holder held, Holder far, Vector3 way,
        float length, Vector3 axis, int block)
    {
        Open(table, slot, span, place, index, held.Lever, way, block);
        var push = Vector3.Cross(axis, way) / length;
        BodyEntries.Add(table, held.Body, push, axis + Vector3.Cross(held.Point - held.Body.CentreOfMass, push));
        BodyEntries.Add(table, far.Body, -push, -Vector3.Cross(far.Point - far.Body.CentreOfMass, push));
    }

    /// <summary>The friction against twist: the turning of the two ends against each other, each about its own piece of the strand. The
    /// strand winds up between them and rubs in itself, by the lever of the end that grips it more. A wheel between them that turns the
    /// strand takes the moment that its turning leaves over.</summary>
    private static void Twist(RowTable table, SimTensileRoute route, int slot, int span, ReadOnlySpan<RouteGuideArc> arcs, ref int nextBlock)
    {
        var lever = MathF.Max(route.HoldA, route.HoldB);
        if (!(lever > 0f)) return;
        var r = Open(table, slot, span, TwistPlace, 0, lever, Vector3.Zero, nextBlock++);
        var (body, from, before) = (route.A, route.PointA, Vector3.Zero);
        for (var i = 0; i <= arcs.Length; i++)
        {
            if (i < arcs.Length && !(arcs[i].Sweep > 0f)) continue;
            var way = (i < arcs.Length ? arcs[i].Entry : route.PointB) - from;
            var length = way.Length();
            way = length > 0f ? way / length : before;
            if (before == Vector3.Zero) table.PatchNormal[r] = way;
            BodyEntries.Add(table, body, Vector3.Zero, way - before);
            (body, from, before) = i < arcs.Length ? (route.Guides[i].Body, arcs[i].Exit, way) : (route.B, route.PointB, way);
        }
        BodyEntries.Add(table, route.B, Vector3.Zero, -before);
    }

    private static int Open(RowTable table, int slot, int span, int place, int index, float lever, Vector3 way, int block)
    {
        var pair = ((ulong)slot << 32) | (uint)place;
        var r = table.Add(new(RowFamily.StrandFriction, RowSourceTable.Spans, (ulong)slot, pair, index, 0),
            new(RowSourceTable.Spans, (ulong)slot, pair, index + 1, 0), RowSoftness.Rigid, RowBoundKind.Coulomb,
            RowPasses.Relax | RowPasses.PostBounce | RowPasses.Kick);
        table.Coefficient[r] = lever;
        table.CoulombBlock[r] = block;
        table.PatchNormal[r] = way;
        table.AddNormalRow(span, 1f);
        return r;
    }
}
