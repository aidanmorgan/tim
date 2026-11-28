using System;

namespace CuriousContraptions.Gpu;

/// <summary>Staged presentation admission. Original reliable results are never rewritten.</summary>
public sealed class WorkshopClientCursor : IWorkshopClientCursor
{
    private readonly RuntimeSessionId _session;
    public SimulationEpoch Epoch { get; private set; } = new(1);
    public AuthorityRevision Revision { get; private set; }
    public ulong ReadOrder { get; private set; }
    private SimulationTick _tick;
    private PhysicalCommitRevision _physicalRevision;

    private ulong _version;

    public WorkshopClientCursor(RuntimeSessionId session) { session.Validate(); _session = session; }

    private sealed record Prepared(WorkshopClientCursor Owner, ulong Version,
        WorkshopResponse Response, bool Applicable, ulong ReadOrder) : ICursorPreparation;

    public ICursorPreparation PrepareRead(WorkshopResponse response)
    {
        if (response.Kind != WorkshopResponseKind.Read || response.Session != _session)
            throw new ArgumentException("Expected an owned physical publication.");
        if (response.Read.Epoch.Value > Epoch.Value) throw new ArgumentException("An unsolicited read cannot install a generation.");
        var applicable = response.Read.Epoch == Epoch && response.Read.Revision.Value >= Revision.Value &&
            response.Read.Tick.Value >= _tick.Value && response.Read.PhysicalRevision.Value >= _physicalRevision.Value;
        if (applicable && (_version == ulong.MaxValue || ReadOrder == ulong.MaxValue))
            throw new InvalidOperationException("Presentation read order exhausted.");
        return new Prepared(this, _version, response, applicable, applicable ? ReadOrder + 1 : ReadOrder);
    }

    public ICursorPreparation PrepareAcknowledgement(WorkshopCommand command, WorkshopResponse response, ulong dispatchedReadOrder, bool disposed)
    {
        if (command.Session != _session || response.Session != _session ||
            response.Kind != WorkshopResponseKind.Acknowledgement || response.Sequence != command.Sequence ||
            response.Publication.Value != 0)
            throw new ArgumentException("Worker acknowledgement does not own this command.");
        if (response.Read.Epoch.Value > Epoch.Value)
            throw new ArgumentException("An acknowledgement cannot install a generation.");
        var applicable = !disposed && response.Read.Epoch == Epoch &&
            response.Read.Tick.Value >= _tick.Value && response.Read.PhysicalRevision.Value >= _physicalRevision.Value &&
            response.Read.Revision.Value >= Revision.Value &&
            (response.Read.Revision != Revision || dispatchedReadOrder == ReadOrder);
        if (applicable && _version == ulong.MaxValue) throw new InvalidOperationException("Presentation cursor exhausted.");
        return new Prepared(this, _version, response, applicable, ReadOrder);
    }

    public ICursorPreparation PrepareInstallation(WorkshopResponse response)
    {
        if (response.Session != _session || response.Read.Epoch.Value < Epoch.Value ||
            response.Read.Revision.Value < Revision.Value ||
            (response.Read.Epoch == Epoch && response.Read.PhysicalRevision.Value < _physicalRevision.Value) || _version == ulong.MaxValue)
            throw new ArgumentException("Invalid schedule endpoint cursor.");
        return new Prepared(this, _version, response, true, ReadOrder);
    }

    public void Commit(ICursorPreparation candidate)
    {
        if (candidate is not Prepared prepared || !ReferenceEquals(prepared.Owner, this) || prepared.Version != _version)
            throw new InvalidOperationException("Prepared cursor no longer owns this recipient.");
        if (!prepared.Applicable) return;
        _version++;

        Epoch = prepared.Response.Read.Epoch;
        Revision = prepared.Response.Read.Revision;
        _tick = prepared.Response.Read.Tick;
        _physicalRevision = prepared.Response.Read.PhysicalRevision;
        ReadOrder = prepared.ReadOrder;
    }
}
