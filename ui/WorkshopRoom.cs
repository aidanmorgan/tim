using System;
using System.Collections.Generic;
using System.Linq;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

// The room that a part has where it stands (player-experience.md, rule 10.11). A size ends at the edge of the bench. Another part is no
// limit, but the line says so when one part now lies in another.
public partial class Workshop
{
    /// <summary>A size is looked for to this much, and then told and taken in hundredths (m).</summary>
    private const float RoomStep = .001f;
    private const int MostRoomSteps = 24;

    /// <summary>The changed part as the bench has room for it where it stands, and what the page says when a size was cut for that.</summary>
    private (WorkshopGenericInstance Taken, string? Limit) WithinTheBench(WorkshopGenericInstance placed, WorkshopGenericInstance changed)
    {
        var standing = StandAsBefore(placed, changed);
        if (placed.Parameters.Equals(changed.Parameters) || World.Placement.KeepsToBench(placed, standing)) return (standing, null);
        var (sizes, limit) = (new Dictionary<ParameterId, float>(placed.Parameters.ToDictionary()), (string?)null);
        foreach (var descriptor in World.Registry.Definitions[placed.PartId].Parameters)
        {
            var key = new ParameterId(descriptor.Key);
            var (was, asked) = (placed.Parameters[key], changed.Parameters[key]);
            if (was == asked) continue;
            var taken = Room(descriptor.Kind, was, asked, size =>
            {
                sizes[key] = size;
                return World.Placement.KeepsToBench(placed, Standing());
            });
            sizes[key] = taken;
            if (taken != asked) limit = NameOf(descriptor).Here(asked > was, taken);
        }
        return (Standing(), limit);

        WorkshopGenericInstance Standing() => StandAsBefore(placed, changed with { Parameters = new(sizes) });
    }

    /// <summary>The value nearest to the one that is asked for, on the way from the present one, that still fits.</summary>
    private static float Room(ParameterKind kind, float was, float asked, Func<float, bool> fits)
    {
        if (fits(asked)) return asked;
        var digits = kind switch
        {
            ParameterKind.Real => 2,
            ParameterKind.WholeNumber or ParameterKind.Choice => 0,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
        };
        var (good, bad) = (was, asked);
        for (var step = 0; step < MostRoomSteps && MathF.Abs(bad - good) > RoomStep; step++)
        {
            var middle = good + (bad - good) * .5f;
            if (fits(middle)) good = middle;
            else bad = middle;
        }
        var nearest = MathF.Round(good, digits);
        if (!fits(nearest))
        {
            var half = .5f * MathF.Pow(10, -digits);
            nearest = MathF.Round(asked > was ? good - half : good + half, digits);
        }
        return asked > was ? MathF.Max(nearest, was) : MathF.Min(nearest, was);
    }

    /// <summary>What the line says when a changed part lies in others. Null when it lies in none.</summary>
    private string? InsideWords(WorkshopGenericInstance before, WorkshopGenericInstance after)
    {
        var placed = World.Construction.Instances;
        if (World.Placement.Inside(World.Registry.Definitions, placed, before, after) is not { Length: > 0 } others) return null;
        var other = placed.Single(instance => instance.Id == others[0]).PartId;
        var more = others.Length switch { 1 => "", 2 => " and one more part", var all => $" and {all - 1} more parts" };
        return $"The {TitleOf(after.PartId)} now reaches into {(other == after.PartId ? "another" : "the")} {TitleOf(other)}{more}.";
    }

    /// <summary>Says that a size ended at a limit, and behind it what the part lies in now and whether a rope grew.</summary>
    private void SayTheLimit(string limit, string? inside, NumberRow? row) =>
        SayOfANumber(new(inside is null ? limit : $"{limit} {inside}", row, UntilTyped: false));
}
