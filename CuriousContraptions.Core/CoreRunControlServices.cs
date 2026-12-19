using System.Collections.Generic;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Runtime;

public sealed class CoreRunControlServices : IRunControlServices
{
    public RunControlValueKind ValueKind(RunControlLane lane) => RunControlLanes.ValueKind(lane);
    public bool Resolves(RunControlRow row, IPhysicsSceneDeclaration physics) => RunControlLanes.Resolves(row, physics);
    public bool BoundsAdmitted(RunControlRow row) => RunControlLanes.BoundsAdmitted(row);
    public bool WithinBounds(RunControlRow row, RunControlValue value) => RunControlLanes.WithinBounds(row, value);
    public bool TakesCoordinate(RunControlLane lane) => RunControlLanes.TakesCoordinate(lane);
    public int Slot(IPhysicsSceneDeclaration physics, RunControlLane lane, GpuBodyId owner, ElectricalSourceId source = default, RevoluteConstraintId joint = default) => RunControlLanes.Slot(physics, lane, owner, source, joint);
    public RunControlValue Read(WorkshopRead read, IPhysicsSceneDeclaration physics, GpuBodyId owner, RunControlLane lane, ElectricalSourceId source = default, RevoluteConstraintId joint = default) => RunControlLanes.RunControl(read, physics, owner, lane, source, joint);
    public RunControlValue Read(WorkshopRead read, IPhysicsSceneDeclaration physics, RunControlRow row) => RunControlLanes.RunControl(read, physics, row);
    public RunControlRow? Find(IEnumerable<RunControlRow> rows, GpuBodyId owner, RunControlLane lane, ElectricalSourceId source = default, int laneIndex = -1) => RunControlLanes.Find(rows, owner, lane, source, laneIndex);
}
