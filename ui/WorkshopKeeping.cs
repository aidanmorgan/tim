using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>The machine is kept (player-experience.md, "The machine is kept"): how a level opens with the machine that the browser has of it, how
/// it starts again, and what the player hears when the browser keeps nothing.</summary>
public partial class Workshop
{
    private const string Saved = "Saved in this browser.", LoadedInPart = "Loaded, but not everything can be shown. Reload the page.",
        EmptyNotSaved = "The bench is empty, so nothing was saved. Load opens what you saved before.", MachineStays = "Your machine stays as it is.";
    private const string AsLeft = "Your machine is as you left it.", StartedAgain = "Started again. Undo brings your machine back.";

    private MachineKeeper _keeper = null!;
    private WorkshopButton _startAgain = null!;
    /// <summary>The failure that the player has read about. It is told once, and again only after keeping has worked.</summary>
    private Exception? _toldFailure;
    private (ConstructionRevision Revision, bool Is)? _asAtFirst;

    /// <summary>Limits how long a level waits for the browser.</summary>
    internal TimeProvider KeepingClock { get; set; } = TimeProvider.System;

    private MachineKeeper Keeper() =>
        new(SaveStore, machine => WorkshopSaveCodec.Encode(_core.Supply, _bundle, machine), ReadKept, KeepingClock, Diagnostics);

    private bool Keeps => _keeper.Failure is null;

    /// <summary>Keeps the machine on the bench after an accepted request. A level that was only opened is as the browser has it already.</summary>
    private void KeepMachine(RefusedRequest request)
    {
        var machine = World.Construction;
        if (request is not (RefusedRequest.Lesson or RefusedRequest.Kept))
        {
            var after = machine.Instances.Count == 0 ? 1 : checked(machine.Instances.Max(part => part.Id.Value) + 1);
            _keeper.Keep(machine.Puzzle.Id, new(machine, new(Math.Max(_nextId.Value, after))));
        }
        _keeper.Open(machine.Puzzle.Id);
        _ = WriteKeptAsync();
    }

    private async Task WriteKeptAsync()
    {
        try { await _keeper.WriteAsync(); }
        catch (Exception error) { HandlerFailed(nameof(WriteKeptAsync), error); }
    }

    /// <summary>Reads what the browser has kept of a level. Whatever is wrong with it, the level still opens, so nothing stored can shut a
    /// player out.</summary>
    private KeptMachine ReadKept(PuzzleId level, string stored)
    {
        try
        {
            var kept = WorkshopSaveCodec.DecodeStored(_core.Codecs.Commands, _core.Supply, _bundle, World.Registry.Elements, stored);
            if (kept.Construction.Puzzle.Id != level || !kept.Construction.Settings.SameCadence(World.Construction.Settings))
                throw new WorkshopEditRejectedException(WorkshopEditRejection.SaveSettingsMismatch, "The kept machine is of another level or cadence.");
            return new(KeptState.Machine, kept);
        }
        catch (Exception error)
        {
            WorkshopUiFailure.Report(error, Diagnostics, RefusedRequest.Kept);
            return new(KeptState.Unreadable);
        }
    }

    /// <summary>Opens the level that was open last, or the first lesson in a browser that names none.</summary>
    private async Task<bool> OpenLastAsync()
    {
        var (last, kept) = await _keeper.ReadLastAsync();
        if (_workshopUiRemoved) return false;
        if (last is { } level && _puzzleChoices.Contains(level)) return await OpenLevelAsync(level, kept);
        var first = _puzzleChoices[0];
        return await OpenLevelAsync(first, kept.State == KeptState.NoAnswer ? kept : await _keeper.ReadAsync(first));
    }

    /// <summary>Puts the kept machine of a level on the bench, or the level as it is at first, and says which it is.</summary>
    private async Task<bool> OpenLevelAsync(PuzzleId level, KeptMachine kept)
    {
        if (_workshopUiRemoved) return false;
        var news = kept.State switch
        {
            KeptState.Unreadable => WorkshopRejectionWords.KeptFromElsewhere,
            KeptState.NoAnswer => NewsOfKeeping(),
            _ => null
        };
        if (kept.State == KeptState.Machine)
        {
            var sent = await SubmitInTurn(kept.Machine.Construction, RefusedRequest.Kept);
            if (sent.Applied)
            {
                _nextId = new(Math.Max(_nextId.Value, kept.Machine.NextBodyId.Value));
                PresentLevel(StandsAsAtFirst ? null : AsLeft, withTask: false);
                return true;
            }
            if (sent.NotThisMachine is not { } why) return false;
            news = why;
        }
        var (first, nextId) = AsAtFirst(level, new(PrecisionInput(_precision.Value) / 100f));
        // The bench is empty when the game starts, and so is the free workshop at first.
        var empty = !level.IsAuthored && !World.Construction.Puzzle.Id.IsAuthored && StandsAsAtFirst;
        if (!empty && !await SubmitConstruction(first, RefusedRequest.Lesson)) return false;
        _nextId = nextId;
        PresentLevel(news, withTask: true);
        return true;
    }

    private void PresentLevel(string? news, bool withTask)
    {
        PresentOtherMachine();
        if (news is null) return;
        _openingWords = withTask && _openingWords is { } task ? $"{news} {task}" : news;
        SayWhatCanBeDone();
    }

    /// <summary>A level as it is at first, and the next free identity after it.</summary>
    private (WorkshopConstruction Machine, GpuBodyId NextId) AsAtFirst(PuzzleId level, PuzzlePrecision precision)
    {
        var (now, count) = (World.Construction, level.IsAuthored ? (ulong)PuzzleCatalogue.Definition(level).Placements.Length : 0);
        if (_nextId.Value > ulong.MaxValue - count)
            throw new WorkshopEditRejectedException(WorkshopEditRejection.IdentityExhausted, WorkshopRejectionWords.MachineFull);
        return (level.IsAuthored
            ? PuzzleCatalogue.Create(_core.Supply, _bundle, level, now.Revision, now.Settings, _nextId, precision)
            : new(now.Revision, now.Settings with { RunLength = RunLength.Default }, WorkshopInstances.Empty), new(_nextId.Value + count));
    }

    /// <summary>Whether the level stands on the bench as it was at first. The difficulty is the player's choice and no change.</summary>
    private bool StandsAsAtFirst
    {
        get
        {
            var machine = World.Construction;
            if (_asAtFirst is { } known && known.Revision == machine.Revision) return known.Is;
            var isAtFirst = IsAsAtFirst(machine);
            _asAtFirst = (machine.Revision, isAtFirst);
            return isAtFirst;
        }
    }

    private bool IsAsAtFirst(WorkshopConstruction machine)
    {
        if (machine.Connections.Count > 0 || machine.Atmosphere != AtmospherePreset.Standard) return false;
        var level = machine.Puzzle.Id;
        var count = level.IsAuthored ? PuzzleCatalogue.Definition(level).Placements.Length : 0;
        if (machine.Instances.Count != count || count == 0) return machine.Instances.Count == count;
        // The parts of a level have identities in a row, so the machine's first one gives those that they would have.
        return PuzzleCatalogue.Create(_core.Supply, _bundle, level, machine.Revision, machine.Settings, machine.Instances[0].Id, machine.Puzzle.Precision)
            .Instances.Equals(machine.Instances);
    }

    private void StartAgain()
    {
        _tools.LetGo();
        AskToBuild(StartAgainAsync);
    }

    /// <summary>Puts the level back as it was at first, as one step of Undo.</summary>
    private async Task<bool> StartAgainAsync()
    {
        if (StandsAsAtFirst) return true;
        CancelPosePreview();
        var previous = World.Construction;
        var (first, nextId) = AsAtFirst(previous.Puzzle.Id, previous.Puzzle.Precision);
        if (!await SubmitConstruction(first, RefusedRequest.StartAgain)) return false;
        _nextId = nextId;
        var steps = _undo.ToArray();
        PresentOtherMachine();
        _undo.AddRange(steps);
        PushUndo(previous);
        RefreshRecoveryControls();
        _status.Text = StartedAgain;
        return true;
    }

    /// <summary>Tells once that the browser does not keep the machine, when nothing else is being said.</summary>
    private void TellKeeping()
    {
        if (_line.IsEmpty && NewsOfKeeping() is { } news) _status.Text = news;
    }

    /// <summary>What the player must hear about keeping and has not heard yet.</summary>
    private string? NewsOfKeeping()
    {
        if (ReferenceEquals(_keeper.Failure, _toldFailure)) return null;
        _toldFailure = _keeper.Failure;
        return _toldFailure is null ? null : WorkshopRejectionWords.NotKept;
    }
}
