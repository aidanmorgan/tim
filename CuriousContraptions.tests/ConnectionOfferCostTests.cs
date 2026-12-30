using System.Diagnostics;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>What it costs to ask what fits, in a machine far larger than a lesson.</summary>
public sealed class ConnectionOfferCostTests(ITestOutputHelper output)
{
    private const int Rounds = 101;

    /// <summary>Four of each part that has a socket and two of each that has none, about 300 sockets. Every giving socket and every tie but
    /// those of the last of the four sets is joined to the first place that takes it.</summary>
    private static (WorkshopConstruction Machine, ulong Free) Large()
    {
        var delivered = ConnectionBench.Delivered;
        string[] socketed = [.. delivered.Where(part => DeclaredPorts.Current.Of(new PartId(part)).Length > 0)];
        var parts = ConnectionBench.Parts([.. delivered, .. socketed, .. delivered, .. socketed]);
        var free = (ulong)(parts.Length - socketed.Length);
        var machine = ConnectionBench.Machine(parts);
        foreach (var end in parts.Where(part => part.Id.Value <= free).SelectMany(part => ConnectionBench.Ends(part)))
        {
            var fitting = ConnectionBench.Question(machine).Offers(end).FirstOrDefault(offer => offer.Answer.Fits && offer.Other.Part.Value <= free);
            if (fitting.Answer.Fits && !fitting.Answer.Connections.IsDefault)
                machine = machine with { Connections = machine.Connections.With(fitting.Answer.Connections[0]) };
        }
        return (machine, free);
    }

    [Fact]
    public void OffersInALargeMachineComeBeforeAPlayerWaitsForThem()
    {
        var (machine, free) = Large();
        output.WriteLine($"{machine.Instances.Count} parts, {machine.Instances.Sum(part => DeclaredPorts.Current.Of(part.PartId).Length)} sockets; " +
            string.Join(", ", machine.Connections.GroupBy(link => link.Domain).OrderBy(kind => kind.Key).Select(kind => $"{kind.Key} {kind.Count()}")));
        Assert.Equal(Enum.GetValues<WorkshopConnectionDomain>(), machine.Connections.Select(link => link.Domain).Distinct().Order());

        foreach (var (part, socket) in new[] { ("battery", "Supply"), ("switch", "ActivationOut"), ("pulley", "Tie"), ("motor", "Drive") })
        {
            var held = new ConnectionEnd(machine.Instances.Last(instance => instance.PartId == new PartId(part)).Id, new(socket));
            Assert.True(held.Part.Value > free);
            var times = new double[Rounds];
            long allocated = 0;
            var fitting = 0;
            for (var round = 0; round < Rounds; round++)
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                var start = Stopwatch.GetTimestamp();
                fitting = ConnectionBench.Question(machine).Offers(held).Count(offer => offer.Answer.Fits);
                times[round] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            }
            Array.Sort(times);
            var median = times[Rounds / 2];
            output.WriteLine($"{part} {socket}: {fitting} fit; median {median:F2} ms, worst {times[^1]:F2} ms, {allocated / 1024} KiB");
            Assert.True(fitting > 0);
            // Visible feedback within 100 ms (docs/design/player-experience.md); a stall guard, not a speed target.
            Assert.True(median < 100, $"{part} {socket}: {median} ms");
        }
    }
}
