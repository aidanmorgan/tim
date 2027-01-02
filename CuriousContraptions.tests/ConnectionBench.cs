using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>Machines to ask what fits, and the commit's own answer to compare with. It works out the stated order of two ends for itself,
/// from the declared sockets.</summary>
internal static class ConnectionBench
{
    /// <summary>Every delivered part, in name order.</summary>
    public static IReadOnlyList<string> Delivered { get; } = [.. SaveFixture.Elements.Select(part => part.Value).Order(StringComparer.Ordinal)];

    public static WorkshopGenericInstance Part(string part, ulong id, float x = 0, float y = 5, float z = 0, InstanceParameterCollection? parameters = null) =>
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId(part), new(id), x, y, z, 0, 0, 0, 1, parameters);

    /// <summary>These parts, numbered from 1, far enough apart that none touches another: 15 beside each other, 10 rows above each other, and
    /// then the next layer in depth. A place may be 64 m from the middle at most, so there is room for some thousand parts.</summary>
    public static WorkshopGenericInstance[] Parts(params string[] parts) =>
        [.. parts.Select((part, index) => Part(part, (ulong)index + 1, index % 15 * 8 - 56, index / 15 % 10 * 6 + 3, index / 150 * 8))];

    /// <summary>A machine that a fresh engine takes: its own empty bench is revision 1.</summary>
    public static WorkshopConstruction Machine(params WorkshopGenericInstance[] parts) =>
        new(new(2), WorkshopCadenceSettings.Default(), new([.. parts.Cast<IWorkshopInstance>()]));

    public static ConnectionEnd At(ulong part, string socket) => new(new(part), new(socket));

    public static ConnectionAdmission Question(WorkshopConstruction machine, params WorkshopConnection[] without) =>
        ConnectionAdmission.Prepare(RuntimeTestServices.Core.Supply, machine, without);

    /// <summary>The machine with each of these joined, one after the other; each must fit.</summary>
    public static WorkshopConstruction Joined(WorkshopConstruction machine, params (ConnectionEnd One, ConnectionEnd Other)[] joins)
    {
        foreach (var (one, other) in joins)
        {
            var answer = Question(machine).Ask(new ConnectionPair(one, other));
            Assert.True(answer.Fits, $"{one} to {other}: {answer.Refusal}");
            machine = machine with { Connections = machine.Connections.With(Assert.Single(answer.Connections)) };
        }
        return machine;
    }

    /// <summary>The declared sockets of a part; one end without a socket for a part that declares none.</summary>
    public static IEnumerable<ConnectionEnd> Ends(IWorkshopInstance part)
    {
        var ports = DeclaredPorts.Current.Of(part.PartId).ToArray();
        return ports.Length == 0 ? [new(part.Id, default)] : ports.Select(port => new ConnectionEnd(part.Id, port.Id));
    }

    private static WorkshopPort? Port(WorkshopInstances instances, ConnectionEnd end) =>
        DeclaredPorts.Current.Of(instances.Single(part => part.Id == end.Part).PartId).ToArray()
            .Select(port => (WorkshopPort?)port).SingleOrDefault(port => port!.Value.Id == end.Socket);

    /// <summary>The record of two ends in the stated order: the giving end first, else the lower part, then the lower socket; of the kind of
    /// the first socket there is, a rope as long as its ties are apart.</summary>
    public static WorkshopConnection Record(WorkshopInstances instances, ConnectionEnd one, ConnectionEnd other)
    {
        bool Gives(ConnectionEnd end) => Port(instances, end)?.Direction == WorkshopPortDirection.Output;
        var second = Gives(one) != Gives(other) ? Gives(other)
            : one.Part != other.Part ? one.Part.Value > other.Part.Value : one.Socket.CompareTo(other.Socket) > 0;
        var (first, last) = second ? (other, one) : (one, other);
        var domain = (Port(instances, first) ?? Port(instances, last))?.Domain ?? WorkshopConnectionDomain.Activation;
        return domain == WorkshopConnectionDomain.Rope && Port(instances, first)?.Domain == Port(instances, last)?.Domain
            ? RopeSections.Leg(instances, new(first.Part, first.Socket, last.Part, last.Socket, domain))
            : new(first.Part, first.Socket, last.Part, last.Socket, domain, domain == WorkshopConnectionDomain.Rope ? 1f : null);
    }

    /// <summary>What the commit says of a machine: why it refuses a connection of it, or null when it takes it.</summary>
    public static ConnectionRefusal? Commit(WorkshopConstruction machine)
    {
        try { machine.Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle); }
        catch (WorkshopEditRejectedException refused) { return Assert.IsType<ConnectionRefusal>(refused.Connection); }
        return null;
    }

    public static void Same(ConnectionRefusal? expected, ConnectionRefusal? actual, string where)
    {
        if (expected is null || actual is null)
        {
            Assert.True(expected is null && actual is null, $"{where}: {expected?.Cause} and {actual?.Cause}");
            return;
        }
        Assert.True((expected.Cause, expected.First, expected.Second, expected.Fault) == (actual.Cause, actual.First, actual.Second, actual.Fault) &&
            expected.Connections.SequenceEqual(actual.Connections) && expected.Parts.SequenceEqual(actual.Parts), $"{where}: {expected} and {actual}");
    }

    public static void Same(ConnectionAnswer expected, ConnectionAnswer actual, string where)
    {
        Same(expected.Refusal, actual.Refusal, where);
        Assert.True(expected.Connections.SequenceEqual(actual.Connections), where);
    }
}
