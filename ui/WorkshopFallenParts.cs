using System.Collections.Generic;
using System.Linq;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

public partial class Workshop
{
    /// <summary>The parts of the Run <see cref="_fallenEpoch"/> that the player has been told have fallen.</summary>
    private readonly HashSet<GpuBodyId> _toldFallen = [];
    private SimulationEpoch _fallenEpoch;
    /// <summary>The words of the newest refusal. While they still stand in the status line, no fall is told over them.</summary>
    private string? _readRefusal;

    /// <summary>Says once in a Run of each loose part that it fell off the bench. A machine that has reached its goal says no more.</summary>
    private void TellFallenParts()
    {
        var read = World.WorkshopRead;
        if (read.Epoch != _fallenEpoch) { _toldFallen.Clear(); _fallenEpoch = read.Epoch; }
        if (World.WorkshopPhase is not (WorkshopSimulationPhase.Running or WorkshopSimulationPhase.Paused)) return;
        for (var index = 0; index < read.Bodies.Count; index++)
        {
            var id = read.Bodies[index].Body.Id;
            if (!IsBelowBench(read.Bodies[index]) || _toldFallen.Contains(id)) continue;
            if (World.Parts.FirstOrDefault(part => part.AuthoredId == id) is not { } part || !HasFallen(id)) continue;
            if (World.GoalPhase == WorkshopGoalPhase.Solved) return;
            _toldFallen.Add(id);
            _status.Text = $"The {World.Registry.Definitions[part.PartId].Title} fell off the bench.";
        }
    }

    private static bool IsBelowBench(PhysicsBodyRead body) =>
        (body.Body.Cell.Y + body.Body.Local.Y) / 16f < WorkbenchSolids.Underside.Value;

    /// <summary>Whether the part <paramref name="fallen"/>, and with it every part that a whole rope or a belt ties to it, is loose and is
    /// drawn wholly below the bench. One that hangs over the edge from a part that has not fallen has not fallen either.</summary>
    private bool HasFallen(GpuBodyId fallen)
    {
        var seen = new HashSet<GpuBodyId> { fallen };
        var open = new Queue<GpuBodyId>(seen);
        while (open.TryDequeue(out var id))
        {
            if (!World.WorkshopRead.Bodies.TryGet(id, out var body) || !IsBelowBench(body)) return false;
            if (PlacementShadows.ArtworkBounds(World.Parts.Single(part => part.AuthoredId == id)) is not { } drawn ||
                drawn.End.Y >= WorkbenchSolids.Underside.Value) return false;
            foreach (var link in World.Construction.Connections)
                if ((link.Source == id || link.Target == id) && Ties(link))
                {
                    var other = link.Source == id ? link.Target : link.Source;
                    if (seen.Add(other)) open.Enqueue(other);
                }
        }
        return true;
    }

    private bool Ties(WorkshopConnection link) => link.Domain == WorkshopConnectionDomain.Mechanical ||
        (ConnectionViewOf(link.Domain).RopeSpan && !IsCut(World.RopeOf(link).Span));
}
