using System;
using System.Numerics;

namespace CuriousContraptions.Gpu;

/// <summary>A wheel that the rope goes round by nearly a full turn. It lies there as well turning the one way as the other, and it takes the
/// shorter: so its length does not jump when the one becomes shorter than the other.</summary>
public static partial class RopeGeometry
{
    /// <summary>The angle between the legs, in radians, up to which the two ways round are rounded into each other for one wheel between two
    /// ends. In the middle the length is 1/20 of the radius times this short: 2 cm for a .4 m wheel.</summary>
    private const float RoundedAngle = .1f;

    /// <summary>How many wheels of one rope may have two ways at once; each more would double the paths.</summary>
    internal const int MostUndecided = 4;

    /// <summary>Lists the wheels where the other way round may be the shorter one, or is within the rounding of it.</summary>
    private static int FindUndecided(RopeRouteWorkspace workspace, int count)
    {
        var found = 0;
        for (var wheel = 1; wheel <= count && found < MostUndecided; wheel++)
        {
            var state = workspace.Kept[wheel - 1];
            if (!state.GoesFarRound) continue;
            var (before, after) = (Before(workspace, wheel), After(workspace, wheel, count));
            var over = Turning(workspace, before, wheel, after, state) - MathF.Tau;
            var saved = Crossing(workspace, count, before, wheel) + Crossing(workspace, count, wheel, after);
            if (2f * workspace.Radii[wheel] * (RoundedAngle + over) + saved > 0f) workspace.Undecided[found++] = wheel;
        }
        return found;
    }

    /// <summary>The most that the rope can be shorter between two points if a wheel there turned the other way. A piece that crosses over
    /// between two wheels is about 2·R₁·R₂/D longer than one that runs along, and a wheel that is left or taken up then turns the direction to
    /// the next point by up to R₂/D, on 2·R₁. So the bound is twice the first, for every two wheels there.</summary>
    private static float Crossing(RopeRouteWorkspace workspace, int count, int from, int to)
    {
        var most = 0f;
        for (var wheel = Math.Max(1, from); wheel < Math.Min(to, count); wheel++)
            most += 4f * workspace.Radii[wheel] * workspace.Radii[wheel + 1] /
                MathF.Max(Vector3.Distance(workspace.Points[wheel], workspace.Points[wheel + 1]), .5f * (workspace.Radii[wheel] + workspace.Radii[wheel + 1]));
        return most;
    }

    /// <summary>Measures the path with every choice of the undecided wheels, each with the wheels that it lies on, and joins them two by two.
    /// The shortest is the one that the rope keeps and that is drawn.</summary>
    private static float MeasureEitherWay(RopeRouteWorkspace workspace, int count, int undecided, Vector3 terminalA, Vector3 terminalB)
    {
        var paths = 1 << undecided;
        workspace.EnsurePaths(paths, count + 2);
        workspace.Kept.AsSpan(0, count).CopyTo(workspace.Main);
        for (var path = 0; path < paths; path++)
        {
            Take(workspace, count, undecided, path, terminalA, terminalB);
            var length = Measure(workspace, count, terminalA, terminalB);
            workspace.PathLengths[path] = StillRound(workspace, undecided, path) ? length : float.PositiveInfinity;
            workspace.Shortest[path] = path;
            Store(workspace, count, path);
        }
        for (var choice = undecided - 1; choice >= 0; choice--)
            for (var path = 0; path < 1 << choice; path++)
                Join(workspace, count, path, path + (1 << choice), workspace.Undecided[choice], terminalA, terminalB);

        Take(workspace, count, undecided, workspace.Shortest[0], terminalA, terminalB);
        Measure(workspace, count, terminalA, terminalB);
        workspace.PathSlopes.AsSpan(0, count + 2).CopyTo(workspace.TotalSlopes);
        workspace.PathLegs.AsSpan(0, count + 1).CopyTo(workspace.Legs);
        workspace.PathSweeps.AsSpan(0, count).CopyTo(workspace.Sweeps);
        return workspace.PathLengths[0];
    }

    /// <summary>Lays the path on which each undecided wheel whose bit is set in <paramref name="path"/> turns the other way.</summary>
    private static void Take(RopeRouteWorkspace workspace, int count, int undecided, int path, Vector3 terminalA, Vector3 terminalB)
    {
        (workspace.Points[0], workspace.Points[count + 1]) = (terminalA, terminalB);
        workspace.Main.AsSpan(0, count).CopyTo(workspace.Kept);
        for (var choice = 0; choice < undecided; choice++)
        {
            if ((path >> choice & 1) == 0) continue;
            var wheel = workspace.Undecided[choice];
            workspace.Kept[wheel - 1] = workspace.Kept[wheel - 1] with { Normal = -workspace.Kept[wheel - 1].Normal };
            TurnOver(workspace, count, wheel);
        }
        if (path != 0) Settle(workspace, count);
    }

    /// <summary>Whether the rope still goes the far way round every wheel that it turns the other way on. If not, it has come off that wheel
    /// or runs on its other side: a much shorter path, but none that the rope can pass into.</summary>
    private static bool StillRound(RopeRouteWorkspace workspace, int undecided, int path)
    {
        for (var choice = 0; choice < undecided; choice++)
            if ((path >> choice & 1) != 0 && !workspace.Kept[workspace.Undecided[choice] - 1].GoesFarRound) return false;
        return true;
    }

    private static void Store(RopeRouteWorkspace workspace, int count, int path)
    {
        var at = path * (count + 2);
        workspace.TotalSlopes.AsSpan(0, count + 2).CopyTo(workspace.PathSlopes.AsSpan(at));
        workspace.Legs.AsSpan(0, count + 1).CopyTo(workspace.PathLegs.AsSpan(at));
        workspace.Sweeps.AsSpan(0, count).CopyTo(workspace.PathSweeps.AsSpan(at));
    }

    /// <summary>Joins two paths that differ on one wheel into the first: the shorter one, and where they are nearly as long a parabola between
    /// them. What this takes off the length is taken off the arc on that wheel. An end within the wheel's radius gives the two paths only its
    /// weight, as the rest is a half turn whichever way; so the rounding has that weight too, and is gone when the end is at the centre.</summary>
    private static void Join(RopeRouteWorkspace workspace, int count, int path, int other, int wheel, Vector3 terminalA, Vector3 terminalB)
    {
        if (float.IsPositiveInfinity(workspace.PathLengths[other])) return;
        var (at, from) = (path * (count + 2), other * (count + 2));
        var first = EndAt(terminalA, workspace.Points[wheel], workspace.Radii[wheel]);
        var last = EndAt(terminalB, workspace.Points[wheel], workspace.Radii[wheel]);
        var whole = 2f * workspace.Radii[wheel] * RoundedAngle;
        var band = whole * first.Weight * last.Weight;
        var longer = workspace.PathLengths[other] - workspace.PathLengths[path];
        if (longer < 0f) workspace.Shortest[path] = workspace.Shortest[other];
        var share = band > 0f ? Math.Clamp(.5f - .5f * longer / band, 0f, 1f) : 0f;
        for (var i = 0; i < count + 2; i++)
        {
            workspace.PathSlopes[at + i] += share * (workspace.PathSlopes[from + i] - workspace.PathSlopes[at + i]);
            workspace.PathLegs[at + i] += share * (workspace.PathLegs[from + i] - workspace.PathLegs[at + i]);
            workspace.PathSweeps[at + i] += share * (workspace.PathSweeps[from + i] - workspace.PathSweeps[at + i]);
        }
        var rounding = band * share * (1f - share);
        var fadingA = whole * share * (1f - share) * last.Weight * first.Fade * first.Direction;
        var fadingB = whole * share * (1f - share) * first.Weight * last.Fade * last.Direction;
        workspace.PathSlopes[at] -= fadingA;
        workspace.PathSlopes[at + count + 1] -= fadingB;
        workspace.PathSlopes[at + wheel] += fadingA + fadingB;
        workspace.PathSweeps[at + wheel - 1] -= rounding / workspace.Radii[wheel];
        workspace.PathLengths[path] = share < 1f ? workspace.PathLengths[path] + share * longer - rounding : workspace.PathLengths[other];
    }
}
