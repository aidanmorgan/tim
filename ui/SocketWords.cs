using System;
using System.Linq;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>How the page names the ends of a connection (player-experience.md, rule 2.7): by the part, and by the socket too where the part
/// declares others of the same kind and direction. It reads declarations and knows no part.</summary>
internal sealed class SocketWords(ElementPortCatalogue ports, Func<PartId, string> title, WorkshopInstances parts)
{
    public string Connected(WorkshopConnection link) => $"{Before(Source(link))} to {Whole(Target(link))}";
    public string Disconnected(WorkshopConnection link) => $"{Before(Source(link))} from {Whole(Target(link))}";
    public string WasConnected(WorkshopConnection link) => $"{Before(Source(link))} connected to {Whole(Target(link))}";
    public string WasDisconnected(WorkshopConnection link) => $"{Before(Source(link))} disconnected from {Whole(Target(link))}";

    /// <summary>The row in the panel of one of the two parts. The socket of that part stands behind, in brackets.</summary>
    public string Remove(WorkshopConnection link, GpuBodyId panel)
    {
        var gives = link.Source == panel;
        var (own, other) = gives ? (Source(link), Target(link)) : (Target(link), Source(link));
        var row = ConnectionKinds.RemoveLabel(link.Domain, gives, Whole(other));
        return own.Socket is { } socket ? $"{row} ({socket})" : row;
    }

    /// <summary>One end: the name of its part, and that of its socket where the part's name does not say enough.</summary>
    private readonly record struct End(string Part, string? Socket);

    private End Source(WorkshopConnection link) => EndAt(link.Source, link.Output);
    private End Target(WorkshopConnection link) => EndAt(link.Target, link.Input);

    private End EndAt(GpuBodyId part, PortId socket)
    {
        var kind = parts.Single(row => row.Id == part).PartId;
        var declared = ports.Of(kind).ToArray();
        var taken = declared.Single(port => port.Id == socket);
        var alike = declared.Count(port => port.Domain == taken.Domain && port.Direction == taken.Direction);
        return new(title(kind), alike > 1 ? taken.Presentation.Label : null);
    }

    private static string Whole(End end) => end.Socket is null ? end.Part : $"{end.Part}, {end.Socket}";

    /// <summary>With more of the sentence behind it, a named socket stands between two commas.</summary>
    private static string Before(End end) => end.Socket is null ? end.Part : $"{end.Part}, {end.Socket},";
}
