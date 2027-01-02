using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>The one way in which connections change: what goes and what comes is one change of the machine and one step of Undo.</summary>
public partial class Workshop
{
    /// <summary>Joins these ends, each pair on the machine with those before it.</summary>
    internal Task<bool> JoinAsync(params ImmutableArray<ConnectionPair> joins) => JoinAsync(joins, null);

    /// <summary>Lays one strand, and names it from end to end.</summary>
    /// <param name="rowBegan">The machine before the row of ropes that this one goes on with.</param>
    private Task<bool> JoinAsync(ImmutableArray<ConnectionPair> joins, ConstructionRevision? rowBegan) =>
        EditStrandsAsync([], joins, made => $"Connected: {Sockets.Connected(StrandOf(made.Connections[^1], made).Whole)}.", rowBegan);

    /// <summary>Takes the strand away, a rope with all its legs. One that is gone already is left at that.</summary>
    private async Task<bool> DisconnectAsync(ChosenStrand strand) =>
        World.Construction.Connections.Where(strand.Has).ToArray() is not { Length: > 0 } there ||
        await EditStrandsAsync(there, [], _ => $"Disconnected: {Sockets.Disconnected(strand.Whole)}.");

    /// <summary>Takes connections away and joins ends, as one change. If one pair does not fit, the page says why and nothing has changed.</summary>
    /// <param name="said">The words for the machine with the change.</param>
    private async Task<bool> EditStrandsAsync(IReadOnlyCollection<WorkshopConnection> without, ImmutableArray<ConnectionPair> joins,
        Func<WorkshopConstruction, string> said, ConstructionRevision? rowBegan = null)
    {
        var previous = World.Construction;
        var answer = ConnectionAdmission.Prepare(_core.Supply, previous, [.. without]).Ask(joins.AsSpan());
        if (answer.Refusal is { } refusal)
        {
            Refuse(WhyRefused(refusal));
            return false;
        }
        var next = previous with { Connections = new([.. previous.Connections.Except(without), .. answer.Connections]) };
        if (!await SubmitUndoableConstruction(previous, next, said(next), rowBegan)) return false;
        RefreshSettingsList(); RefreshConnectionArtwork(World.ShownRopes);
        return true;
    }
}
