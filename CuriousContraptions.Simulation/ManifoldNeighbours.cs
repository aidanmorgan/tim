using System;
using System.Collections.Generic;

namespace CuriousContraptions.Simulation;

/// <summary>Which of a substep's manifolds touch a body, so that a contact point asks only the manifolds of the body that it touches.
/// Every point of a manifold has the same two bodies and colliders.</summary>
internal sealed class ManifoldNeighbours
{
    // Each manifold has two links, 2m for its A body and 2m + 1 for its B body, each in that body's chain.
    private const int End = -1;
    private int[] _head = [], _next = [];

    public void Index(List<ContactManifold> manifolds)
    {
        Array.Fill(_head, End);
        if (_next.Length < 2 * manifolds.Count) _next = new int[4 * manifolds.Count];
        for (var m = 0; m < manifolds.Count; m++)
        {
            var point = manifolds[m].Points[0];
            Link(point.A.BodySlot, 2 * m);
            Link(point.B.BodySlot, 2 * m + 1);
        }
    }

    private void Link(int body, int link)
    {
        if (body >= _head.Length)
        {
            var before = _head.Length;
            Array.Resize(ref _head, 2 * body + 1);
            Array.Fill(_head, End, before, _head.Length - before);
        }
        _next[link] = _head[body];
        _head[body] = link;
    }

    /// <summary>The manifolds that touch <paramref name="body"/>.</summary>
    public Chain Of(SimBody body) => new(_next, body.BodySlot < _head.Length ? _head[body.BodySlot] : End);

    public ref struct Chain(ReadOnlySpan<int> next, int head)
    {
        private readonly ReadOnlySpan<int> _next = next;
        private int _following = head;
        private int _link;

        /// <summary>The manifold's index.</summary>
        public readonly int Current => _link / 2;
        public readonly Chain GetEnumerator() => this;

        public bool MoveNext()
        {
            _link = _following;
            if (_link == End) return false;
            _following = _next[_link];
            return true;
        }
    }
}
