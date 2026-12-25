using System;
using System.Collections.Generic;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Simulation;

internal sealed partial class WorkshopPhysicsEngine
{
    /// <summary>The world's one query service over its persistent spatial index (Physics Core §3.3, §5.1; ENGINE-SPATIAL-QUERIES).</summary>
    private readonly SpatialQueries _queries = new(new SpatialIndex(new SolverDiagnostics()), new MaterialQueryWorkspace());
    private readonly List<int> _spatialHits = new(32);
    /// <summary>Per compliant surface, the dynamic bodies with a sample not <see cref="CompliantSampleState.Outside"/> (D10's engaged
    /// set): decoded from the engagement table each tick and kept by <see cref="UpdateCompliantContacts"/>.</summary>
    private readonly List<BodySet> _engagedBodies = [];
    private readonly BodySet _surfaceBodies = new(), _nextEngaged = new();

    private SpatialIndex Spatial => _queries.Index;

    /// <summary>The tick's spatial decode, after the source tables (<see cref="BeginRowTick"/>): the gas-shape colliders that move on
    /// static bodies and the collider→receiver index with its declared sample reaches, then the index's trees, body ranges and jointed
    /// pairs, the body→gas-store index and each compliant surface's engaged bodies. Every stored island is released when a tree's membership
    /// or static geometry changed. The substep's first sync follows (D5).</summary>
    private void DecodeSpatial(ReadOnlySpan<byte> world, PhysicsWorldLayout layout)
    {
        Spatial.BeginDecode(layout.Colliders);
        for (var i = 0; i < layout.GasShapes; i++)
            Spatial.MarkMovingStatic((int)ReadU32(world, layout.GasShapeOffset(i) + PhysicsGpuAbi.GasShapeColliderOffset));
        DecodeAirflowReceivers(world, layout);
        if (Spatial.Decode(_colliders, layout.Bodies, _joints, _revoluteJoints)) _resting.ReleaseAll();
        DecodeGasStores(world, layout);
        DecodeEngagedBodies(world, layout);
    }

    private void DecodeEngagedBodies(ReadOnlySpan<byte> world, PhysicsWorldLayout layout)
    {
        while (_engagedBodies.Count < layout.CompliantSurfaces) _engagedBodies.Add(new BodySet());
        for (var s = 0; s < layout.CompliantSurfaces; s++)
        {
            var engaged = _engagedBodies[s];
            engaged.Clear();
            for (var d = 0; d < _dynamicBodies.Count; d++)
                if (Engaged(world, layout.CompliantEngagementOffset(s, d))) engaged.Add(d);
        }
    }

    /// <summary>Whether the engagement row at <paramref name="row"/> has a sample that is not <see cref="CompliantSampleState.Outside"/>.</summary>
    private static bool Engaged(ReadOnlySpan<byte> span, int row)
    {
        for (var i = 0; i < MembraneSamples; i++)
            if (SampleState(span, row, i) != CompliantSampleState.Outside) return true;
        return false;
    }

    /// <summary>The dynamic bodies with an enabled collider whose tight box overlaps the surface's footprint prism (D10): the footprint
    /// (half-extents + <see cref="FootprintEdge"/>) extruded along n across the scene, grown by the slop against rounding. Every body with
    /// a sample over the bed at any height is among them.</summary>
    private void CompliantCandidates(in Membrane membrane, BodySet bodies)
    {
        bodies.Clear();
        if (!Spatial.SceneBounds(out var sceneMin, out var sceneMax)) return;
        var centre = Vector3.Dot((sceneMin + sceneMax) * 0.5f - membrane.Origin, membrane.Normal);
        var extent = Vector3.Dot((sceneMax - sceneMin) * 0.5f, Vector3.Abs(membrane.Normal));
        var low = membrane.Origin + membrane.Normal * (centre - extent);
        var high = membrane.Origin + membrane.Normal * (centre + extent);
        var across = Vector3.Abs(membrane.Right) * (membrane.HalfX + FootprintEdge) +
            Vector3.Abs(membrane.Forward) * (membrane.HalfZ + FootprintEdge) + new Vector3(SpatialIndex.Slop);
        CollectBodies(Vector3.Min(low, high) - across, Vector3.Max(low, high) + across, QueryUser.CompliantSurfaces, bodies);
    }

    /// <summary>The dynamic bodies with an enabled collider whose tight box overlaps the closed box, counted under <paramref name="user"/>.</summary>
    private void CollectBodies(Vector3 min, Vector3 max, QueryUser user, BodySet bodies)
    {
        _spatialHits.Clear();
        Spatial.Overlapping(min, max, _spatialHits, user);
        foreach (var slot in _spatialHits)
        {
            var collider = Spatial.Collider(slot)!;
            if (collider.Body.Motion == RigidMotionKind.Dynamic && collider.Participation != CollisionParticipation.Disabled)
                bodies.Add(collider.Body.DynamicIndex);
        }
    }

    /// <summary>A set of dynamic body indices in first-added order, cleared in the time of its size.</summary>
    private sealed class BodySet
    {
        private bool[] _member = [];

        public List<int> Items { get; } = new(16);

        public void Add(int index)
        {
            if (_member.Length <= index) Array.Resize(ref _member, Math.Max(index + 1, 2 * _member.Length));
            if (_member[index]) return;
            _member[index] = true;
            Items.Add(index);
        }

        public void Clear()
        {
            foreach (var index in Items) _member[index] = false;
            Items.Clear();
        }
    }
}
