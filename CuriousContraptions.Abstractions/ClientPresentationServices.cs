namespace CuriousContraptions.Gpu;

public readonly record struct WorkshopDelivery(WorkshopResponse Response, bool Applicable);
public readonly record struct WorkshopCompletion(WorkshopCommandResult Result, bool Applicable);

public interface ICursorPreparation
{
    WorkshopResponse Response { get; }
    bool Applicable { get; }
}

public interface IWorkshopClientCursor
{
    SimulationEpoch Epoch { get; }
    ulong ReadOrder { get; }

    ICursorPreparation PrepareRead(WorkshopResponse response);
    ICursorPreparation PrepareAcknowledgement(WorkshopCommand command, WorkshopResponse response, ulong dispatchedReadOrder, bool disposed);
    ICursorPreparation PrepareInstallation(WorkshopResponse response);
    void Commit(ICursorPreparation candidate);
}

/// <summary>The committed ticks that the page can still read.</summary>
public interface ITickSource
{
    /// <summary>The newest tick of a world whose earlier messages the page has all handled, or nothing.</summary>
    SimulationTick? Newest(SimulationEpoch world);
    /// <summary>One tick with at least this content, or nothing when it was overwritten.</summary>
    WorkshopResponse? Read(SimulationEpoch world, SimulationTick tick, TickContent content);
}

/// <summary>What the page shows of the committed ticks, at its own even pace.</summary>
public interface IWorkshopShownTicks
{
    /// <summary>The tick that the picture has reached, or the message at which the machine stands once the picture is there.</summary>
    WorkshopResponse? Reached { get; }
    void Install(WorkshopSchedule schedule, WorkshopResponse endpoint);
    /// <summary>The machine stands here, or stopped here: the picture goes on to that tick and stays.</summary>
    void EndAt(WorkshopResponse message);
    /// <summary>What the picture has newly reached, once.</summary>
    bool TryTake(out WorkshopResponse response);
    /// <summary>One frame, this long after the one before it; nothing when it shows the same as that one.</summary>
    bool TryPresent(float seconds, ITickSource ticks, out WorkshopPresentationSample sample);
}
