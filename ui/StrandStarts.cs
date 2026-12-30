using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>Whether a strand can begin at a point.</summary>
/// <param name="Begins">Some point of another part fits it.</param>
/// <param name="Why">When it cannot begin although a point of another part is of its kind: the refusal that tells the player most. That the
/// point has all that it can hold comes first, and then that the strand would close a loop that never settles.</param>
internal readonly record struct StrandStart(bool Begins, ConnectionRefusal? Why);

/// <summary>Which points of one machine can begin a strand, asked of the one rule of what fits. It is worked out a portion at a time, so that
/// a large machine does not hold up the page.</summary>
internal sealed class StrandStarts(ISupplyQueries supply, WorkshopConstruction machine)
{
    private readonly ConnectionAdmission _admission = ConnectionAdmission.Prepare(supply, machine);
    private readonly Dictionary<ConnectionEnd, Question> _asked = [];

    /// <summary>How many points have been judged.</summary>
    public int Count { get; private set; }

    public bool IsFor(WorkshopConstruction other) =>
        ReferenceEquals(machine.Instances, other.Instances) && ReferenceEquals(machine.Connections, other.Connections);

    /// <summary>What is known of this point; null while it is not judged.</summary>
    public StrandStart? Known(ConnectionEnd start) => _asked.TryGetValue(start, out var question) ? question.Answer : null;

    /// <summary>Goes on with the points that are not judged yet, for about this long, and at least one step.</summary>
    public void Judge(IEnumerable<ConnectionEnd> starts, TimeSpan most)
    {
        var began = Stopwatch.GetTimestamp();
        foreach (var start in starts)
            while (Known(start) is null)
            {
                Step(start);
                if (Stopwatch.GetElapsedTime(began) >= most) return;
            }
    }

    /// <summary>Judges this point now.</summary>
    public StrandStart Answer(ConnectionEnd start)
    {
        while (Known(start) is null) Step(start);
        return Known(start)!.Value;
    }

    private void Step(ConnectionEnd start)
    {
        if (!_asked.TryGetValue(start, out var question))
            _asked.Add(start, question = new(start, HoldsOneRope(start), _admission.Offers(start).GetEnumerator()));
        question.Step();
        if (question.Answer is not null) Count++;
    }

    private bool HoldsOneRope(ConnectionEnd start) => DeclaredPorts.Current
        .Attachment(machine.Instances.Single(part => part.Id == start.Part).PartId, start.Socket).Role is not (RopeAttachmentRole.None or RopeAttachmentRole.Guide);

    /// <summary>One point is asked about the others in their order, until one of another part fits.</summary>
    private sealed class Question(ConnectionEnd start, bool holdsOneRope, IEnumerator<ConnectionOffer> offers)
    {
        private ConnectionRefusal? _full, _loop;

        public StrandStart? Answer { get; private set; }

        public void Step()
        {
            if (!offers.MoveNext()) { Answer = new(false, _full ?? _loop); return; }
            var (other, answer) = offers.Current;
            if (other.Part == start.Part) return;
            if (answer.Refusal is not { } refusal) Answer = new(true, null);
            else if (IsFull(refusal)) _full ??= refusal;
            else if (refusal.Cause == WorkshopEditRejection.NonmonotoneFeedback) _loop ??= refusal;
        }

        /// <summary>Whether this point is the one with no room left. Two ends that are joined already are refused as joined, before anyone asks
        /// for room; a rope end that is joined has none.</summary>
        private bool IsFull(ConnectionRefusal refusal) => refusal.Cause == WorkshopEditRejection.AlreadyConnected ? holdsOneRope
            : !refusal.Connections.IsEmpty && (refusal.Fault == ConnectionFault.First && refusal.First == start ||
                refusal.Fault == ConnectionFault.Second && refusal.Second == start);
    }
}
