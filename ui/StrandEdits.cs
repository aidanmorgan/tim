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
    /// <summary>Lays one strand, each pair on the machine with those before it, and names it from end to end.</summary>
    /// <param name="rowBegan">The machine before the row of ropes that this one goes on with.</param>
    internal Task<bool> JoinAsync(ImmutableArray<ConnectionPair> joins, ConstructionRevision? rowBegan) =>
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
        if (!await SubmitUndoableConstruction(previous, next, said(next), rowBegan: rowBegan)) return false;
        RefreshSettingsList(); RefreshConnectionArtwork(World.ShownRopes);
        return true;
    }
}
