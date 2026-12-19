using System;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Simulation;

internal sealed partial class WorkshopPhysicsEngine
{
    /// <summary>The world's one query service over its persistent spatial index (Physics Core §3.3, §5.1; ENGINE-SPATIAL-QUERIES).</summary>
    private readonly SpatialQueries _queries = new(new SpatialIndex(new SolverDiagnostics()), new MaterialQueryWorkspace());

    private SpatialIndex Spatial => _queries.Index;

    /// <summary>The tick's spatial decode, after the source tables (<see cref="BeginRowTick"/>): the gas-shape colliders that move on
    /// static bodies, the index's trees, body ranges and jointed pairs, the body→gas-store index and the collider→receiver index.</summary>
    private void DecodeSpatial(ReadOnlySpan<byte> world, PhysicsWorldLayout layout)
    {
        Spatial.BeginDecode(layout.Colliders);
        for (var i = 0; i < layout.GasShapes; i++)
            Spatial.MarkMovingStatic((int)ReadU32(world, layout.GasShapeOffset(i) + PhysicsGpuAbi.GasShapeColliderOffset));
        Spatial.Decode(_colliders, layout.Bodies, _joints, _revoluteJoints);
        DecodeGasStores(world, layout);
        DecodeAirflowReceivers(world, layout);
    }
}
