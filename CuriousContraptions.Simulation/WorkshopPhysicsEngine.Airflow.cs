using System;
using System.Collections.Generic;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Simulation;

internal sealed partial class WorkshopPhysicsEngine
{
    private sealed class AirflowBranch
    {
        public int Source;
        /// <summary>The rotary capture whose sample this branch reaches (its index in the substep's captures), −1 for a receiver.</summary>
        public int Capture = -1;
        public SimBody Frame = null!, Receiver = null!;
        public Vector3 Point, Axis;
        public float FlowSpeed, Impulse, Conductance, RelativeVelocity, Alignment;
        private readonly SimBody[] _bodies = new SimBody[4];
        private readonly Vector3[] _linear = new Vector3[4], _angular = new Vector3[4];
        private int _count;
        public ImpulseJacobian Row => new(_bodies.AsSpan(0, _count), _linear.AsSpan(0, _count), _angular.AsSpan(0, _count));

        public void PrepareRow(float pitch, SimConstraintCoordinate? coordinate)
        {
            _count = 0;
            Add(Receiver, Axis, Vector3.Cross(Point - Receiver.CentreOfMass, Axis));
            Add(Frame, -Axis, Vector3.Cross(Point - Frame.CentreOfMass, -Axis));
            if (coordinate is null) return;
            var effort = pitch * Alignment;
            Add(coordinate.A, effort * coordinate.Row.La, effort * coordinate.Row.Aa);
            Add(coordinate.B, effort * coordinate.Row.Lb, effort * coordinate.Row.Ab);
        }

        private void Add(SimBody body, Vector3 linear, Vector3 angular)
        {
            for (var i = 0; i < _count; i++)
                if (_bodies[i] == body) { _linear[i] += linear; _angular[i] += angular; return; }
            _bodies[_count] = body; _linear[_count] = linear; _angular[_count++] = angular;
        }

        public float Rate()
        {
            var rate = 0f;
            for (var i = 0; i < _count; i++)
                if (_bodies[i].Motion == RigidMotionKind.Dynamic)
                    rate += Vector3.Dot(_linear[i], _bodies[i].LinearVelocity) +
                        Vector3.Dot(_angular[i], _bodies[i].AngularVelocity);
            return rate;
        }

        /// <summary>The branch's rate along its row over the substep's window: its dynamic bodies' velocities averaged between the
        /// substep start (<see cref="SimBody.V0"/>, <see cref="SimBody.W0"/>) and now.</summary>
        public float WindowRate()
        {
            var rate = 0f;
            for (var i = 0; i < _count; i++)
                if (_bodies[i].Motion == RigidMotionKind.Dynamic)
                    rate += Vector3.Dot(_linear[i], .5f * (_bodies[i].V0 + _bodies[i].LinearVelocity)) +
                        Vector3.Dot(_angular[i], .5f * (_bodies[i].W0 + _bodies[i].AngularVelocity));
            return rate;
        }
    }
    private List<AirflowBranch> _airflowBranches = [];
    private readonly List<AirflowBranch> _airflowBranchPool = [];

    private AirflowBranch AddAirflowBranch(int source, SimBody frame, SimBody receiver, Vector3 point,
        Vector3 axis, float flow, float impulse)
    {
        var index = _airflowBranches.Count;
        if (index == _airflowBranchPool.Count) _airflowBranchPool.Add(new());
        var branch = _airflowBranchPool[index];
        branch.Source = source; branch.Capture = -1; branch.Frame = frame; branch.Receiver = receiver;
        branch.Point = point; branch.Axis = axis; branch.FlowSpeed = flow;
        branch.Impulse = impulse;
        branch.Conductance = branch.RelativeVelocity = branch.Alignment = 0;
        branch.PrepareRow(0, null);
        _airflowBranches.Add(branch);
        return branch;
    }
    private float[] _airflowImpulses = [];
    /// <summary>The gather's enabled, flowing sources in slot order, each with its branches' run of <see cref="_airflowBranches"/>.</summary>
    private readonly List<(int Source, int Start, int Count)> _airflowSourceRanges = [];

    /// <summary>One sample inside a source's cone, awaiting the source's batched line-of-sight cast: receiver <c>Receiver</c>'s sample
    /// (<c>Capture</c> −1) or rotary capture <c>Capture</c>'s (<c>Receiver</c> −1), at world <c>Point</c>, its declaration at
    /// <c>SampleOffset</c>.</summary>
    private readonly record struct AirflowSampleHit(int Receiver, int Capture, int SampleOffset, Vector3 Point);
    private readonly List<AirflowSampleHit> _airflowHits = [];
    private readonly List<(Vector3 From, Vector3 To)> _airflowSegments = [];
    private readonly QueryResults<SegmentCrossing> _airflowCrossings = new();
    private readonly List<int> _airflowColliders = [];
    private readonly List<int> _airflowReceivers = [];
    /// <summary>The compiled collider→receiver index (each collider slot's receivers, ascending), each receiver's longest declared
    /// sample offset and sampling frame, decoded per tick (ENGINE-SPATIAL-QUERIES D10).</summary>
    private int[] _receiverStart = [], _receiverNext = [], _receiverOf = [], _receiverCollider = [];
    private float[] _receiverSampleLength = [], _receiverReach = [];
    private bool[] _receiverNormalized = [];
    private float _receiverReachMax;

    /// <summary>The tick's collider→receiver index: receivers grouped by their collider slot, ascending, with each one's longest sample
    /// offset |local| and whether its samples scale by the collider's extent.</summary>
    private void DecodeAirflowReceivers(ReadOnlySpan<byte> world, PhysicsWorldLayout layout)
    {
        var rows = layout.AirflowReceivers;
        if (_receiverStart.Length < layout.Colliders + 1)
        {
            _receiverStart = new int[layout.Colliders + 1];
            _receiverNext = new int[layout.Colliders];
        }
        if (_receiverOf.Length < rows)
        {
            _receiverOf = new int[rows]; _receiverCollider = new int[rows];
            _receiverSampleLength = new float[rows]; _receiverReach = new float[rows]; _receiverNormalized = new bool[rows];
        }
        Array.Clear(_receiverStart, 0, layout.Colliders + 1);
        for (var receiver = 0; receiver < rows; receiver++)
        {
            var row = world.Slice(layout.AirflowReceiverOffset(receiver), PhysicsGpuAbi.AirflowReceiverBytes);
            var slot = (int)ReadU32(row, PhysicsGpuAbi.AirflowReceiverColliderOffset);
            _receiverCollider[receiver] = slot;
            _receiverStart[slot + 1]++;
            _receiverNormalized[receiver] =
                (AirflowSampling)ReadU32(row, PhysicsGpuAbi.AirflowSamplingOffset) == AirflowSampling.ColliderNormalized;
            var start = (int)ReadU32(row, PhysicsGpuAbi.AirflowSampleStartOffset);
            var count = (int)ReadU32(row, PhysicsGpuAbi.AirflowSampleCountOffset);
            var length = 0f;
            for (var sample = 0; sample < count; sample++)
                length = MathF.Max(length, ReadVector(world, layout.AirflowSampleOffset(start + sample)).Length());
            _receiverSampleLength[receiver] = length;
        }
        for (var slot = 0; slot < layout.Colliders; slot++) _receiverStart[slot + 1] += _receiverStart[slot];
        Array.Copy(_receiverStart, _receiverNext, layout.Colliders);
        for (var receiver = 0; receiver < rows; receiver++) _receiverOf[_receiverNext[_receiverCollider[receiver]]++] = receiver;
    }

    /// <summary>Each receiver's sample reach for this substep: every sample lies within its longest offset of the collider's centre,
    /// scaled by the collider's farthest surface distance when its samples are collider-normalized, so within the collider's tight box
    /// grown by that reach.</summary>
    private void PrepareReceiverReach(PhysicsWorldLayout layout)
    {
        _receiverReachMax = 0f;
        for (var receiver = 0; receiver < layout.AirflowReceivers; receiver++)
        {
            var scale = _receiverNormalized[receiver]
                ? WorkshopCollisionKernels.ColliderExtent(_colliderPool[_receiverCollider[receiver]]) : 1f;
            _receiverReach[receiver] = _receiverSampleLength[receiver] * scale;
            _receiverReachMax = MathF.Max(_receiverReachMax, _receiverReach[receiver]);
        }
    }

    /// <summary>The airflow gather: each enabled, flowing source's branches in slot order, every receiver sample and rotary capture
    /// sample its cone and line of sight reach, with its requested impulse, and the source's run of them in
    /// <see cref="_airflowSourceRanges"/> (a source reaching nothing has an empty run). No source limit is applied here. Receivers are
    /// found through the spatial index (the cone's box grown by the largest receiver sample reach, then the collider→receiver index);
    /// each source's line of sight is one batched segment cast (ENGINE-SPATIAL-QUERIES D10, D11).</summary>
    private void CollectAirflowBranches(ReadOnlySpan<byte> world, PhysicsWorldLayout layout, PhysicsTickInputs inputs, float seconds)
    {
        _airflowBranches.Clear();
        _airflowSourceRanges.Clear();
        GatherRotaryCaptures(world, layout);
        PrepareReceiverReach(layout);
        for (var source = 0; source < layout.AirflowSources; source++)
        {
            if (!inputs.AirflowEnabled[source]) continue;
            var row = world.Slice(layout.AirflowSourceOffset(source), PhysicsGpuAbi.AirflowSourceBytes);
            var flow = ReadF32(row, PhysicsGpuAbi.AirflowSpeedOffset);
            var pressure = ReadF32(row, PhysicsGpuAbi.AirflowPressureOffset);
            if (flow == 0 || pressure == 0) continue;
            var frame = _allBodies[(int)ReadU32(row, PhysicsGpuAbi.AirflowFrameOffset)];
            var origin = frame.Position + Vector3.Transform(ReadVector(row, PhysicsGpuAbi.AirflowOriginOffset), frame.Rotation);
            var axis = Vector3.Transform(ReadVector(row, PhysicsGpuAbi.AirflowAxisOffset), frame.Rotation);
            var start = _airflowBranches.Count;
            _airflowHits.Clear();
            _airflowSegments.Clear();
            GatherReceiverSamples(world, layout, row, origin, axis);
            GatherRotarySamples(world, layout, row, origin, axis);
            _queries.SegmentCast(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_airflowSegments), _airflowCrossings,
                QueryUser.Airflow);
            for (var i = 0; i < _airflowHits.Count; i++)
            {
                var hit = _airflowHits[i];
                if (AirflowBlocked(world, layout, row, hit, _airflowCrossings.Of(i))) continue;
                if (hit.Receiver >= 0) AddReceiverBranch(world, row, source, frame, hit, axis, flow, pressure, seconds);
                else AddRotaryBranch(world, row, source, frame, hit, axis, flow, pressure, seconds);
            }
            _airflowSourceRanges.Add((source, start, _airflowBranches.Count - start));
        }
    }

    /// <summary>The source's receiver samples inside its cone, receivers ascending, each with its line-of-sight segment from its
    /// projection on the source axis.</summary>
    private void GatherReceiverSamples(ReadOnlySpan<byte> world, PhysicsWorldLayout layout, ReadOnlySpan<byte> sourceRow, Vector3 origin,
        Vector3 axis)
    {
        var reach = ReadF32(sourceRow, PhysicsGpuAbi.AirflowReachOffset);
        var radius = ReadF32(sourceRow, PhysicsGpuAbi.AirflowRadiusOffset);
        ConeBounds(origin, axis, reach, radius, out var min, out var max);
        var grow = new Vector3(_receiverReachMax);
        _airflowColliders.Clear();
        Spatial.Overlapping(min - grow, max + grow, _airflowColliders, QueryUser.Airflow);
        _airflowReceivers.Clear();
        foreach (var slot in _airflowColliders)
        {
            Spatial.Bounds(slot, out var low, out var high);
            for (var k = _receiverStart[slot]; k < _receiverStart[slot + 1]; k++)
            {
                var receiver = _receiverOf[k];
                var sampleReach = new Vector3(_receiverReach[receiver]);
                if (SpatialIndex.Overlap(low - sampleReach, high + sampleReach, min, max)) _airflowReceivers.Add(receiver);
            }
        }
        _airflowReceivers.Sort();
        foreach (var receiver in _airflowReceivers)
        {
            var row = world.Slice(layout.AirflowReceiverOffset(receiver), PhysicsGpuAbi.AirflowReceiverBytes);
            var collider = _colliderPool[_receiverCollider[receiver]];
            var sampleStart = (int)ReadU32(row, PhysicsGpuAbi.AirflowSampleStartOffset);
            var sampleCount = (int)ReadU32(row, PhysicsGpuAbi.AirflowSampleCountOffset);
            var extent = _receiverNormalized[receiver] ? AirflowSampleExtent(collider) : Vector3.One;
            for (var sample = 0; sample < sampleCount; sample++)
            {
                var offset = layout.AirflowSampleOffset(sampleStart + sample);
                var point = collider.Position + Vector3.Transform(ReadVector(world, offset) * extent, collider.Rotation);
                if (!ConicalAirflow.Contains(point - origin, axis, reach, radius)) continue;
                AddAirflowSample(new(receiver, -1, offset, point), origin, axis);
            }
        }
    }

    private void AddAirflowSample(AirflowSampleHit hit, Vector3 origin, Vector3 axis)
    {
        _airflowHits.Add(hit);
        _airflowSegments.Add((hit.Point - axis * Vector3.Dot(hit.Point - origin, axis), hit.Point));
    }

    private void AddReceiverBranch(ReadOnlySpan<byte> world, ReadOnlySpan<byte> sourceRow, int source, SimBody frame, AirflowSampleHit hit,
        Vector3 axis, float flow, float pressure, float seconds)
    {
        var body = _colliderPool[_receiverCollider[hit.Receiver]].Body;
        var speed = ConicalAirflow.RelativeSpeed(hit.Point, axis, body.CentreOfMass, body.LinearVelocity,
            body.AngularVelocity, frame.CentreOfMass, frame.LinearVelocity, frame.AngularVelocity);
        var impulse = ConicalAirflow.Impulse(ReadF32(sourceRow, PhysicsGpuAbi.AirflowForceOffset),
            flow, speed, ReadF32(world, hit.SampleOffset + 12), pressure, seconds);
        if (impulse > 0) AddAirflowBranch(source, frame, body, hit.Point, axis, flow, impulse);
    }

    /// <summary>The box of the cone with apex <paramref name="origin"/>, unit <paramref name="axis"/>, length <paramref name="reach"/>
    /// and terminal radius <paramref name="radius"/>: its apex and its terminal disc, whose half-extent on world axis k is
    /// radius·√(1 − axis_k²).</summary>
    private static void ConeBounds(Vector3 origin, Vector3 axis, float reach, float radius, out Vector3 min, out Vector3 max)
    {
        var centre = origin + axis * reach;
        var disc = radius * new Vector3(MathF.Sqrt(MathF.Max(0f, 1f - axis.X * axis.X)),
            MathF.Sqrt(MathF.Max(0f, 1f - axis.Y * axis.Y)), MathF.Sqrt(MathF.Max(0f, 1f - axis.Z * axis.Z)));
        min = Vector3.Min(origin, centre - disc);
        max = Vector3.Max(origin, centre + disc);
    }

    private static Vector3 AirflowSampleExtent(SimCollider collider)
    {
        var shape = WorkshopCollisionKernels.Partner(collider);
        return new(Vector3.Dot(MaterialSupport.Point(shape, collider.U0) - collider.Position, collider.U0),
            Vector3.Dot(MaterialSupport.Point(shape, collider.U1) - collider.Position, collider.U1),
            Vector3.Dot(MaterialSupport.Point(shape, collider.U2) - collider.Position, collider.U2));
    }

    /// <summary>Whether a sample's line of sight is blocked (D11): its cast crosses the material (resolved or not) of a collider other
    /// than the receiver's own and the source's and the capture's declared exclusions.</summary>
    private bool AirflowBlocked(ReadOnlySpan<byte> world, PhysicsWorldLayout layout, ReadOnlySpan<byte> sourceRow, AirflowSampleHit hit,
        ReadOnlySpan<SegmentCrossing> crossings)
    {
        var receiver = hit.Receiver >= 0 ? _receiverCollider[hit.Receiver] : -1;
        var (captureFirst, captureCount) = (0, 0);
        if (hit.Capture >= 0)
        {
            var capture = world.Slice(layout.RotaryAirflowCaptureOffset(hit.Capture), PhysicsGpuAbi.RotaryAirflowCaptureBytes);
            captureFirst = (int)ReadU32(capture, PhysicsGpuAbi.RotaryAirflowExclusionStartOffset);
            captureCount = (int)ReadU32(capture, PhysicsGpuAbi.RotaryAirflowExclusionCountOffset);
        }
        var sourceFirst = (int)ReadU32(sourceRow, PhysicsGpuAbi.AirflowExclusionStartOffset);
        var sourceCount = (int)ReadU32(sourceRow, PhysicsGpuAbi.AirflowExclusionCountOffset);
        foreach (var crossing in crossings)
        {
            if (crossing.Collider == receiver || AirflowExcluded(world, layout, crossing.Collider, sourceFirst, sourceCount) ||
                AirflowExcluded(world, layout, crossing.Collider, captureFirst, captureCount)) continue;
            return true;
        }
        return false;
    }

    private static bool AirflowExcluded(ReadOnlySpan<byte> world, PhysicsWorldLayout layout, int collider, int first, int count)
    {
        for (var i = 0; i < count; i++)
            if (ReadU32(world, layout.AirflowExclusionOffset(first + i)) == (uint)collider) return true;
        return false;
    }
}
