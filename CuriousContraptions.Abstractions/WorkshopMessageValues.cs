using System;
using System.Linq;
using System.Numerics;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>Every Workshop command and query (closed set). <see cref="WorkshopCommandKind.ObserveMemory"/> is the stopped memory
/// observation query (Story 9A.3), answered by its acknowledgement's <see cref="WorkshopResponse.Memory"/>. Wire values are explicit:
/// 11 named the deleted electrical control and is undefined.</summary>
public enum WorkshopCommandKind : uint { Initialize = 0, Construct = 1, Run = 2, Reset = 3, Dispose = 4, Cancel = 5, ConfigureCadence = 6,
    Pause = 7, Resume = 8, Step = 9, Save = 10, ObserveMemory = 12, CutRope = 13, ConfigureRunControl = 14 }
public enum WorkshopResponseKind : byte { Acknowledgement, Read, AutonomousEndpoint }
public enum ExpectedRevisionKind : uint { Any = 1, Exact = 2 }
public readonly record struct WorkshopCommand(CommandSequence Sequence, WorkshopCommandKind Kind, SimulationEpoch Epoch, AuthorityRevision Revision, ICompiledScene? Scene, WorkshopCommandIdentity? Target = null, ExpectedRevisionKind RevisionKind = ExpectedRevisionKind.Exact, RuntimeSessionId Session = default,
    CadenceRevision Cadence = default, ProjectionEpoch Projection = default, WorkshopRunControl? RunControl = null, RopeSpanId? Cut = null)
{
    public bool Matches(SimulationEpoch epoch, AuthorityRevision revision, RuntimeSessionId session,
        CadenceRevision cadence, ProjectionEpoch projection) =>
        Session == session && Epoch == epoch && Cadence == cadence && Projection == projection &&
        (RevisionKind == ExpectedRevisionKind.Any || Revision == revision);
}
public readonly record struct WorkshopCommandIdentity(CommandSequence Sequence, SimulationEpoch Epoch, AuthorityRevision Revision, CadenceRevision Cadence, ProjectionEpoch Projection);
/// <summary>An answer or a tick. A schedule Prepare names the scene that it is for (<paramref name="InstalledScene"/>), and only the
/// installation of a new scene also carries it (<paramref name="Scene"/>). Everything else has neither.</summary>
public readonly record struct WorkshopResponse(CommandSequence Sequence, WorkshopResponseKind Kind,
    WorkshopCommandResult Result, WorkshopSimulationPhase Phase, WorkshopRead Read, RuntimeSessionId Session = default, PublicationSequence Publication = default,
    CadenceRevision Cadence = default, ProjectionEpoch Projection = default, PulseOrdinal SourcePulse = default, WorkshopMemoryMeasurement? Memory = null, ICompiledScene? Scene = null,
    CompiledSceneId? InstalledScene = null);
