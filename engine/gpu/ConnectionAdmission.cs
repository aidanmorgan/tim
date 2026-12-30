using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>One end of a connection: a part and one of its sockets. A part without any sockets is named with no socket.</summary>
public readonly record struct ConnectionEnd(GpuBodyId Part, PortId Socket);

/// <summary>Two ends to join, in either order.</summary>
public readonly record struct ConnectionPair(ConnectionEnd One, ConnectionEnd Other);

/// <summary>Which end of a refused connection the cause lies with, by the refusal's own order of its ends.</summary>
public enum ConnectionFault : uint { Neither = 0, First = 1, Second = 2 }

/// <summary>Why a connection does not fit. The end that gives (<c>PortDirection.Output</c>) is first; where not exactly one end gives, the
/// end with the lower part identity, then the lower socket id. <see cref="Connections"/> and <see cref="Parts"/> are what is in the
/// way: the connections that hold the place with the parts at their other ends, or the parts of a loop, or the one part, perhaps
/// further down the wire, that the connection would harm. It has no text.</summary>
public sealed record ConnectionRefusal(WorkshopEditRejection Cause, ConnectionEnd First, ConnectionEnd Second, ConnectionFault Fault,
    ImmutableArray<WorkshopConnection> Connections, ImmutableArray<GpuBodyId> Parts);

/// <summary>What the engine answers: the connections as the machine would store them, or why they do not fit.</summary>
public readonly record struct ConnectionAnswer(ImmutableArray<WorkshopConnection> Connections, ConnectionRefusal? Refusal)
{
    public bool Fits => Refusal is null;
}

/// <summary>The answer for one socket opposite the one in hand.</summary>
public readonly record struct ConnectionOffer(ConnectionEnd Other, ConnectionAnswer Answer);

/// <summary>The one question of what fits: this construction, minus these connections, plus those. It is prepared once and changes
/// nothing; the commit of an edit, a save or a lesson asks the same question of each of its connections (<see cref="Require"/>). An
/// answer holds for the parts as they are placed.</summary>
public sealed class ConnectionAdmission
{
    private readonly ISupplyQueries _supply;
    private readonly WorkshopInstances _instances;
    private readonly WorkshopConnections _connections;
    private readonly ConnectionMachine _machine;
    private readonly bool _allowed;

    private ConnectionAdmission(ISupplyQueries supply, WorkshopInstances instances, WorkshopConnections connections, bool allowed)
    {
        (_supply, _instances, _connections, _allowed) = (supply, instances, connections, allowed);
        _machine = new(supply, instances, connections);
    }

    /// <summary>Prepares the question for an admitted construction with <paramref name="without"/> taken away.</summary>
    public static ConnectionAdmission Prepare(ISupplyQueries supply, WorkshopConstruction construction,
        params ReadOnlySpan<WorkshopConnection> without)
    {
        var connections = construction.Connections;
        foreach (var link in without) connections = connections.Without(link);
        return new(supply, construction.Instances, connections, PuzzleCatalogue.AllowsConnections(construction.Puzzle));
    }

    /// <summary>Whether these ends can be joined, each pair on the machine with those before it: the first that does not fit answers for
    /// all.</summary>
    public ConnectionAnswer Ask(params ReadOnlySpan<ConnectionPair> joins)
    {
        var machine = joins.Length > 1 ? new ConnectionMachine(_supply, _instances, _connections) : _machine;
        var links = ImmutableArray.CreateBuilder<WorkshopConnection>(joins.Length);
        for (var i = 0; i < joins.Length; i++)
        {
            var answer = machine.Ask(joins[i], _allowed);
            if (!answer.Fits) return answer;
            links.AddRange(answer.Connections);
            if (i + 1 < joins.Length) machine.Add(answer.Connections[0]);
        }
        return new(links.MoveToImmutable(), null);
    }

    /// <summary>The answer for every socket of the machine opposite the one in hand, part by part. Each is worked out when it is taken, so
    /// a slow page can take them in portions.</summary>
    public IEnumerable<ConnectionOffer> Offers(ConnectionEnd held) =>
        _machine.Ends.Select(other => new ConnectionOffer(other, _machine.Ask(new(held, other), _allowed)));

    /// <summary>Why this end takes no further connection, whatever is at the other end; null while it may take one.</summary>
    public WorkshopEditRejection? Full(ConnectionEnd end) => _machine.Full(end);

    /// <summary>What letting go on a part means: every connection to one of its sockets that fits, or else the cause of the socket that
    /// came nearest to fitting, the first declared one between equals.</summary>
    public ConnectionAnswer Drop(ConnectionEnd held, GpuBodyId part)
    {
        var answers = _machine.EndsOf(part).Select(other => _machine.Ask(new(held, other), _allowed)).ToArray();
        ImmutableArray<WorkshopConnection> fitting = [.. answers.Where(answer => answer.Fits).SelectMany(answer => answer.Connections)];
        return fitting.IsEmpty ? answers.MaxBy(answer => ConnectionCauses.Place(answer.Refusal!.Cause)) : new(fitting, null);
    }

    /// <summary>The commit: the empty machine plus each connection in stored order. The first that does not fit refuses the edit.</summary>
    internal static void Require(ISupplyQueries supply, WorkshopInstances instances, WorkshopConnections connections, bool allowed)
    {
        ArgumentNullException.ThrowIfNull(instances);
        var machine = new ConnectionMachine(supply, instances, WorkshopConnections.Empty);
        foreach (var link in connections)
        {
            if (machine.Refusal(link, allowed) is { } refusal)
                throw new WorkshopEditRejectedException(refusal, ConnectionCauses.Text(refusal.Cause));
            machine.Add(link);
        }
    }
}

/// <summary>Every cause a connection is refused for, in the order it is asked, with the words for the player. The place decides which of a
/// part's sockets came nearest to fitting. The words name no part until PLAY-CONNECT-3.</summary>
internal static class ConnectionCauses
{
    private static readonly ImmutableArray<(WorkshopEditRejection Cause, string Text)> Ordered =
    [
        (WorkshopEditRejection.MalformedConnection, "That cannot be connected."),
        (WorkshopEditRejection.ConnectionsNotAllowed, "This puzzle is solved without connections."),
        (WorkshopEditRejection.PartHasNoSocket, "This part has nothing to connect."),
        (WorkshopEditRejection.SocketKindDiffers, "This part takes something else."),
        (WorkshopEditRejection.SocketDirectionSame, "Both of these give, or both take. One has to do the other."),
        (WorkshopEditRejection.InactivePort, "This part is not set to use that. Look in its settings."),
        (WorkshopEditRejection.SamePart, "A rope or a belt joins two different parts."),
        (WorkshopEditRejection.LevelDrivesLevelInputOnly, "This needs a short signal. That one stays on."),
        (WorkshopEditRejection.PulseIntoLevelInput, "This needs a signal that stays on."),
        (WorkshopEditRejection.AlreadyConnected, "These are already connected."),
        (WorkshopEditRejection.PowerInputSupplied, "This part already gets power."),
        (WorkshopEditRejection.DriveInputTaken, "Something already turns this part."),
        (WorkshopEditRejection.DriveOutputTaken, "This part already turns another."),
        (WorkshopEditRejection.RopeEndTaken, "A rope is already tied here."),
        (WorkshopEditRejection.LevelInputFollowsOneLevel, "This already follows a signal that stays on."),
        (WorkshopEditRejection.LevelIntoPulsedInput, "This already gets short signals. One that stays on needs it alone."),
        (WorkshopEditRejection.RopeTooShort, "These are too close for a rope."),
        (WorkshopEditRejection.RopeTooLong, "These are too far apart for a rope."),
        (WorkshopEditRejection.RopeClosesRing, "A rope needs two ends."),
        (WorkshopEditRejection.RopeMeetsBodyTwice, "A rope can meet a part only once."),
        (WorkshopEditRejection.NonmonotoneFeedback, "This wire would make a loop that never stops switching. Connect it to another part."),
        (WorkshopEditRejection.SecondPowerSource, "This would bring a second power source to a part that takes only one."),
        (WorkshopEditRejection.StoreRouteTarget, "A part further along this wire cannot run on stored power."),
    ];

    public static bool Has(WorkshopEditRejection cause) => Ordered.Any(row => row.Cause == cause);

    public static int Place(WorkshopEditRejection cause)
    {
        for (var i = 0; i < Ordered.Length; i++) if (Ordered[i].Cause == cause) return i;
        throw new ArgumentOutOfRangeException(nameof(cause), cause, "Not a cause of a refused connection.");
    }

    public static string Text(WorkshopEditRejection cause) => Ordered[Place(cause)].Text;
}
