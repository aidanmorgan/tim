using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>Main-owned graph admission using declared roles, independent of package identities.</summary>
public static class RopeTopology
{
    public readonly record struct Endpoint(GpuBodyId Body, PortId Socket) : IComparable<Endpoint>
    {
        public static bool operator <(Endpoint left, Endpoint right) => left.CompareTo(right) < 0;
        public static bool operator >(Endpoint left, Endpoint right) => left.CompareTo(right) > 0;
        public static bool operator <=(Endpoint left, Endpoint right) => left.CompareTo(right) <= 0;
        public static bool operator >=(Endpoint left, Endpoint right) => left.CompareTo(right) >= 0;
        public int CompareTo(Endpoint other)
        {
            var body = Body.Value.CompareTo(other.Body.Value);
            return body == 0 ? Socket.CompareTo(other.Socket) : body;
        }
    }

    /// <summary>What a rope finds at one endpoint: how it holds there, and which body of the part it holds.</summary>
    public readonly record struct Attachment(RopeAttachmentRole Role, PackageBodyIndex Body);

    public sealed record Route(Endpoint[] Attachments, WorkshopConnection[] Spans, bool Complete)
    {
        public float MaximumLength => Spans.Sum(span => span.RopeLength!.Value);
    }

    /// <summary>Why one more span does not fit the ropes, the endpoint that is full if that is why, and the spans and parts in the
    /// way.</summary>
    public readonly record struct SpanRefusal(WorkshopEditRejection Cause, Endpoint? Full, ImmutableArray<WorkshopConnection> Spans,
        ImmutableArray<GpuBodyId> Parts);

    /// <summary>The rope laws, asked of one more span (<see cref="Refusal"/>) on the ropes laid so far (<see cref="Add"/>). A span that
    /// does not fit these fits no larger set, so a whole set is admitted exactly when each span fits those before it.</summary>
    public sealed class Admission(Func<Endpoint, Attachment> attachment)
    {
        internal const float Shortest = .05f;
        internal const float Longest = 200f;
        private readonly SortedDictionary<Endpoint, List<WorkshopConnection>> _adjacent = [];

        internal IReadOnlyDictionary<Endpoint, List<WorkshopConnection>> Adjacent => _adjacent;

        /// <summary>Why <paramref name="span"/> does not fit the present ropes; null when it fits. The ropes do not change.</summary>
        public SpanRefusal? Refusal(WorkshopConnection span)
        {
            var a = new Endpoint(span.Source, span.Output);
            var b = new Endpoint(span.Target, span.Input);
            if ((Full(a) ?? Full(b)) is { } full) return full;
            if (!(span.RopeLength >= Shortest)) return new(WorkshopEditRejection.RopeTooShort, null, [], []);
            if (span.RopeLength > Longest) return new(WorkshopEditRejection.RopeTooLong, null, [], []);
            var first = Rope(a);
            if (first.Contains(b))
                return new(WorkshopEditRejection.RopeClosesRing, null, [], [.. first.Select(end => end.Body).Distinct().OrderBy(part => part.Value)]);
            var met = new HashSet<(GpuBodyId, PackageBodyIndex)>();
            foreach (var end in first.Concat(Rope(b)))
                if (!met.Add((end.Body, attachment(end).Body))) return new(WorkshopEditRejection.RopeMeetsBodyTwice, null, [], [end.Body]);
            return null;
        }

        /// <summary>Adds a span that <see cref="Refusal"/> admits.</summary>
        public void Add(WorkshopConnection span)
        {
            if (Refusal(span) is { } refusal)
                throw new WorkshopEditRejectedException(refusal.Cause, "This rope does not fit the ropes before it.");
            Of(new(span.Source, span.Output)).Add(span);
            Of(new(span.Target, span.Input)).Add(span);
        }

        private List<WorkshopConnection> Of(Endpoint endpoint)
        {
            if (!_adjacent.TryGetValue(endpoint, out var spans)) _adjacent.Add(endpoint, spans = []);
            return spans;
        }

        /// <summary>Why no further span fits this endpoint; null while it has room. An end holds one rope and a guide two.</summary>
        public SpanRefusal? Full(Endpoint endpoint) => _adjacent.TryGetValue(endpoint, out var spans) &&
            spans.Count >= (attachment(endpoint).Role == RopeAttachmentRole.Guide ? 2 : 1)
            ? new(WorkshopEditRejection.RopeEndTaken, endpoint, [.. spans],
                [.. spans.Select(span => Other(span, endpoint).Body).Distinct().OrderBy(part => part.Value)])
            : null;

        /// <summary>The endpoints of the rope that <paramref name="end"/> is an end of, from that end to the other; itself alone where no
        /// rope is.</summary>
        private List<Endpoint> Rope(Endpoint end)
        {
            var points = new List<Endpoint> { end };
            WorkshopConnection? last = null;
            while (_adjacent.TryGetValue(points[^1], out var spans) && spans.Exists(span => span != last))
            {
                last = spans.Find(span => span != last);
                points.Add(Other(last.Value, points[^1]));
            }
            return points;
        }
    }

    private static Endpoint Other(WorkshopConnection span, Endpoint end) =>
        span.Source == end.Body && span.Output == end.Socket ? new(span.Target, span.Input) : new(span.Source, span.Output);

    public static Route[] Compile(IEnumerable<WorkshopConnection> connections, Func<Endpoint, Attachment> attachment)
    {
        var admission = new Admission(attachment);
        foreach (var span in connections.Where(link => link.Domain == WorkshopConnectionDomain.Rope)) admission.Add(span);
        var visited = new HashSet<WorkshopConnection>();
        var routes = new List<Route>();
        foreach (var (endpoint, links) in admission.Adjacent)
        {
            if (links.Count != 1 || visited.Contains(links[0])) continue;
            var points = new List<Endpoint> { endpoint };
            var spans = new List<WorkshopConnection>();
            while (admission.Adjacent[points[^1]].Where(span => !visited.Contains(span)).ToArray() is [var next, ..])
            {
                visited.Add(next);
                spans.Add(next);
                points.Add(Other(next, points[^1]));
            }
            var complete = attachment(points[0]).Role != RopeAttachmentRole.Guide && attachment(points[^1]).Role != RopeAttachmentRole.Guide;
            routes.Add(new(points.ToArray(), spans.ToArray(), complete));
        }
        return routes.ToArray();
    }
}
