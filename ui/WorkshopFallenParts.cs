using System.Collections.Generic;
using System.Linq;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

public partial class Workshop
{
    /// <summary>The parts of the Run <see cref="_fallenEpoch"/> that the player has been told have fallen, each with its name.</summary>
    private readonly Dictionary<GpuBodyId, string> _toldFallen = [];
    private SimulationEpoch _fallenEpoch;
    /// <summary>How much the line had said with the fall of the goal's part and no other.</summary>
    private int _goalFallSaid = -1;

    /// <summary>Says once in a Run of each loose part that it fell off the bench. A machine that has reached its goal says no more.</summary>
    private void TellFallenParts()
    {
        var read = World.WorkshopRead;
        if (read.Epoch != _fallenEpoch) { _toldFallen.Clear(); _fallenEpoch = read.Epoch; }
        if (World.WorkshopPhase is not (WorkshopSimulationPhase.Running or WorkshopSimulationPhase.Paused)) return;
        if (World.GoalPhase == WorkshopGoalPhase.Solved) return;
        var fallen = new List<(GpuBodyId Id, string Title)>();
        for (var index = 0; index < read.Bodies.Count; index++)
        {
            var id = read.Bodies[index].Body.Id;
            if (!IsBelowBench(read.Bodies[index]) || _toldFallen.ContainsKey(id)) continue;
            if (World.Parts.FirstOrDefault(part => part.AuthoredId == id) is { } part && HasFallen(id))
                fallen.Add((id, World.Registry.Definitions[part.PartId].Title));
        }
        if (fallen.Count == 0) return;
        _status.Text = FallWords([.. fallen.Select(part => part.Title)], [.. _toldFallen.Values]);
        if (fallen is [var only] && only.Id == World.Construction.Puzzle.Goal.Body) _goalFallSaid = _status.Said;
        foreach (var (id, title) in fallen) _toldFallen.Add(id, title);
    }

    /// <summary>What the line says of the parts that fall in one frame, after those told before. No fall gives the words that stand there
    /// already, or the player would not notice it.</summary>
    private static string FallWords(string[] fallen, string[] before)
    {
        if (fallen is [var one])
            return before.Count(title => title == one) is > 0 and var earlier
                ? $"Another {one} fell off the bench, {earlier + 1} so far." : $"The {one} fell off the bench.";
        if (fallen is [var first, var second] && first != second && !before.Contains(first) && !before.Contains(second))
            return $"The {first} and the {second} fell off the bench.";
        var all = before.Length == 0 ? "" : $", {before.Length + fallen.Length} so far";
        return $"{fallen.Length} parts fell off the bench{all}.";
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
        (link.Domain == WorkshopConnectionDomain.Rope && !IsCut(World.RopeOf(link).Span));
}
