using Godot;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;

namespace CuriousContraptions;

/// <summary>A straight piece of a drawn strand on the page, in layout units.</summary>
/// <param name="Strand">The number of its strand among the drawn ones.</param>
internal readonly record struct StrandPiece(int Strand, Vector2 From, Vector2 To);

/// <summary>A strand near a place of the page.</summary>
/// <param name="Distance">From the place to the middle line of the strand.</param>
/// <param name="Piece">The piece that is nearest, by its number among all pieces.</param>
/// <param name="Along">How far along that piece its nearest place lies, from 0 to 1.</param>
internal readonly record struct StrandNear(int Strand, float Distance, int Piece, float Along);

/// <summary>Which drawn strands lie at a place of the page, and which of all that lies there a click takes (player-experience.md, rules 2
/// to 5). It knows nothing but places on the page.</summary>
internal static class StrandPicking
{
    /// <summary>How far from a strand over the free bench a click takes it.</summary>
    public const float Reach = 22;
    /// <summary>How far from the edge of a strand in front of a part a click takes it, so that the part stays easy to grab.</summary>
    public const float ReachOverPart = 5;

    /// <summary>The strands within <paramref name="reach"/>, the nearest first and each once.</summary>
    public static ImmutableArray<StrandNear> Near(ReadOnlySpan<StrandPiece> pieces, Vector2 at, float reach)
    {
        var found = new List<StrandNear>();
        for (var i = 0; i < pieces.Length; i++)
        {
            var (strand, from, to) = pieces[i];
            // Most pieces are far away, and this costs far less than the distance.
            if (at.X < Mathf.Min(from.X, to.X) - reach || at.X > Mathf.Max(from.X, to.X) + reach ||
                at.Y < Mathf.Min(from.Y, to.Y) - reach || at.Y > Mathf.Max(from.Y, to.Y) + reach) continue;
            var way = to - from;
            var along = way == Vector2.Zero ? 0 : Mathf.Clamp((at - from).Dot(way) / way.LengthSquared(), 0, 1);
            var distance = at.DistanceTo(from + way * along);
            if (distance > reach) continue;
            var known = found.FindIndex(row => row.Strand == strand);
            if (known < 0) found.Add(new(strand, distance, i, along));
            else if (distance < found[known].Distance) found[known] = new(strand, distance, i, along);
        }
        found.Sort(static (a, b) => a.Distance != b.Distance ? a.Distance.CompareTo(b.Distance) : a.Strand.CompareTo(b.Strand));
        return [.. found];
    }

    /// <summary>What a click takes of all that lies at its place: the first, or what comes after <paramref name="chosen"/> when a click there
    /// has chosen that already. After the last comes the first again.</summary>
    public static T? Next<T>(IReadOnlyList<T> there, T? chosen) where T : class
    {
        if (there.Count == 0) return null;
        for (var i = 0; i < there.Count; i++) if (there[i].Equals(chosen)) return there[(i + 1) % there.Count];
        return there[0];
    }
}
