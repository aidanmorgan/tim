using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>The condition sets of the five two-input gate packages (BothGate, ElectricalNand, ElectricalNor, ElectricalOr,
/// ElectricalXor), test-local: the first socket is the node's input 0 and the second its input 1.</summary>
[Flags]
public enum GateConditions : byte { Neither = 0, FirstOnly = 1, SecondOnly = 2, Both = FirstOnly | SecondOnly }

/// <summary>The two condition sockets the five two-input gate packages declare.</summary>
internal static class GatePorts
{
    internal static readonly PortId First = new("FirstIn"), Second = new("SecondIn");
}

/// <summary>A two-input gate's committed logic read as its condition set.</summary>
internal static class GateReads
{
    /// <summary>The conditions <paramref name="read"/> reports; the read must name exactly two inputs (a gate package reporting another
    /// count is the defect this rejects).</summary>
    internal static GateConditions Conditions(this ElectricalLogicRead read)
    {
        Assert.Equal(2, read.InputCount);
        return (read.IsPowered(0) ? GateConditions.FirstOnly : GateConditions.Neither) |
            (read.IsPowered(1) ? GateConditions.SecondOnly : GateConditions.Neither);
    }

    /// <summary>A two-input read with the given conditions.</summary>
    internal static ElectricalLogicRead Read(SupplyNodeId node, GpuBodyId owner, GateConditions conditions, bool supplied, bool active) =>
        new(node, owner, 2, ElectricalLogicRead.Words([(conditions & GateConditions.FirstOnly) != 0, (conditions & GateConditions.SecondOnly) != 0]),
            supplied, active);

    /// <summary><paramref name="read"/> with its conditions replaced.</summary>
    internal static ElectricalLogicRead WithConditions(this ElectricalLogicRead read, GateConditions conditions) =>
        Read(read.Node, read.Owner, conditions, read.Supplied, read.Active);
}
